using System.Text.Json;

namespace ZeroStart.Core.Settings;

/// <summary>
/// Carga/guarda settings.json. Thread-safe. Guardado atómico (temp en la misma carpeta + File.Move overwrite).
/// </summary>
public sealed class SettingsStore
{
    private readonly object _gate = new();
    private AppSettings _current = new();

    public SettingsStore() : this(AppPaths.SettingsFile) { }

    public SettingsStore(string path) => Path = path;

    public string Path { get; }

    /// <summary>Settings vigentes (defaults hasta llamar a <see cref="Load"/>).</summary>
    public AppSettings Current
    {
        get { lock (_gate) return _current; }
    }

    /// <summary>Se dispara tras cada guardado exitoso, fuera del lock, con los nuevos settings.</summary>
    public event Action<AppSettings>? Changed;

    /// <summary>
    /// Lee el archivo. Si falta: defaults (sin escribir). Si está corrupto: lo renombra a
    /// settings.corrupt-&lt;timestamp&gt;.json y usa defaults.
    /// </summary>
    public AppSettings Load()
    {
        lock (_gate)
        {
            _current = ReadOrDefaults();
            return _current;
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            WriteAtomic(settings);
            _current = settings;
        }
        Changed?.Invoke(settings);
    }

    /// <summary>Aplica <paramref name="change"/> sobre los settings vigentes, guarda y devuelve el resultado.</summary>
    public AppSettings Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        AppSettings next;
        lock (_gate)
        {
            next = change(_current) ?? throw new InvalidOperationException("Update devolvió null.");
            WriteAtomic(next);
            _current = next;
        }
        Changed?.Invoke(next);
        return next;
    }

    private AppSettings ReadOrDefaults()
    {
        if (!File.Exists(Path)) return new AppSettings();
        try
        {
            byte[] bytes = File.ReadAllBytes(Path);
            // BOM UTF-8 (lo agregan PowerShell 5.1 y algunos editores): el lector de bytes de System.Text.Json no lo acepta.
            if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) bytes = bytes[3..];
            var s = JsonSerializer.Deserialize(bytes, SettingsJsonContext.Default.AppSettings);
            if (s is not null)
            {
                // Archivo de una versión anterior (sin la propiedad): ya usó la app, no mostrar el onboarding.
                if (!s.General.OnboardingDone && !HasOnboardingProperty(bytes)) s.General.OnboardingDone = true;
                return s;
            }
        }
        catch (JsonException) { }
        QuarantineCorruptFile();
        return new AppSettings();
    }

    private static bool HasOnboardingProperty(byte[] bytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
            });
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("general", out var g)
                && g.ValueKind == JsonValueKind.Object
                && g.TryGetProperty("onboardingDone", out _);
        }
        catch (JsonException) { return false; }
    }

    private void QuarantineCorruptFile()
    {
        try
        {
            string dir = System.IO.Path.GetDirectoryName(Path) ?? ".";
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            File.Move(Path, System.IO.Path.Combine(dir, $"settings.corrupt-{stamp}.json"), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Si no se puede renombrar seguimos con defaults; el próximo Save lo sobrescribe.
        }
    }

    private void WriteAtomic(AppSettings settings)
    {
        string dir = System.IO.Path.GetDirectoryName(Path) ?? ".";
        Directory.CreateDirectory(dir);
        string tmp = System.IO.Path.Combine(dir, $"{System.IO.Path.GetFileName(Path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                JsonSerializer.Serialize(fs, settings, SettingsJsonContext.Default.AppSettings);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmp, Path, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* best effort */ }
            throw;
        }
    }
}
