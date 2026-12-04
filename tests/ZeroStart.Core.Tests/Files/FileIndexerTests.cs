using FluentAssertions;
using ZeroStart.Core.Files;

namespace ZeroStart.Core.Tests.Files;

public sealed class FileIndexerTests : FilesTestBase
{
    private void BuildTree()
    {
        Touch(@"docs\MyReport.docx");
        Touch(@"docs\sub\notes.txt");
        Touch(@"node_modules\pkg\index.js");
        Touch(@".git\config");
        Touch(@"proj\bin\app.dll");
        Touch(@"proj\obj\x.obj");
        Touch(@"proj\src\Program.cs");
        Touch(@"AppData\Local\junk.dat");
        string hidden = Touch("secret.txt");
        File.SetAttributes(hidden, FileAttributes.Hidden);
        Touch(@"hiddendir\inside.txt");
        File.SetAttributes(Path.Combine(Root, "hiddendir"), FileAttributes.Directory | FileAttributes.Hidden);
    }

    [Fact]
    public async Task InitialScan_FindsFilesAndDirs_PrunesExcluded_SkipsHidden()
    {
        BuildTree();
        var ix = NewIndexer();
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();

        var paths = Paths();
        string R(string rel) => Path.Combine(Root, rel);
        paths.Should().Contain([R("docs"), R(@"docs\MyReport.docx"), R(@"docs\sub"), R(@"docs\sub\notes.txt"),
            R("proj"), R(@"proj\src"), R(@"proj\src\Program.cs")]);
        paths.Select(p => p[(Root.Length + 1)..]).Should().NotContain(p => p.Contains("node_modules") || p.Contains(@".git") || p.Contains(@"bin")
            || p.Contains(@"\obj") || p.Contains("AppData") || p.Contains("secret") || p.Contains("hiddendir"));

        // La raíz no se indexa a sí misma; is_dir y root quedan bien.
        paths.Should().NotContain(Root);
        Scalar($"SELECT is_dir FROM files WHERE path = '{R("docs")}'").Should().Be(1);
        Scalar($"SELECT is_dir FROM files WHERE path = '{R(@"docs\MyReport.docx")}'").Should().Be(0);
        Scalar("SELECT COUNT(*) FROM files WHERE root <> '" + Root + "'").Should().Be(0);
        ix.Status.IndexedCount.Should().Be(paths.Count);
    }

    [Fact]
    public async Task DirectoryJunctions_AreNotFollowed()
    {
        Touch(@"real\a.txt");
        var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(Root, "loop")}\" \"{Root}\"")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        using (var p = System.Diagnostics.Process.Start(psi)!) { p.WaitForExit(); }
        Directory.Exists(Path.Combine(Root, "loop")).Should().BeTrue("la junction debe haberse creado");

        var ix = NewIndexer();
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Select(p => p[(Root.Length + 1)..]).Should().BeEquivalentTo(["real", @"real\a.txt"]);
    }

    [Fact]
    public async Task ExclusionsAreCaseInsensitive_AndRelativeToRoot()
    {
        // Root dentro de un directorio llamado "AppData": la exclusión solo mira la parte relativa.
        string weird = Path.Combine(Tmp, "AppData", "work");
        Directory.CreateDirectory(Path.Combine(weird, "NODE_MODULES"));
        File.WriteAllText(Path.Combine(weird, "NODE_MODULES", "a.js"), "x");
        File.WriteAllText(Path.Combine(weird, "keep.txt"), "x");
        var ix = NewIndexer(Settings(weird));
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().BeEquivalentTo([Path.Combine(weird, "keep.txt")]);
    }

    [Fact]
    public async Task MissingRoot_IsSkipped()
    {
        Touch("a.txt");
        var logs = new List<string>();
        var ix = Track(new FileIndexer(Db, Settings(Path.Combine(Tmp, "nope"), Root), log: logs.Add, lightRoots: () => [], driveRoots: () => []));
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().Equal(Path.Combine(Root, "a.txt"));
        logs.Should().Contain(l => l.Contains("no existe"));
    }

    [Fact]
    public async Task NestedRoots_AreDeduplicated()
    {
        Touch(@"a\b\c.txt");
        var ix = NewIndexer(Settings(Root, Path.Combine(Root, "a")));
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().HaveCount(3); // a, a\b, a\b\c.txt, una sola vez cada una
        Scalar("SELECT COUNT(DISTINCT root) FROM files").Should().Be(1);
    }

    [Fact]
    public async Task Rescan_RemovesDeleted_AndPicksUpNew_WithSweep()
    {
        Touch("keep.txt");
        Touch(@"gone\old.txt");
        var ix = NewIndexer();
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        Paths().Should().HaveCount(3);
        ix.Dispose();

        // Cambios mientras el indexador estaba apagado (sin watcher).
        Directory.Delete(Path.Combine(Root, "gone"), true);
        Touch("fresh.txt");

        var ix2 = NewIndexer();
        ix2.Start();
        (await WaitIdle(ix2)).Should().BeTrue();
        Paths().Should().HaveCount(3, "el último escaneo es reciente: no se reescanea solo");
        Paths().Should().Contain(p => p.EndsWith("old.txt"));

        ix2.Rescan();
        (await WaitIdle(ix2)).Should().BeTrue();
        var after = Paths();
        after.Should().BeEquivalentTo([Path.Combine(Root, "keep.txt"), Path.Combine(Root, "fresh.txt")]);
    }

    [Fact]
    public async Task StaleLastScan_TriggersRescanAtStartup()
    {
        Touch("a.txt");
        var ix = NewIndexer();
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        ix.Dispose();

        Touch("b.txt");
        using (var c = Db.Open())
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "UPDATE meta SET value = $v WHERE key = 'last_full_scan'";
            cmd.Parameters.AddWithValue("$v", DateTimeOffset.UtcNow.AddHours(-25).ToUnixTimeSeconds().ToString());
            cmd.ExecuteNonQuery();
        }
        var ix2 = NewIndexer();
        ix2.Start();
        (await WaitIdle(ix2)).Should().BeTrue();
        Paths().Should().Contain(p => p.EndsWith("b.txt"));
    }

    [Fact]
    public async Task ChangedFolders_AreRescanned_AndRowsOfRemovedRootsDropped()
    {
        string other = Path.Combine(Tmp, "other");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "o.txt"), "x");
        Touch("r.txt");

        var ix = NewIndexer(Settings(Root));
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        ix.Dispose();

        var ix2 = NewIndexer(Settings(other));
        ix2.Start();
        (await WaitIdle(ix2)).Should().BeTrue();
        Paths().Should().Equal(Path.Combine(other, "o.txt"));
    }

    [Fact]
    public async Task Watcher_ReflectsCreateDeleteRename()
    {
        Touch("seed.txt");
        var ix = NewIndexer();
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();
        string P(string rel) => Path.Combine(Root, rel);

        // alta
        Touch("added.txt");
        (await WaitFor(() => Paths().Contains(P("added.txt")))).Should().BeTrue("un archivo nuevo debe indexarse");

        // alta dentro de carpeta nueva (recorrido del subárbol)
        Touch(@"newdir\deep\file.md");
        (await WaitFor(() => Paths().Contains(P(@"newdir\deep\file.md")))).Should().BeTrue();
        Paths().Should().Contain([P("newdir"), P(@"newdir\deep")]);

        // renombrar archivo
        File.Move(P("added.txt"), P("renamed.txt"));
        (await WaitFor(() => Paths().Contains(P("renamed.txt")) && !Paths().Contains(P("added.txt")))).Should().BeTrue();

        // renombrar carpeta: el contenido viejo desaparece y aparece bajo el nombre nuevo
        Directory.Move(P("newdir"), P("moved"));
        (await WaitFor(() => Paths().Contains(P(@"moved\deep\file.md")) && !Paths().Any(p => p.StartsWith(P("newdir")))))
            .Should().BeTrue();

        // baja de archivo y de carpeta entera
        File.Delete(P("seed.txt"));
        Directory.Delete(P("moved"), true);
        (await WaitFor(() => Paths().Count == 1)).Should().BeTrue();
        Paths().Should().Equal(P("renamed.txt"));

        // FTS en sincronía con la tabla
        Scalar("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"renamed\"'").Should().Be(1);
        Scalar("SELECT COUNT(*) FROM files_fts WHERE files_fts MATCH '\"seed\"'").Should().Be(0);
    }

    [Fact]
    public async Task Watcher_IgnoresExcludedDirs()
    {
        Touch("seed.txt");
        var ix = NewIndexer();
        ix.Start();
        (await WaitIdle(ix)).Should().BeTrue();

        Touch(@"node_modules\x\y.js");
        Touch("marker.txt"); // llega después: cuando aparece, el lote anterior ya se aplicó
        (await WaitFor(() => Paths().Any(p => p.EndsWith("marker.txt")))).Should().BeTrue();
        Paths().Should().NotContain(p => p.Contains("node_modules"));
    }

    [Fact]
    public async Task Pause_BlocksProgress_UntilResume()
    {
        for (int i = 0; i < 20; i++) Touch($"f{i}.txt");
        var gate = new IndexerGate();
        gate.Pause();
        var ix = NewIndexer(gate: gate);
        ix.Start();

        await Task.Delay(500);
        Scalar("SELECT COUNT(*) FROM files").Should().Be(0, "pausado: no se escribe ningún lote");
        ix.Status.State.Should().Be(IndexerState.Paused);

        gate.Resume();
        (await WaitIdle(ix)).Should().BeTrue();
        Scalar("SELECT COUNT(*) FROM files").Should().Be(20);
    }

    [Fact]
    public async Task Pause_MidScan_StopsBetweenBatches()
    {
        int total = FileIndexer.BatchSize * 3 + 100;
        Directory.CreateDirectory(Path.Combine(Root, "many"));
        for (int i = 0; i < total; i++) File.WriteAllBytes(Path.Combine(Root, "many", $"f{i}.dat"), []);

        var gate = new IndexerGate();
        var ix = NewIndexer(gate: gate);
        int paused = 0;
        ix.StatusChanged += s => { if (s.IndexedCount >= FileIndexer.BatchSize && Interlocked.Exchange(ref paused, 1) == 0) gate.Pause(); };
        ix.Start();

        (await WaitFor(() => gate.IsPaused)).Should().BeTrue();
        await Task.Delay(500);
        long frozen = Scalar("SELECT COUNT(*) FROM files");
        frozen.Should().BeInRange(FileIndexer.BatchSize, FileIndexer.BatchSize * 2);
        await Task.Delay(400);
        Scalar("SELECT COUNT(*) FROM files").Should().Be(frozen, "sin progreso mientras está pausado");

        gate.Resume();
        (await WaitIdle(ix)).Should().BeTrue();
        Scalar("SELECT COUNT(*) FROM files").Should().Be(total + 1); // + carpeta "many"
    }

    [Fact]
    public async Task Dispose_WhilePaused_DoesNotHang()
    {
        Touch("a.txt");
        var gate = new IndexerGate();
        gate.Pause();
        var ix = NewIndexer(gate: gate);
        ix.Start();
        await Task.Delay(200);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        ix.Dispose();
        sw.ElapsedMilliseconds.Should().BeLessThan(3000);
    }

    [Fact]
    public void Gate_IsIndependentPerReason()
    {
        using var gate = new IndexerGate();
        gate.IsPaused.Should().BeFalse();
        gate.Pause(PauseReason.Launcher);
        gate.Pause(PauseReason.Battery);
        gate.Resume(PauseReason.Launcher);
        gate.IsPaused.Should().BeTrue("la batería sigue baja");
        gate.Resume(PauseReason.Battery);
        gate.IsPaused.Should().BeFalse();
        gate.WaitIfPaused(CancellationToken.None); // no bloquea
    }

    [Fact]
    public void Gate_WaitIfPaused_IsCancellable()
    {
        using var gate = new IndexerGate();
        gate.Pause();
        using var cts = new CancellationTokenSource(100);
        var act = () => gate.WaitIfPaused(cts.Token);
        act.Should().Throw<OperationCanceledException>();
    }
}
