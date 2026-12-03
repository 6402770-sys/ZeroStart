using ZeroStart.Core.Apps;
using ZeroStart.Core.Search;

namespace ZeroStart.App.Dev;

// TEMPORAL (T3): catálogo falso. Se registra solo si no hay un IAppCatalog real (T5).
public sealed class FakeAppCatalog : IAppCatalog
{
    public IReadOnlyList<AppEntry> Apps { get; } = Build();
    public event Action? Changed { add { } remove { } }

    private static AppEntry[] Build()
    {
        (string Name, string Cat, string Glyph)[] src =
        [
            ("Visual Studio Code", "Desarrollo", ""), ("Visual Studio 2022", "Desarrollo", ""),
            ("Windows Terminal", "Desarrollo", ""), ("GitHub Desktop", "Desarrollo", ""),
            ("Postman", "Desarrollo", ""),
            ("Steam", "Juegos", ""), ("Epic Games Launcher", "Juegos", ""), ("Xbox", "Juegos", ""),
            ("Microsoft Edge", "Internet", ""), ("Google Chrome", "Internet", ""),
            ("Firefox", "Internet", ""), ("Discord", "Internet", ""), ("Telegram", "Internet", ""),
            ("Spotify", "Multimedia", ""), ("VLC media player", "Multimedia", ""),
            ("Reproductor multimedia", "Multimedia", ""), ("Fotos", "Multimedia", ""),
            ("Word", "Productividad", ""), ("Excel", "Productividad", ""),
            ("PowerPoint", "Productividad", ""), ("Outlook", "Productividad", ""),
            ("Notion", "Productividad", ""), ("Bloc de notas", "Productividad", ""),
            ("Figma", "Creatividad", ""), ("Paint", "Creatividad", ""), ("OBS Studio", "Creatividad", ""),
            ("Configuración", "Sistema", ""), ("Administrador de tareas", "Sistema", ""),
            ("Explorador de archivos", "Sistema", ""), ("Calculadora", "Sistema", ""),
            ("Símbolo del sistema", "Sistema", ""),
            ("7-Zip", "Otros", ""), ("Mapa de caracteres", "Otros", ""),
        ];
        var list = new AppEntry[src.Length];
        for (int i = 0; i < src.Length; i++)
        {
            var (name, cat, glyph) = src[i];
            list[i] = new AppEntry("app:fake." + name.Replace(' ', '_'), name, cat, IconRef.FromGlyph(glyph), PreparedText.Create(name));
        }
        return list;
    }
}
