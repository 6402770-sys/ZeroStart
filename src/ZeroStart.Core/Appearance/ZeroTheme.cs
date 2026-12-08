// Origen: ZeroBar/src/ZeroBar.Core/Theme/ZeroTheme.cs
using System.Text.Json;
using ZeroStart.Core.IO;
using BackdropText = ZeroStart.Core.Appearance.Backdrop;

namespace ZeroStart.Core.Appearance;

public enum ZeroThemeMode { System, Light, Dark }

/// <summary>Resultado de leer <c>theme.json</c>: no existe, no se pudo leer / no es un objeto JSON, o válido.</summary>
public enum ThemeFileStatus { Missing, Invalid, Ok }

/// <summary>
/// Tema compartido por ZeroBar y ZeroStart: <c>%LOCALAPPDATA%\Zero\theme.json</c>,
/// <c>{ "version": 1, "mode": "System|Light|Dark", "accent": "#RRGGBB|System", "backdrop": "Transparent|Solid|Acrylic|Mica" }</c>.
/// Lectura tolerante campo por campo: valores desconocidos dan el default de ese campo. Nunca lanza ni renombra el archivo
/// (es de las dos apps). Escritura atómica que conserva las propiedades que esta versión no conoce.
/// </summary>
public sealed record ZeroTheme
{
    public const int CurrentVersion = 1;

    /// <summary>Valor de <see cref="Accent"/> que usa el acento de Windows.</summary>
    public const string SystemAccent = "System";

    public static ZeroTheme Default { get; } = new();

    public ZeroThemeMode Mode { get; init; } = ZeroThemeMode.System;

    /// <summary>"#RRGGBB" (mayúsculas) o <see cref="SystemAccent"/>.</summary>
    public string Accent { get; init; } = SystemAccent;

    public BackdropKind Backdrop { get; init; } = BackdropKind.Transparent;

    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>El acento como color, o false si es "System" (o no es un hex válido).</summary>
    public bool TryGetAccentRgb(out Rgb rgb)
    {
        if (TryNormalizeHexColor(Accent, out string hex)) { rgb = Rgb.FromHex(hex); return true; }
        rgb = default;
        return false;
    }

    /// <summary>Lee <paramref name="path"/>: ausente → Missing; ilegible o que no es un objeto JSON → Invalid; si no, Ok.</summary>
    public static ThemeFileStatus TryRead(string path, out ZeroTheme theme)
    {
        theme = Default;
        try
        {
            if (!File.Exists(path)) return ThemeFileStatus.Missing;
            using var doc = JsonDocument.Parse(AtomicFile.ReadAllBytesWithoutBom(path), DocOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return ThemeFileStatus.Invalid;
            theme = FromJson(doc.RootElement);
            return ThemeFileStatus.Ok;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return ThemeFileStatus.Invalid;
        }
    }

    /// <summary>Como <see cref="TryRead"/>, con los defaults si falta o está corrupto.</summary>
    public static ZeroTheme Load(string path) => TryRead(path, out var t) == ThemeFileStatus.Ok ? t : Default;

    public static ZeroTheme Load() => Load(AppPaths.ThemeFile);

    public void Save() => Save(AppPaths.ThemeFile);

    public void Save(string path)
    {
        var extra = ReadUnknownProperties(path);
        AtomicFile.Write(path, fs =>
        {
            using var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true });
            w.WriteStartObject();
            w.WriteNumber("version", CurrentVersion);
            w.WriteString("mode", Mode.ToString());
            w.WriteString("accent", TryNormalizeHexColor(Accent, out string hex) ? hex : SystemAccent);
            w.WriteString("backdrop", BackdropText.ToSetting(Backdrop));
            foreach (var (name, value) in extra)
            {
                w.WritePropertyName(name);
                value.WriteTo(w);
            }
            w.WriteEndObject();
        });
    }

    /// <summary>Acepta "#RRGGBB" (cualquier caja, con espacios alrededor) y lo devuelve en mayúsculas.</summary>
    public static bool TryNormalizeHexColor(string? value, out string hex)
    {
        string s = value?.Trim() ?? "";
        if (s.Length == 7 && s[0] == '#' && s.Skip(1).All(char.IsAsciiHexDigit))
        {
            hex = s.ToUpperInvariant();
            return true;
        }
        hex = "";
        return false;
    }

    private static ZeroTheme FromJson(JsonElement root) => new()
    {
        Mode = ParseMode(GetString(root, "mode")),
        Accent = TryNormalizeHexColor(GetString(root, "accent"), out string hex) ? hex : SystemAccent,
        // Campo ausente (o que no es texto): el default de fábrica; texto desconocido: Sólido (ver Backdrop.Parse).
        Backdrop = GetString(root, "backdrop") is { } backdrop ? BackdropText.Parse(backdrop) : Default.Backdrop,
    };

    internal static ZeroThemeMode ParseMode(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "light" => ZeroThemeMode.Light,
        "dark" => ZeroThemeMode.Dark,
        _ => ZeroThemeMode.System,
    };

    private static string? GetString(JsonElement obj, string name)
    {
        foreach (var p in obj.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                return p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : null;
        return null;
    }

    private static readonly string[] KnownProperties = ["version", "mode", "accent", "backdrop"];

    private static List<(string Name, JsonElement Value)> ReadUnknownProperties(string path)
    {
        var result = new List<(string, JsonElement)>();
        try
        {
            if (!File.Exists(path)) return result;
            using var doc = JsonDocument.Parse(AtomicFile.ReadAllBytesWithoutBom(path), DocOptions);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var p in doc.RootElement.EnumerateObject())
                if (!KnownProperties.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
                    result.Add((p.Name, p.Value.Clone()));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        return result;
    }
}
