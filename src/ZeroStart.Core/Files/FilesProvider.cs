using ZeroStart.Core.Shortcuts;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Search;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Files;

/// <summary>
/// Búsqueda de archivos sobre el índice de <see cref="FileIndexer"/>: FTS5 trigram (substring, sin mayúsculas ni
/// diacríticos) con LIMIT 200 y re-ranking en memoria con <see cref="FuzzyMatcher"/> + bonus por mtime reciente y
/// por ruta superficial. Una conexión de vida corta por consulta (abrirla cuesta menos de 3 ms; no se retiene
/// la caché de SQLite entre teclas).
/// </summary>
public sealed class FilesProvider : ISearchProvider
{
    public const string SectionName = "Archivos";
    public const string IdPrefix = "file:";

    /// <summary>Resultados devueltos sin prefijo.</summary>
    public const int GlobalResults = 6;

    /// <summary>Resultados devueltos con el prefijo "/".</summary>
    public const int PrefixedResults = 30;

    private const int Candidates = 200;
    private const int MinTrigramLength = 3;
    private readonly ShortcutMap _map;

    private readonly FilesDatabase _db;
    private readonly IClipboardWriter _clipboard;
    private readonly Action<ProcessStartInfo> _start;
    private readonly string _profile;

    /// <param name="db">files.db, el índice descartable.</param>
    /// <param name="clipboard">Destino de "Copiar ruta".</param>
    /// <param name="startProcess">Lanza procesos (acciones). Null = Process.Start; inyectable para tests.</param>
    public FilesProvider(FilesDatabase db, IClipboardWriter clipboard, Action<ProcessStartInfo>? startProcess = null, ShortcutMap? map = null)
    {
        _db = db;
        _map = map ?? ShortcutMap.Default;
        _clipboard = clipboard;
        _start = startProcess ?? (psi => Process.Start(psi)?.Dispose());
        _profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\');
    }

    public string Id => "files";
    public IReadOnlyList<string> Prefixes => _map.Prefixes(ShortcutIds.PrefixFiles);
    public bool ParticipatesInGlobalSearch => true;
    public double Weight => 0.8;

    /// <summary>
    /// Máximo sin prefijo. Con prefijo el provider devuelve hasta <see cref="PrefixedResults"/>, pero el motor
    /// usa <see cref="MaxResultsFor"/>.
    /// </summary>
    public int MaxResults => GlobalResults;

    public int MaxResultsFor(Query q) => q.Prefix is null ? GlobalResults : PrefixedResults;

    public bool IsFallback => false;

    public ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Empty();
        string text = q.Text;
        if (text.Length == 0) return Empty();
        if (q.Prefix is null && text.Length < MinTrigramLength) return Empty();
        return new ValueTask<IReadOnlyList<SearchResult>>(Task.Run(() => Search(q, ct), ct));
    }

    private static ValueTask<IReadOnlyList<SearchResult>> Empty() => new(Array.Empty<SearchResult>());

    /// <summary>Consulta síncrona (la usan QueryAsync y las mediciones).</summary>
    internal IReadOnlyList<SearchResult> Search(Query q, CancellationToken ct)
    {
        try { return SearchCore(q, ct); }
        catch (IndexUnavailableException) { return []; } // recuperación en curso o índice desactivado: cero archivos
        catch (SqliteException ex) when (Database.IsCorruption(ex))
        {
            _db.ReportCorruption(ex); // el indexador borra y recrea files.db; mientras tanto no hay archivos
            return [];
        }
    }

    private IReadOnlyList<SearchResult> SearchCore(Query q, CancellationToken ct)
    {
        string[] tokens = q.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return [];

        int limit = q.Prefix is null ? GlobalResults : PrefixedResults;
        var candidates = new List<Candidate>(Candidates);

        using (var conn = _db.Open())
        using (var cmd = conn.CreateCommand())
        {
            var longTokens = tokens.Where(t => t.Length >= MinTrigramLength).ToArray();
            if (longTokens.Length > 0)
            {
                cmd.CommandText =
                    "SELECT f.path, f.name, f.dir, f.mtime FROM files_fts JOIN files f ON f.id = files_fts.rowid " +
                    "WHERE files_fts MATCH $q LIMIT " + Candidates;
                cmd.Parameters.AddWithValue("$q", BuildMatch(longTokens));
            }
            else if (q.Prefix is not null)
            {
                // Trigram necesita >= 3 caracteres: con 1-2 se usa prefijo de nombre (solo con el "/" explícito).
                cmd.CommandText =
                    "SELECT path, name, dir, mtime FROM files WHERE name LIKE $p ESCAPE '\\' LIMIT " + Candidates;
                cmd.Parameters.AddWithValue("$p", EscapeLike(tokens[0]) + "%");
            }
            else
            {
                return [];
            }

            ct.ThrowIfCancellationRequested();
            using var r = cmd.ExecuteReader();
            while (r.Read())
                candidates.Add(new Candidate(r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? 0 : r.GetInt64(3)));
        }
        if (candidates.Count == 0) return [];

        // Re-ranking: todos los tokens deben coincidir (subsecuencia) con el nombre.
        var nq = new string[tokens.Length];
        for (int i = 0; i < tokens.Length; i++) nq[i] = FuzzyMatcher.NormalizeQuery(tokens[i]);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var scored = new List<(Candidate C, double Score)>(candidates.Count);
        foreach (var c in candidates)
        {
            var prepared = PreparedText.Create(c.Name);
            double sum = 0;
            bool ok = true;
            foreach (var t in nq)
            {
                float s = FuzzyMatcher.Score(t, in prepared);
                if (s <= 0f) { ok = false; break; }
                sum += s;
            }
            if (!ok) continue;
            scored.Add((c, Math.Clamp(sum / nq.Length * 0.91 + RecencyBonus(c.Mtime, now) + DepthBonus(c.Path), 0, 1)));
        }
        scored.Sort(static (a, b) => b.Score.CompareTo(a.Score));

        int take = Math.Min(limit, scored.Count);
        var results = new List<SearchResult>(take);
        for (int i = 0; i < take; i++) results.Add(ToResult(scored[i].C, scored[i].Score));
        return results;
    }

    private readonly record struct Candidate(string Path, string Name, string Dir, long Mtime);

    /// <summary>"a" "b": cada token entre comillas (con " duplicadas) = frase trigram; se combinan con AND.</summary>
    internal static string BuildMatch(IEnumerable<string> tokens) =>
        string.Join(" AND ", tokens.Select(t => "\"" + t.Replace("\"", "\"\"") + "\""));

    private static string EscapeLike(string s) =>
        s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    /// <summary>Hasta +0.05 para archivos modificados en los últimos 90 días (decae lineal).</summary>
    private static double RecencyBonus(long mtime, long now)
    {
        if (mtime <= 0) return 0;
        double ageDays = (now - mtime) / 86400.0;
        return ageDays >= 90 ? 0 : 0.05 * (1 - Math.Max(0, ageDays) / 90);
    }

    /// <summary>Hasta +0.04 para rutas superficiales: 0 desde 12 separadores en adelante.</summary>
    private static double DepthBonus(string path)
    {
        int depth = 0;
        foreach (char ch in path)
            if (ch == '\\') depth++;
        return 0.04 * Math.Max(0, 1 - Math.Max(0, depth - 2) / 10.0);
    }

    private SearchResult ToResult(Candidate c, double score)
    {
        string path = c.Path;
        return new SearchResult(
            IdPrefix + path,
            c.Name,
            DisplayDir(c.Dir),
            IconRef.FromPath(path),
            SectionName,
            score,
            [
                new ResultAction("Abrir", new Shortcut(false, false, false, "Enter"),
                    _ => Run(Open(path))),
                new ResultAction("Abrir ubicación", _map.For(ShortcutIds.AppOpenLocation),
                    _ => Run(ShowInExplorer(path))),
                new ResultAction("Copiar ruta", _map.For(ShortcutIds.CopyExtra),
                    _ => _clipboard.SetTextAsync(path)),
                new ResultAction("Abrir con…", null,
                    _ => Run(OpenWith(path))),
            ]);
    }

    private string DisplayDir(string dir)
    {
        if (_profile.Length > 0 && dir.StartsWith(_profile, StringComparison.OrdinalIgnoreCase))
        {
            if (dir.Length == _profile.Length) return "~";
            if (dir[_profile.Length] == '\\') return "~" + dir[_profile.Length..];
        }
        return dir;
    }

    private Task Run(ProcessStartInfo psi) => Task.Run(() => _start(psi));

    internal static ProcessStartInfo Open(string path) => new(path) { UseShellExecute = true };

    internal static ProcessStartInfo ShowInExplorer(string path) =>
        new("explorer.exe") { Arguments = "/select,\"" + path + "\"", UseShellExecute = false };

    internal static ProcessStartInfo OpenWith(string path) =>
        new("rundll32.exe") { Arguments = "shell32.dll,OpenAs_RunDLL \"" + path + "\"", UseShellExecute = false };
}
