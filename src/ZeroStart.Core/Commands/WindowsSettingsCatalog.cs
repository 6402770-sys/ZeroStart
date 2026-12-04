namespace ZeroStart.Core.Commands;

/// <summary>Una página de Configuración de Windows 11. <see cref="Subtitle"/> es la ruta como la muestra Windows ("Configuración › Accesibilidad › Efectos visuales").</summary>
public sealed record WindowsSetting(string Id, string Title, string Subtitle, string Uri, string Glyph, string[] Aliases);

/// <summary>Catálogo de páginas de Configuración de Windows (datos puros). Los ids son estables: la frecuencia se guarda por id ("cmd:" + id).</summary>
public static class WindowsSettingsCatalog
{
    private const string Root = "Configuración";
    private const string Sys = "Sistema";
    private const string Dev = "Bluetooth y dispositivos";
    private const string Net = "Red e Internet";
    private const string Per = "Personalización";
    private const string App = "Aplicaciones";
    private const string Acc = "Cuentas";
    private const string Time = "Hora e idioma";
    private const string Game = "Juegos";
    private const string Ease = "Accesibilidad";
    private const string Priv = "Privacidad y seguridad";
    private const string Upd = "Windows Update";

    private static WindowsSetting S(string id, string title, string[] path, string page, string glyph, params string[] aliases) =>
        new(id, title, Subtitle(title, path), "ms-settings:" + page, glyph, aliases);

    /// <summary>Ruta de la página: Configuración › {padres} › {título}; las de primer nivel ya llevan su nombre en <paramref name="path"/>.</summary>
    private static string Subtitle(string title, string[] path)
    {
        var parts = new List<string> { Root };
        parts.AddRange(path);
        if (parts[^1] != title) parts.Add(title);
        return string.Join(" › ", parts);
    }

    /// <summary>Todas las páginas, sin orden particular.</summary>
    public static IReadOnlyList<WindowsSetting> All { get; } =
    [
        // --- Raíz y Sistema ---
        S("settings", "Configuración", [], "", "", "settings", "ajustes", "preferences", "preferencias"),
        S("system", "Sistema", ["Sistema"], "display", "", "system", "sistema de windows"),
        S("display", "Pantalla", [Sys], "display", "", "display", "screen", "monitor", "brillo", "brightness", "pantallas"),
        S("scale", "Escala y diseño", [Sys, "Pantalla"], "display", "", "escala", "resolucion", "scale", "resolution", "dpi", "zoom", "orientacion", "layout"),
        S("nightlight", "Luz nocturna", [Sys, "Pantalla"], "nightlight", "", "night light", "luz azul", "blue light", "modo nocturno", "calido"),
        S("hdr", "HDR", [Sys, "Pantalla"], "display-advancedcolor", "", "hdr", "alto rango dinamico", "high dynamic range", "windows hd color", "color avanzado"),
        S("sound", "Sonido", [Sys], "sound", "", "sound", "audio", "volumen", "volume", "altavoces", "speakers", "microfono entrada"),
        S("notifications", "Notificaciones", [Sys], "notifications", "", "notifications", "alerts", "avisos", "alertas"),
        S("focus", "Modo de concentración", [Sys], "quietmomentshome", "", "concentracion", "focus", "focus assist", "no molestar", "do not disturb", "asistente de concentracion"),
        S("power", "Energía y batería", [Sys], "powersleep", "", "power", "battery", "bateria", "energia", "batterysaver", "ahorro de bateria", "suspension", "sleep"),
        S("storage", "Almacenamiento", [Sys], "storagesense", "", "storage", "disk space", "disco", "espacio en disco", "sensor de almacenamiento", "storage sense"),
        S("multitasking", "Multitarea", [Sys], "multitasking", "", "multitasking", "snap", "ajustar ventanas", "escritorios virtuales", "virtual desktops"),
        S("clipboard", "Portapapeles", [Sys], "clipboard", "", "clipboard", "historial del portapapeles", "clipboard history"),
        S("project", "Proyectar en este equipo", [Sys], "project", "", "project", "proyectar", "cast", "second screen", "segunda pantalla", "miracast"),
        S("remotedesktop", "Escritorio remoto", [Sys], "remotedesktop", "", "remote desktop", "rdp", "conexion remota", "remote"),
        S("about", "Acerca de", [Sys], "about", "", "about", "informacion del sistema", "system info", "nombre del equipo", "pc name", "especificaciones", "version de windows"),
        S("troubleshoot", "Solucionar problemas", [Sys], "troubleshoot", "", "troubleshoot", "troubleshooter", "diagnostico", "reparar", "problemas"),
        S("recovery", "Recuperación", [Sys], "recovery", "", "recovery", "restablecer este equipo", "reset this pc", "restaurar", "reset"),
        S("activation", "Activación", [Sys], "activation", "", "activation", "activar windows", "activate windows", "licencia", "product key", "clave de producto"),

        // --- Bluetooth y dispositivos ---
        S("bluetooth", "Bluetooth y dispositivos", ["Bluetooth y dispositivos"], "bluetooth", "", "bluetooth", "dispositivos", "devices", "emparejar", "pair"),
        S("printers", "Impresoras y escáneres", [Dev], "printers", "", "impresora", "impresoras", "escaner", "escaneres", "printer", "printers", "scanner"),
        S("mouse", "Mouse", [Dev], "mousetouchpad", "", "mouse", "raton", "cursor", "touchpad", "velocidad del puntero", "pointer speed"),
        S("touchpad", "Panel táctil", [Dev], "devices-touchpad", "", "touchpad", "trackpad", "panel tactil", "gestos", "gestures"),
        S("keyboard", "Escritura", [Dev], "typing", "", "keyboard", "typing", "teclado", "autocorreccion", "autocorrect", "sugerencias de texto"),
        S("pen", "Lápiz y Windows Ink", [Dev], "pen", "", "pen", "lapiz", "windows ink", "stylus"),
        S("autoplay", "Reproducción automática", [Dev], "autoplay", "", "autoplay", "autorun", "dispositivos extraibles"),
        S("usb", "USB", [Dev], "usb", "", "usb", "puertos usb", "usb ports"),
        S("cameras", "Cámaras", [Dev], "camera", "", "cameras", "camara", "camera", "webcam"),

        // --- Red e Internet ---
        S("network", "Red e Internet", ["Red e Internet"], "network", "", "network", "internet", "red", "conexion", "connection", "conexiones"),
        S("wifi", "Wi-Fi", [Net], "network-wifi", "", "wifi", "wireless", "inalambrica", "red wifi", "redes conocidas", "known networks"),
        S("ethernet", "Ethernet", [Net], "network-ethernet", "", "ethernet", "cable de red", "red cableada", "wired"),
        S("vpn", "VPN", [Net], "network-vpn", "", "vpn", "red privada virtual", "virtual private network"),
        S("proxy", "Proxy", [Net], "network-proxy", "", "proxy", "servidor proxy", "proxy server"),
        S("airplane", "Modo avión", [Net], "network-airplanemode", "", "airplane mode", "avion", "modo vuelo", "flight mode", "radios"),
        S("hotspot", "Zona con cobertura inalámbrica", [Net], "network-mobilehotspot", "", "hotspot", "mobile hotspot", "zona wifi", "compartir internet", "tethering", "punto de acceso", "zona con cobertura inalambrica movil"),
        S("datausage", "Uso de datos", [Net], "datausage", "", "data usage", "consumo de datos", "datos", "limite de datos", "metered", "conexion medida"),

        // --- Personalización ---
        S("personalization", "Personalización", ["Personalización"], "personalization", "", "personalizacion", "personalization", "apariencia", "appearance"),
        S("background", "Fondo", [Per], "personalization-background", "", "wallpaper", "background", "fondo de pantalla", "imagen de fondo", "desktop background"),
        S("darkmode", "Colores", [Per], "colors", "", "dark mode", "light mode", "modo oscuro", "modo claro", "colores", "colors", "color de enfasis", "accent color", "tema oscuro"),
        S("themes", "Temas", [Per], "themes", "", "themes", "tema", "theme", "temas de escritorio"),
        S("lockscreen", "Pantalla de bloqueo", [Per], "lockscreen", "", "lock screen", "bloqueo", "pantalla de inicio de sesion"),
        S("start", "Inicio", [Per], "personalization-start", "", "start", "menu inicio", "start menu", "carpetas de inicio", "anclados", "pinned"),
        S("taskbar", "Barra de tareas", [Per], "taskbar", "", "taskbar", "barra de tareas", "iconos de la bandeja", "system tray", "alineacion de la barra de tareas"),
        S("fonts", "Fuentes", [Per], "fonts", "", "fonts", "tipografias", "tipos de letra", "typefaces"),

        // --- Aplicaciones ---
        S("apps", "Aplicaciones instaladas", [App], "appsfeatures", "", "apps", "installed apps", "programs", "programas", "desinstalar", "uninstall", "aplicaciones", "apps y caracteristicas", "apps features"),
        S("defaultapps", "Aplicaciones predeterminadas", [App], "defaultapps", "", "default apps", "predeterminadas", "navegador predeterminado", "default browser", "abrir con", "tipos de archivo"),
        S("startupapps", "Aplicaciones de inicio", [App], "startupapps", "", "startup apps", "startup", "autostart", "inicio automatico", "programas de inicio"),
        S("offlinemaps", "Mapas sin conexión", [App], "maps", "", "offline maps", "mapas", "maps", "descargar mapas"),
        S("videoplayback", "Reproducción de video", [App], "videoplayback", "", "video playback", "video", "reproduccion de video", "hdr de video", "video settings"),

        // --- Cuentas ---
        S("accounts", "Cuentas", ["Cuentas"], "yourinfo", "", "accounts", "cuenta", "account", "usuarios", "users"),
        S("yourinfo", "Tu información", [Acc], "yourinfo", "", "your info", "foto de perfil", "profile picture", "cuenta microsoft", "microsoft account", "mi cuenta"),
        S("emailaccounts", "Correo y cuentas", [Acc], "emailandaccounts", "", "email and accounts", "correo", "email", "cuentas de correo", "mail"),
        S("signin", "Opciones de inicio de sesión", [Acc], "signinoptions", "", "sign-in options", "windows hello", "pin", "contrasena", "password", "huella digital", "fingerprint", "inicio de sesion"),
        S("family", "Familia", [Acc], "otherusers", "", "family", "otros usuarios", "other users", "agregar usuario", "add user", "control parental"),
        S("backup", "Copia de seguridad de Windows", [Acc], "backup", "", "windows backup", "backup", "copia de seguridad", "respaldo", "onedrive backup", "sincronizar", "sync"),

        // --- Hora e idioma ---
        S("timelanguage", "Hora e idioma", ["Hora e idioma"], "dateandtime", "", "time and language", "hora", "idioma y hora"),
        S("datetime", "Fecha y hora", [Time], "dateandtime", "", "date and time", "clock", "time", "date", "reloj", "zona horaria", "time zone", "hora"),
        S("language", "Idioma y región", [Time], "regionlanguage", "", "language", "region", "idioma", "idiomas", "pais", "formato regional", "regional format", "teclado idioma"),
        S("speech", "Voz", [Time], "speech", "", "speech", "voz", "idioma de voz", "speech language", "text to speech", "texto a voz"),

        // --- Juegos ---
        S("gaming", "Juegos", ["Juegos"], "gaming-gamebar", "", "gaming", "games", "gamer", "juego"),
        S("gamemode", "Modo de juego", [Game], "gaming-gamemode", "", "game mode", "optimizar juegos", "rendimiento de juegos"),
        S("gamebar", "Game Bar", [Game], "gaming-gamebar", "", "game bar", "xbox game bar", "barra de juegos"),
        S("captures", "Capturas", [Game], "gaming-gamedvr", "", "captures", "captura de pantalla", "screen capture", "grabar pantalla", "screen recording", "game dvr", "clips"),

        // --- Accesibilidad ---
        S("accessibility", "Accesibilidad", ["Accesibilidad"], "easeofaccess", "", "accessibility", "ease of access", "facilidad de acceso", "accesibilidad de windows"),
        S("textsize", "Tamaño del texto", [Ease], "easeofaccess-display", "", "text size", "texto mas grande", "bigger text", "tamano de letra", "tamano del texto", "fuente grande"),
        S("visualeffects", "Efectos visuales", [Ease], "easeofaccess-visualeffects", "", "visual effects", "animaciones", "animations", "efectos de animacion", "transparencia", "transparency", "barras de desplazamiento", "scroll bars"),
        S("mousepointer", "Puntero del mouse", [Ease], "easeofaccess-cursorandpointersize", "", "mouse pointer", "puntero", "pointer", "cursor del mouse", "tamano del puntero", "touch indicator"),
        S("magnifier", "Lupa", [Ease], "easeofaccess-magnifier", "", "magnifier", "zoom pantalla", "ampliar", "lupa de windows"),
        S("colorfilters", "Filtros de color", [Ease], "easeofaccess-colorfilter", "", "color filters", "daltonismo", "color blindness", "escala de grises", "grayscale", "invertir colores"),
        S("contrast", "Contraste", [Ease], "easeofaccess-highcontrast", "", "contrast themes", "alto contraste", "high contrast", "temas de contraste"),
        S("narrator", "Narrador", [Ease], "easeofaccess-narrator", "", "narrator", "lector de pantalla", "screen reader"),
        S("captions", "Subtítulos", [Ease], "easeofaccess-closedcaptioning", "", "captions", "subtitulos", "closed captions", "subtitulos opcionales"),
        S("a11ykeyboard", "Teclado", [Ease], "easeofaccess-keyboard", "", "keyboard", "teclado en pantalla", "on-screen keyboard", "teclas especiales", "sticky keys", "teclas rebote", "filter keys"),
        S("a11yspeech", "Voz", [Ease], "easeofaccess-speechrecognition", "", "speech", "voz", "reconocimiento de voz", "speech recognition", "acceso por voz", "voice access", "dictado"),

        // --- Privacidad y seguridad ---
        S("privacy", "Privacidad y seguridad", ["Privacidad y seguridad"], "privacy", "", "privacy", "privacidad", "seguridad", "security", "permisos", "permissions"),
        S("security", "Seguridad de Windows", [Priv], "windowsdefender", "", "windows security", "defender", "antivirus", "microsoft defender", "firewall", "proteccion contra virus"),
        S("finddevice", "Buscar mi dispositivo", [Priv], "findmydevice", "", "find my device", "buscar dispositivo", "localizar dispositivo", "device tracking"),
        S("location", "Ubicación", [Priv], "privacy-location", "", "location", "ubicacion", "gps", "servicios de ubicacion", "location services"),
        S("camerapermissions", "Cámara", [Priv], "privacy-webcam", "", "camera privacy", "permiso de camara", "camera permissions", "acceso a la camara", "camara"),
        S("micpermissions", "Micrófono", [Priv], "privacy-microphone", "", "microphone", "microfono", "mic", "permiso de microfono", "microphone privacy", "acceso al microfono"),

        // --- Windows Update ---
        S("update", "Windows Update", ["Windows Update"], "windowsupdate", "", "windows update", "update", "actualizaciones", "actualizar", "actualizar windows", "upgrade"),
        S("updatehistory", "Historial de actualizaciones", [Upd], "windowsupdate-history", "", "update history", "actualizaciones instaladas", "desinstalar actualizaciones", "uninstall updates"),
        S("updateoptions", "Opciones avanzadas de Windows Update", [Upd], "windowsupdate-options", "", "advanced options", "opciones avanzadas", "actualizaciones opcionales", "optional updates", "optimizacion de distribucion", "delivery optimization"),
        S("insider", "Programa Windows Insider", [Upd], "windowsinsider", "", "windows insider", "insider", "insider program", "versiones preliminares", "canal dev", "beta"),
    ];
}
