namespace ZeroStart.Core;

/// <summary>Tiempo relativo en español ("ahora", "hace 5 min", "ayer").</summary>
public static class RelativeTime
{
    public static string Format(DateTimeOffset at, DateTimeOffset now)
    {
        var d = now - at;
        if (d < TimeSpan.FromMinutes(1)) return "ahora";
        if (d < TimeSpan.FromHours(1)) return $"hace {(int)d.TotalMinutes} min";
        if (d < TimeSpan.FromHours(24)) return $"hace {(int)d.TotalHours} h";
        if (d < TimeSpan.FromHours(48)) return "ayer";
        return $"hace {(int)d.TotalDays} d";
    }
}
