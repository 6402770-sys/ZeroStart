using FluentAssertions;
using ZeroStart.Core.Clipboard;

namespace ZeroStart.Core.Tests.Clipboard;

public sealed class ClipboardStoreTests : ClipboardTestBase
{
    [Fact]
    public void Add_SameHash_DoesNotDuplicateAndMovesToTop()
    {
        var a = AddText("uno");
        AddText("dos");
        AddText("tres");

        var again = AddText("uno");

        again.Id.Should().Be(a.Id);
        var all = Store.Search("", 50);
        all.Should().HaveCount(3);
        all[0].Text.Should().Be("uno");
        all.Select(e => e.Text).Should().Equal("uno", "tres", "dos");
        all[0].CreatedUtc.Should().Be(a.CreatedUtc);
        all[0].LastUsedUtc.Should().BeAfter(a.LastUsedUtc);
    }

    [Fact]
    public void TouchByHash_ReturnsFalseWhenMissing()
    {
        AddText("x");
        Store.TouchByHash("h:x").Should().BeTrue();
        Store.TouchByHash("nope").Should().BeFalse();
        Store.Exists("h:x").Should().BeTrue();
        Store.Exists("nope").Should().BeFalse();
    }

    [Fact]
    public void Retention_ByCount_DeletesOldestUnpinnedAndTheirPng()
    {
        Settings.MaxEntries = 3;
        var img = AddImage("imgold");
        var pinned = AddText("fijada");
        Store.SetPinned(pinned.Id, true);
        AddText("a");
        AddText("b");
        AddText("c");

        var all = Store.Search("", 50);
        all.Select(e => e.Text).Should().Equal("fijada", "c", "b", "a");
        all.Should().NotContain(e => e.Id == img.Id);
        File.Exists(Store.ImagePathFor("imgold")).Should().BeFalse();
    }

    [Fact]
    public void Retention_ByDays_PinnedSurviveAndPngIsDeleted()
    {
        Settings.MaxDays = 30;
        var img = AddImage("oldimg");
        var oldText = AddText("viejo");
        var pinned = AddText("fijado viejo");
        Store.SetPinned(pinned.Id, true);

        Now = Now.AddDays(31);
        AddText("nuevo"); // la retención corre al insertar

        var all = Store.Search("", 50);
        all.Select(e => e.Text).Should().Equal("fijado viejo", "nuevo");
        all.Should().NotContain(e => e.Id == img.Id || e.Id == oldText.Id);
        File.Exists(Store.ImagePathFor("oldimg")).Should().BeFalse();
    }

    [Fact]
    public void Retention_AtStartup_RemovesExpired()
    {
        AddText("viejo");
        Now = Now.AddDays(40);
        Store.ApplyRetention().Should().Be(1);
        Store.Search("", 10).Should().BeEmpty();
    }

    [Fact]
    public void Search_PinnedFirst_ThenRecent_CaseInsensitiveSubstring()
    {
        AddText("Hola Mundo");
        var p = AddText("otro HOLA viejo");
        AddText("nada");
        AddText("mi hola reciente");
        Store.SetPinned(p.Id, true);

        Store.Search("hOLa", 50).Select(e => e.Text)
            .Should().Equal("otro HOLA viejo", "mi hola reciente", "Hola Mundo");
        Store.Search("hola", 1).Should().HaveCount(1);
    }

    [Fact]
    public void Search_MatchesFilePaths()
    {
        string[] files = [Path.Combine("C:", "x", "Informe.docx"), Path.Combine("C:", "x", "foto.jpg")];
        Store.Add(NewClipboardEntry.ForFiles(files, "hf", "explorer.exe"));
        var found = Store.Search("INFORME", 10);
        found.Should().HaveCount(1);
        found[0].Kind.Should().Be(ClipboardKind.Files);
        found[0].Files.Should().Equal(files);
    }

    [Fact]
    public void Pin_Unpin_Delete_AndMarkUsed()
    {
        var a = AddText("a");
        var b = AddText("b");
        Store.SetPinned(a.Id, true);
        Store.Search("", 10)[0].Id.Should().Be(a.Id);
        Store.SetPinned(a.Id, false);
        Store.Search("", 10)[0].Id.Should().Be(b.Id);
        Store.MarkUsed(a.Id);
        Store.Search("", 10)[0].Id.Should().Be(a.Id);

        var img = AddImage("delme");
        Store.Delete(img.Id);
        Store.Search("", 10).Should().NotContain(e => e.Id == img.Id);
        File.Exists(Store.ImagePathFor("delme")).Should().BeFalse();
    }

    [Fact]
    public void ClearUnpinned_DeletesOnlyUnpinnedAndTheirPng()
    {
        var img = AddImage("zzimg");
        AddText("a");
        var pinned = AddText("fijada");
        Store.SetPinned(pinned.Id, true);

        Store.ClearUnpinned().Should().Be(2);

        Store.Search("", 10).Should().ContainSingle().Which.Id.Should().Be(pinned.Id);
        File.Exists(Store.ImagePathFor("zzimg")).Should().BeFalse();
        Store.ClearUnpinned().Should().Be(0);
    }
}
