using ZeroStart.Core.Localization;
using System.Globalization;
using System.IO.Enumeration;
using ZeroStart.Core.Search;

namespace ZeroStart.Core.Files;

/// <summary>Un elemento de una carpeta explorada. La ruta completa se arma con <see cref="FolderContents.PathOf"/>.</summary>
public sealed record FolderEntry(string Name, bool IsDir, long Size, DateTime ModifiedUtc);

public enum FolderError { None, NotFound, AccessDenied }

/// <summary>
/// Contenido de una carpeta (sin ocultos ni de sistema), carpetas primero y orden alfabético natural. A lo sumo
/// <see cref="FolderListing.MaxEntries"/> entradas; <see cref="Total"/> cuenta todas.
/// </summary>
public sealed class FolderContents
{
    private readonly Lazy<PreparedText[]> _prepared;

    public FolderContents(string folder, IReadOnlyList<FolderEntry> entries, int total, FolderError error = FolderError.None)
    {
        Folder = folder;
        Entries = entries;
        Total = total;
        Error = error;
        _prepared = new Lazy<PreparedText[]>(() =>
        {
            var arr = new PreparedText[entries.Count];
            for (int i = 0; i < arr.Length; i++) arr[i] = PreparedText.Create(entries[i].Name);
            return arr;
        }, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public string Folder { get; }
    public IReadOnlyList<FolderEntry> Entries { get; }

    /// <summary>Elementos de la carpeta (puede superar a <see cref="Entries"/> si se aplicó el tope).</summary>
    public int Total { get; }

    public FolderError Error { get; }
    public bool Truncated => Total > Entries.Count;

    /// <summary>Textos normalizados del fuzzy, uno por entrada; se arman la primera vez que hay filtro.</summary>
    internal PreparedText[] Prepared => _prepared.Value;

    public string PathOf(FolderEntry e) => Path.Combine(Folder, e.Name);
}

/// <summary>Enumeración, orden natural, filtro fuzzy y textos del modo exploración (puro salvo <see cref="Load"/>).</summary>
public static class FolderListing
{
    /// <summary>Tope de entradas por carpeta.</summary>
    public const int MaxEntries = 5000;

    /// <summary>Mismo piso que el fuzzy de apps: el filtro por subsecuencia suelta sin esto trae ruido.</summary>
    public const float MinScore = 0.45f;

    private static CultureInfo Culture => L.Culture;

    /// <summary>
    /// Enumera <paramref name="folder"/> (sin ocultos ni de sistema, como el Explorador por defecto). Debe correr fuera del hilo UI;
    /// se cancela con <paramref name="ct"/>. Los errores no lanzan: quedan en <see cref="FolderContents.Error"/>.
    /// </summary>
    public static FolderContents Load(string folder, CancellationToken ct, int maxEntries = MaxEntries)
    {
        try
        {
            if (!Directory.Exists(folder)) return new FolderContents(folder, [], 0, FolderError.NotFound);
            var options = new EnumerationOptions
            {
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
                IgnoreInaccessible = false, // el acceso denegado a la carpeta misma tiene que verse
                RecurseSubdirectories = false,
                ReturnSpecialDirectories = false,
            };
            var kept = new List<FolderEntry>(Math.Min(maxEntries, 512));
            int total = 0;
            var all = new FileSystemEnumerable<FolderEntry?>(folder, (ref FileSystemEntry e) =>
            {
                total++;
                if (kept.Count >= maxEntries) return null; // solo se cuentan
                var entry = new FolderEntry(e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, e.LastWriteTimeUtc.UtcDateTime);
                kept.Add(entry);
                return entry;
            }, options);
            foreach (var _ in all) ct.ThrowIfCancellationRequested();

            kept.Sort(CompareDirsFirst);
            return new FolderContents(folder, kept, total);
        }
        catch (UnauthorizedAccessException) { return new FolderContents(folder, [], 0, FolderError.AccessDenied); }
        catch (IOException) { return new FolderContents(folder, [], 0, FolderError.NotFound); }
    }

    /// <summary>Carpetas antes que archivos, y dentro de cada grupo orden natural.</summary>
    public static int CompareDirsFirst(FolderEntry a, FolderEntry b)
    {
        if (a.IsDir != b.IsDir) return a.IsDir ? -1 : 1;
        return NaturalCompare(a.Name, b.Name);
    }

    /// <summary>Orden alfabético natural sin distinguir mayúsculas ("archivo2" antes que "archivo10"), como el Explorador.</summary>
    public static int NaturalCompare(string a, string b)
    {
        var ci = Culture.CompareInfo;
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            bool da = char.IsAsciiDigit(a[i]), db = char.IsAsciiDigit(b[j]);
            if (da && db)
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsAsciiDigit(a[i])) i++;
                while (j < b.Length && char.IsAsciiDigit(b[j])) j++;
                var na = a.AsSpan(si, i - si).TrimStart('0');
                var nb = b.AsSpan(sj, j - sj).TrimStart('0');
                if (na.Length != nb.Length) return na.Length < nb.Length ? -1 : 1;
                int c = na.SequenceCompareTo(nb);
                if (c != 0) return c < 0 ? -1 : 1;
                continue;
            }
            int ei = i, ej = j;
            while (ei < a.Length && !char.IsAsciiDigit(a[ei])) ei++;
            while (ej < b.Length && !char.IsAsciiDigit(b[ej])) ej++;
            int cmp = ci.Compare(a.AsSpan(i, ei - i), b.AsSpan(j, ej - j), CompareOptions.IgnoreCase);
            if (cmp != 0) return cmp < 0 ? -1 : 1;
            i = ei;
            j = ej;
        }
        if (i < a.Length) return 1;  // a tiene más
        if (j < b.Length) return -1;
        return string.CompareOrdinal(a, b); // iguales salvo mayúsculas/ceros: estable y determinista
    }

    /// <summary>
    /// Sin filtro, todas las entradas en su orden (carpetas primero). Con filtro, solo las que coinciden por fuzzy de nombre
    /// (todas las palabras), ordenadas por puntaje; a igual puntaje, el orden natural.
    /// </summary>
    public static IReadOnlyList<FolderEntry> Filter(FolderContents contents, string filter, CancellationToken ct = default)
    {
        string[] tokens = filter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return contents.Entries;
        var nq = new string[tokens.Length];
        for (int i = 0; i < tokens.Length; i++) nq[i] = FuzzyMatcher.NormalizeQuery(tokens[i]);

        var prepared = contents.Prepared;
        var hits = new List<(int Index, double Score)>();
        for (int i = 0; i < prepared.Length; i++)
        {
            if ((i & 255) == 0) ct.ThrowIfCancellationRequested();
            double sum = 0;
            bool ok = true;
            foreach (var q in nq)
            {
                float s = FuzzyMatcher.Score(q, in prepared[i]);
                if (s < MinScore) { ok = false; break; }
                sum += s;
            }
            if (ok) hits.Add((i, sum / nq.Length));
        }
        hits.Sort(static (x, y) =>
        {
            int c = y.Score.CompareTo(x.Score);
            return c != 0 ? c : x.Index.CompareTo(y.Index);
        });
        var result = new FolderEntry[hits.Count];
        for (int i = 0; i < result.Length; i++) result[i] = contents.Entries[hits[i].Index];
        return result;
    }

    /// <summary>Texto de error en lugar de la lista, o null si hay elementos que mostrar.</summary>
    public static string? EmptyMessage(FolderContents c) => c.Error switch
    {
        FolderError.NotFound => L.T("La carpeta no existe.", "The folder does not exist."),
        FolderError.AccessDenied => L.T("No hay permiso para ver esta carpeta.", "You do not have permission to view this folder."),
        _ => c.Total == 0 ? L.T("Carpeta vacía.", "Empty folder.") : null,
    };

    /// <summary>Encabezado de sección: "{carpeta} · {N} elementos", o "Mostrando 5.000 de {N}…" si se aplicó el tope.</summary>
    public static string Header(string folder, int shown, FolderContents c)
    {
        string name = ExplorePath.DisplayName(folder);
        if (c.Truncated)
            return L.IsEnglish
                ? string.Create(Culture, $"{name} · Showing {c.Entries.Count:N0} of {c.Total:N0}…")
                : string.Create(Culture, $"{name} · Mostrando {c.Entries.Count:N0} de {c.Total:N0}…");
        return L.IsEnglish
            ? string.Create(Culture, $"{name} · {shown:N0} {(shown == 1 ? "item" : "items")}")
            : string.Create(Culture, $"{name} · {shown:N0} {(shown == 1 ? "elemento" : "elementos")}");
    }

    /// <summary>"Carpeta · modificada hace 3 días" o "1,2 MB · modificado hace 2 h".</summary>
    public static string Subtitle(FolderEntry e, DateTime nowUtc)
    {
        string when = Ago(nowUtc - e.ModifiedUtc);
        return e.IsDir
            ? L.T("Carpeta · modificada ", "Folder · modified ") + when
            : FormatSize(e.Size) + L.T(" · modificado ", " · modified ") + when;
    }

    private static string Ago(TimeSpan d)
    {
        if (d < TimeSpan.FromMinutes(1)) return L.T("ahora", "just now");
        if (d < TimeSpan.FromHours(1)) return L.T($"hace {(int)d.TotalMinutes} min", $"{(int)d.TotalMinutes} min ago");
        if (d < TimeSpan.FromHours(24)) return L.T($"hace {(int)d.TotalHours} h", $"{(int)d.TotalHours} h ago");
        if (d < TimeSpan.FromHours(48)) return L.T("ayer", "yesterday");
        int days = (int)d.TotalDays;
        if (days < 60) return L.T($"hace {days} días", $"{days} days ago");
        if (days < 730) return L.T($"hace {days / 30} meses", $"{days / 30} months ago");
        return L.T($"hace {days / 365} años", $"{days / 365} years ago");
    }

    /// <summary>Tamaño legible en base 1024 con coma decimal ("512 B", "1,2 MB", "340 KB").</summary>
    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return bytes.ToString(Culture) + " B";
        double v = bytes;
        string[] units = ["KB", "MB", "GB", "TB"];
        int u = -1;
        do { v /= 1024; u++; } while (v >= 1024 && u < units.Length - 1);
        return (v < 10 ? v.ToString("0.0", Culture) : v.ToString("0", Culture)) + " " + units[u];
    }
}
