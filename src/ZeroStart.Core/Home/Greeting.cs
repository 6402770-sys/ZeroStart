using ZeroStart.Core.Localization;
using System.Globalization;

namespace ZeroStart.Core.Home;

/// <summary>Saludo y fecha del Inicio (es-AR / en-US según el idioma). Todo puro: recibe la hora.</summary>
public static class Greeting
{
    private static CultureInfo Culture => L.Culture;

    /// <summary>5–12 h "Buenos días", 12–20 h "Buenas tardes", el resto "Buenas noches".</summary>
    public static string ForHour(int hour) => hour switch
    {
        >= 5 and < 12 => L.T("Buenos días", "Good morning"),
        >= 12 and < 20 => L.T("Buenas tardes", "Good afternoon"),
        _ => L.T("Buenas noches", "Good evening"),
    };

    /// <summary>Primer nombre del nombre para mostrar. Vacío si no hay uno usable (vacío o solo dígitos, como un usuario "64027").</summary>
    public static string FirstName(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return "";
        var first = displayName.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)[0].Trim(',', ';');
        if (first.Length == 0 || first.All(char.IsDigit)) return "";
        return first;
    }

    /// <summary>"Buenos días, Juan" (sin la coma si no hay nombre).</summary>
    public static string Compose(DateTime now, string? displayName)
    {
        string name = FirstName(displayName);
        return name.Length == 0 ? ForHour(now.Hour) : $"{ForHour(now.Hour)}, {name}";
    }

    /// <summary>"miércoles 3 de diciembre · 15:42" / "Wednesday, December 3 · 3:42 PM".</summary>
    public static string DateText(DateTime now) =>
        L.IsEnglish
            ? now.ToString("dddd, MMMM d", Culture) + " · " + now.ToString("h:mm tt", Culture)
            : now.ToString("dddd d 'de' MMMM", Culture) + " · " + now.ToString("HH:mm", Culture);

    /// <summary>Milisegundos hasta el próximo cambio de minuto (mínimo 1), para el timer de un solo disparo del reloj.</summary>
    public static int MillisecondsToNextMinute(DateTime now)
    {
        int ms = (60 - now.Second) * 1000 - now.Millisecond;
        return Math.Max(1, ms);
    }
}
