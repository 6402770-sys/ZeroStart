using ZeroStart.Core.Localization;

namespace ZeroStart.Core;

/// <summary>Tiempo relativo en el idioma actual ("ahora", "hace 5 min", "ayer" / "just now", "5 min ago", "yesterday").</summary>
public static class RelativeTime
{
    public static string Format(DateTimeOffset at, DateTimeOffset now)
    {
        var d = now - at;
        if (d < TimeSpan.FromMinutes(1)) return L.T("ahora", "just now");
        if (d < TimeSpan.FromHours(1)) return L.T($"hace {(int)d.TotalMinutes} min", $"{(int)d.TotalMinutes} min ago");
        if (d < TimeSpan.FromHours(24)) return L.T($"hace {(int)d.TotalHours} h", $"{(int)d.TotalHours} h ago");
        if (d < TimeSpan.FromHours(48)) return L.T("ayer", "yesterday");
        return L.T($"hace {(int)d.TotalDays} d", $"{(int)d.TotalDays} d ago");
    }
}
