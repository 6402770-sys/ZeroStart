using ZeroStart.Core.Localization;

namespace ZeroStart.Core.Commands;

/// <summary>Una página de Configuración de Windows 11. <see cref="Subtitle"/> es la ruta como la muestra Windows ("Configuración › Accesibilidad › Efectos visuales" / "Settings › Accessibility › Visual effects").</summary>
public sealed record WindowsSetting(string Id, string Title, string Subtitle, string Uri, string Glyph, string[] Aliases);

/// <summary>Catálogo de páginas de Configuración de Windows (datos puros). Los ids son estables: la frecuencia se guarda por id ("cmd:" + id).</summary>
public static class WindowsSettingsCatalog
{
    // Propiedades (no const): siguen al idioma actual.
    private static string Root => L.T("Configuración", "Settings");
    private static string Sys => L.T("Sistema", "System");
    private static string Disp => L.T("Pantalla", "Display");
    private static string Dev => L.T("Bluetooth y dispositivos", "Bluetooth & devices");
    private static string Net => L.T("Red e Internet", "Network & internet");
    private static string Per => L.T("Personalización", "Personalization");
    private static string App => L.T("Aplicaciones", "Apps");
    private static string Acc => L.T("Cuentas", "Accounts");
    private static string Time => L.T("Hora e idioma", "Time & language");
    private static string Game => L.T("Juegos", "Gaming");
    private static string Ease => L.T("Accesibilidad", "Accessibility");
    private static string Priv => L.T("Privacidad y seguridad", "Privacy & security");
    private static string Upd => "Windows Update";

    /// <summary>
    /// El título sigue al idioma; el título del otro idioma se suma a las palabras clave, así cada página se encuentra por su
    /// nombre en español y en inglés sea cual sea el idioma de la interfaz (los alias propios ya traen términos de ambos).
    /// </summary>
    private static WindowsSetting S(string id, string titleEs, string titleEn, string[] path, string page, string glyph, params string[] aliases)
    {
        string title = L.T(titleEs, titleEn);
        return new(id, title, Subtitle(title, path), "ms-settings:" + page, glyph, [.. aliases, L.T(titleEn, titleEs)]);
    }

    /// <summary>Ruta de la página: Configuración › {padres} › {título}; las de primer nivel ya llevan su nombre en <paramref name="path"/>.</summary>
    private static string Subtitle(string title, string[] path)
    {
        var parts = new List<string> { Root };
        parts.AddRange(path);
        if (parts[^1] != title) parts.Add(title);
        return string.Join(" › ", parts);
    }

    /// <summary>Todas las páginas, sin orden particular.</summary>
    public static IReadOnlyList<WindowsSetting> All => Cache.Value;

    private static readonly LangCache<IReadOnlyList<WindowsSetting>> Cache = new(Build);

    private static IReadOnlyList<WindowsSetting> Build() =>
    [
        // --- Raíz y Sistema ---
        S("settings", "Configuración", "Settings", [], "", "", "settings", "ajustes", "preferences", "preferencias"),
        S("system", "Sistema", "System", [Sys], "display", "", "system", "sistema de windows"),
        S("display", "Pantalla", "Display", [Sys], "display", "", "display", "screen", "monitor", "brillo", "brightness", "pantallas"),
        S("scale", "Escala y diseño", "Scale & layout", [Sys, Disp], "display", "", "escala", "resolucion", "scale", "resolution", "dpi", "zoom", "orientacion", "layout"),
        S("nightlight", "Luz nocturna", "Night light", [Sys, Disp], "nightlight", "", "night light", "luz azul", "blue light", "modo nocturno", "calido"),
        S("hdr", "HDR", "HDR", [Sys, Disp], "display-advancedcolor", "", "hdr", "alto rango dinamico", "high dynamic range", "windows hd color", "color avanzado"),
        S("sound", "Sonido", "Sound", [Sys], "sound", "", "sound", "audio", "volumen", "volume", "altavoces", "speakers", "microfono entrada"),
        S("notifications", "Notificaciones", "Notifications", [Sys], "notifications", "", "notifications", "alerts", "avisos", "alertas"),
        S("focus", "Modo de concentración", "Focus", [Sys], "quietmomentshome", "", "concentracion", "focus", "focus assist", "no molestar", "do not disturb", "asistente de concentracion"),
        S("power", "Energía y batería", "Power & battery", [Sys], "powersleep", "", "power", "battery", "bateria", "energia", "batterysaver", "ahorro de bateria", "suspension", "sleep"),
        S("storage", "Almacenamiento", "Storage", [Sys], "storagesense", "", "storage", "disk space", "disco", "espacio en disco", "sensor de almacenamiento", "storage sense"),
        S("multitasking", "Multitarea", "Multitasking", [Sys], "multitasking", "", "multitasking", "snap", "ajustar ventanas", "escritorios virtuales", "virtual desktops"),
        S("clipboard", "Portapapeles", "Clipboard", [Sys], "clipboard", "", "clipboard", "historial del portapapeles", "clipboard history"),
        S("project", "Proyectar en este equipo", "Projecting to this PC", [Sys], "project", "", "project", "proyectar", "cast", "second screen", "segunda pantalla", "miracast"),
        S("remotedesktop", "Escritorio remoto", "Remote Desktop", [Sys], "remotedesktop", "", "remote desktop", "rdp", "conexion remota", "remote"),
        S("about", "Acerca de", "About", [Sys], "about", "", "about", "informacion del sistema", "system info", "nombre del equipo", "pc name", "especificaciones", "version de windows"),
        S("troubleshoot", "Solucionar problemas", "Troubleshoot", [Sys], "troubleshoot", "", "troubleshoot", "troubleshooter", "diagnostico", "reparar", "problemas"),
        S("recovery", "Recuperación", "Recovery", [Sys], "recovery", "", "recovery", "restablecer este equipo", "reset this pc", "restaurar", "reset"),
        S("activation", "Activación", "Activation", [Sys], "activation", "", "activation", "activar windows", "activate windows", "licencia", "product key", "clave de producto"),

        // --- Bluetooth y dispositivos ---
        S("bluetooth", "Bluetooth y dispositivos", "Bluetooth & devices", [Dev], "bluetooth", "", "bluetooth", "dispositivos", "devices", "emparejar", "pair"),
        S("printers", "Impresoras y escáneres", "Printers & scanners", [Dev], "printers", "", "impresora", "impresoras", "escaner", "escaneres", "printer", "printers", "scanner"),
        S("mouse", "Mouse", "Mouse", [Dev], "mousetouchpad", "", "mouse", "raton", "cursor", "touchpad", "velocidad del puntero", "pointer speed"),
        S("touchpad", "Panel táctil", "Touchpad", [Dev], "devices-touchpad", "", "touchpad", "trackpad", "panel tactil", "gestos", "gestures"),
        S("keyboard", "Escritura", "Typing", [Dev], "typing", "", "keyboard", "typing", "teclado", "autocorreccion", "autocorrect", "sugerencias de texto"),
        S("pen", "Lápiz y Windows Ink", "Pen & Windows Ink", [Dev], "pen", "", "pen", "lapiz", "windows ink", "stylus"),
        S("autoplay", "Reproducción automática", "AutoPlay", [Dev], "autoplay", "", "autoplay", "autorun", "dispositivos extraibles"),
        S("usb", "USB", "USB", [Dev], "usb", "", "usb", "puertos usb", "usb ports"),
        S("cameras", "Cámaras", "Cameras", [Dev], "camera", "", "cameras", "camara", "camera", "webcam"),

        // --- Red e Internet ---
        S("network", "Red e Internet", "Network & internet", [Net], "network", "", "network", "internet", "red", "conexion", "connection", "conexiones"),
        S("wifi", "Wi-Fi", "Wi-Fi", [Net], "network-wifi", "", "wifi", "wireless", "inalambrica", "red wifi", "redes conocidas", "known networks"),
        S("ethernet", "Ethernet", "Ethernet", [Net], "network-ethernet", "", "ethernet", "cable de red", "red cableada", "wired"),
        S("vpn", "VPN", "VPN", [Net], "network-vpn", "", "vpn", "red privada virtual", "virtual private network"),
        S("proxy", "Proxy", "Proxy", [Net], "network-proxy", "", "proxy", "servidor proxy", "proxy server"),
        S("airplane", "Modo avión", "Airplane mode", [Net], "network-airplanemode", "", "airplane mode", "avion", "modo vuelo", "flight mode", "radios"),
        S("hotspot", "Zona con cobertura inalámbrica", "Mobile hotspot", [Net], "network-mobilehotspot", "", "hotspot", "mobile hotspot", "zona wifi", "compartir internet", "tethering", "punto de acceso", "zona con cobertura inalambrica movil"),
        S("datausage", "Uso de datos", "Data usage", [Net], "datausage", "", "data usage", "consumo de datos", "datos", "limite de datos", "metered", "conexion medida"),

        // --- Personalización ---
        S("personalization", "Personalización", "Personalization", [Per], "personalization", "", "personalizacion", "personalization", "apariencia", "appearance"),
        S("background", "Fondo", "Background", [Per], "personalization-background", "", "wallpaper", "background", "fondo de pantalla", "imagen de fondo", "desktop background"),
        S("darkmode", "Colores", "Colors", [Per], "colors", "", "dark mode", "light mode", "modo oscuro", "modo claro", "colores", "colors", "color de enfasis", "accent color", "tema oscuro"),
        S("themes", "Temas", "Themes", [Per], "themes", "", "themes", "tema", "theme", "temas de escritorio"),
        S("lockscreen", "Pantalla de bloqueo", "Lock screen", [Per], "lockscreen", "", "lock screen", "bloqueo", "pantalla de inicio de sesion"),
        S("start", "Inicio", "Start", [Per], "personalization-start", "", "start", "menu inicio", "start menu", "carpetas de inicio", "anclados", "pinned"),
        S("taskbar", "Barra de tareas", "Taskbar", [Per], "taskbar", "", "taskbar", "barra de tareas", "iconos de la bandeja", "system tray", "alineacion de la barra de tareas"),
        S("fonts", "Fuentes", "Fonts", [Per], "fonts", "", "fonts", "tipografias", "tipos de letra", "typefaces"),

        // --- Aplicaciones ---
        S("apps", "Aplicaciones instaladas", "Installed apps", [App], "appsfeatures", "", "apps", "installed apps", "programs", "programas", "desinstalar", "uninstall", "aplicaciones", "apps y caracteristicas", "apps features"),
        S("defaultapps", "Aplicaciones predeterminadas", "Default apps", [App], "defaultapps", "", "default apps", "predeterminadas", "navegador predeterminado", "default browser", "abrir con", "tipos de archivo"),
        S("startupapps", "Aplicaciones de inicio", "Startup", [App], "startupapps", "", "startup apps", "startup", "autostart", "inicio automatico", "programas de inicio"),
        S("offlinemaps", "Mapas sin conexión", "Offline maps", [App], "maps", "", "offline maps", "mapas", "maps", "descargar mapas"),
        S("videoplayback", "Reproducción de video", "Video playback", [App], "videoplayback", "", "video playback", "video", "reproduccion de video", "hdr de video", "video settings"),

        // --- Cuentas ---
        S("accounts", "Cuentas", "Accounts", [Acc], "yourinfo", "", "accounts", "cuenta", "account", "usuarios", "users"),
        S("yourinfo", "Tu información", "Your info", [Acc], "yourinfo", "", "your info", "foto de perfil", "profile picture", "cuenta microsoft", "microsoft account", "mi cuenta"),
        S("emailaccounts", "Correo y cuentas", "Email & accounts", [Acc], "emailandaccounts", "", "email and accounts", "correo", "email", "cuentas de correo", "mail"),
        S("signin", "Opciones de inicio de sesión", "Sign-in options", [Acc], "signinoptions", "", "sign-in options", "windows hello", "pin", "contrasena", "password", "huella digital", "fingerprint", "inicio de sesion"),
        S("family", "Familia", "Family", [Acc], "otherusers", "", "family", "otros usuarios", "other users", "agregar usuario", "add user", "control parental"),
        S("backup", "Copia de seguridad de Windows", "Windows Backup", [Acc], "backup", "", "windows backup", "backup", "copia de seguridad", "respaldo", "onedrive backup", "sincronizar", "sync"),

        // --- Hora e idioma ---
        S("timelanguage", "Hora e idioma", "Time & language", [Time], "dateandtime", "", "time and language", "hora", "idioma y hora"),
        S("datetime", "Fecha y hora", "Date & time", [Time], "dateandtime", "", "date and time", "clock", "time", "date", "reloj", "zona horaria", "time zone", "hora"),
        S("language", "Idioma y región", "Language & region", [Time], "regionlanguage", "", "language", "region", "idioma", "idiomas", "pais", "formato regional", "regional format", "teclado idioma"),
        S("speech", "Voz", "Speech", [Time], "speech", "", "speech", "voz", "idioma de voz", "speech language", "text to speech", "texto a voz"),

        // --- Juegos ---
        S("gaming", "Juegos", "Gaming", [Game], "gaming-gamebar", "", "gaming", "games", "gamer", "juego"),
        S("gamemode", "Modo de juego", "Game Mode", [Game], "gaming-gamemode", "", "game mode", "optimizar juegos", "rendimiento de juegos"),
        S("gamebar", "Game Bar", "Game Bar", [Game], "gaming-gamebar", "", "game bar", "xbox game bar", "barra de juegos"),
        S("captures", "Capturas", "Captures", [Game], "gaming-gamedvr", "", "captures", "captura de pantalla", "screen capture", "grabar pantalla", "screen recording", "game dvr", "clips"),

        // --- Accesibilidad ---
        S("accessibility", "Accesibilidad", "Accessibility", [Ease], "easeofaccess", "", "accessibility", "ease of access", "facilidad de acceso", "accesibilidad de windows"),
        S("textsize", "Tamaño del texto", "Text size", [Ease], "easeofaccess-display", "", "text size", "texto mas grande", "bigger text", "tamano de letra", "tamano del texto", "fuente grande"),
        S("visualeffects", "Efectos visuales", "Visual effects", [Ease], "easeofaccess-visualeffects", "", "visual effects", "animaciones", "animations", "efectos de animacion", "transparencia", "transparency", "barras de desplazamiento", "scroll bars"),
        S("mousepointer", "Puntero del mouse", "Mouse pointer", [Ease], "easeofaccess-cursorandpointersize", "", "mouse pointer", "puntero", "pointer", "cursor del mouse", "tamano del puntero", "touch indicator"),
        S("magnifier", "Lupa", "Magnifier", [Ease], "easeofaccess-magnifier", "", "magnifier", "zoom pantalla", "ampliar", "lupa de windows"),
        S("colorfilters", "Filtros de color", "Color filters", [Ease], "easeofaccess-colorfilter", "", "color filters", "daltonismo", "color blindness", "escala de grises", "grayscale", "invertir colores"),
        S("contrast", "Contraste", "Contrast themes", [Ease], "easeofaccess-highcontrast", "", "contrast themes", "alto contraste", "high contrast", "temas de contraste"),
        S("narrator", "Narrador", "Narrator", [Ease], "easeofaccess-narrator", "", "narrator", "lector de pantalla", "screen reader"),
        S("captions", "Subtítulos", "Captions", [Ease], "easeofaccess-closedcaptioning", "", "captions", "subtitulos", "closed captions", "subtitulos opcionales"),
        S("a11ykeyboard", "Teclado", "Keyboard", [Ease], "easeofaccess-keyboard", "", "keyboard", "teclado en pantalla", "on-screen keyboard", "teclas especiales", "sticky keys", "teclas rebote", "filter keys"),
        S("a11yspeech", "Voz", "Speech", [Ease], "easeofaccess-speechrecognition", "", "speech", "voz", "reconocimiento de voz", "speech recognition", "acceso por voz", "voice access", "dictado"),

        // --- Privacidad y seguridad ---
        S("privacy", "Privacidad y seguridad", "Privacy & security", [Priv], "privacy", "", "privacy", "privacidad", "seguridad", "security", "permisos", "permissions"),
        S("security", "Seguridad de Windows", "Windows Security", [Priv], "windowsdefender", "", "windows security", "defender", "antivirus", "microsoft defender", "firewall", "proteccion contra virus"),
        S("finddevice", "Buscar mi dispositivo", "Find my device", [Priv], "findmydevice", "", "find my device", "buscar dispositivo", "localizar dispositivo", "device tracking"),
        S("location", "Ubicación", "Location", [Priv], "privacy-location", "", "location", "ubicacion", "gps", "servicios de ubicacion", "location services"),
        S("camerapermissions", "Cámara", "Camera", [Priv], "privacy-webcam", "", "camera privacy", "permiso de camara", "camera permissions", "acceso a la camara", "camara"),
        S("micpermissions", "Micrófono", "Microphone", [Priv], "privacy-microphone", "", "microphone", "microfono", "mic", "permiso de microfono", "microphone privacy", "acceso al microfono"),

        // --- Windows Update ---
        S("update", "Windows Update", "Windows Update", [Upd], "windowsupdate", "", "windows update", "update", "actualizaciones", "actualizar", "actualizar windows", "upgrade"),
        S("updatehistory", "Historial de actualizaciones", "Update history", [Upd], "windowsupdate-history", "", "update history", "actualizaciones instaladas", "desinstalar actualizaciones", "uninstall updates"),
        S("updateoptions", "Opciones avanzadas de Windows Update", "Advanced options", [Upd], "windowsupdate-options", "", "advanced options", "opciones avanzadas", "actualizaciones opcionales", "optional updates", "optimizacion de distribucion", "delivery optimization"),
        S("insider", "Programa Windows Insider", "Windows Insider Program", [Upd], "windowsinsider", "", "windows insider", "insider", "insider program", "versiones preliminares", "canal dev", "beta"),
    ];
}
