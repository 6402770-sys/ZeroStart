# ZeroStart

Un reemplazo del menú Inicio de Windows 11, al estilo Raycast: tocás la tecla Windows, empezás a escribir y encontrás apps, archivos, comandos, ventanas, portapapeles y snippets. Hecho en C# / .NET 10 / WPF, con prioridad en gastar poca CPU y poca RAM sin perder velocidad.

**[Descargar la última versión](https://github.com/6402770-sys/ZeroStart/releases/latest)** · [English below](#english)

## Features

- **F1 Activación:** la tecla Windows sola (o Alt+Space, configurable) abre y cierra el launcher; Esc o perder el foco lo cierra. Ícono en la bandeja.
- **F2 Apps:** búsqueda fuzzy sobre todas las apps (Win32 y MSIX) con íconos y acciones: abrir, ejecutar como administrador, abrir ubicación, desinstalar.
- **F3 Inicio:** anclados (reordenables arrastrando), recientes y categorías.
- **F4 Calculadora:** resultado inline con unidades, bases y porcentajes; Enter copia.
- **F5 Comandos de sistema:** bloquear, suspender, hibernar, reiniciar, apagar, cerrar sesión y accesos a la configuración de Windows.
- **F6 Web y quicklinks:** búsqueda en Google/DuckDuckGo/etc. y atajos con plantilla `{query}` (por ejemplo `yt gatos`).
- **F7 Archivos:** índice propio (SQLite) de las carpetas que elijas, siempre actualizado.
- **F8 Portapapeles:** historial de texto, imágenes y archivos con vista previa; Enter pega en la app anterior.
- **F9 Ventanas:** cambiar de ventana y ordenarlas (mitades, tercios, maximizar, centrar, siguiente monitor), con atajos globales opcionales.
- **F10 Snippets:** plantillas con `{date}`, `{time}` y `{clipboard}`, y autoexpansión por keyword.
- **F11 Configuración:** ventana propia con todas las opciones.
- **F12 Arranque:** inicia con Windows, instancia única y onboarding en el primer uso.
- **Explorar carpetas:** escribí una ruta (`C:\…`, `~\…`, `%TEMP%\…`) y navegá con Tab/→ para entrar y Retroceso para subir.
- **Acciones de archivo** como el menú contextual de Windows 11, con "Mostrar más opciones" para el menú completo.
- **Idiomas:** español e inglés (Configuración → General → Idioma).

## Requisitos

Windows 11 23H2 o posterior (x64). El ejecutable publicado es autocontenido: no hace falta instalar .NET.

## Instalación

Descargá `ZeroStart.exe` desde [Releases](https://github.com/6402770-sys/ZeroStart/releases/latest), copialo donde quieras y ejecutalo. Es un único ejecutable autocontenido. Como no está firmado, Windows SmartScreen puede avisar la primera vez: "Más información" → "Ejecutar de todas formas".

Para compilarlo vos:

```powershell
dotnet publish src/ZeroStart.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

Queda en `src\ZeroStart.App\bin\Release\net10.0-windows10.0.22621.0\win-x64\publish\`. Es un único `ZeroStart.App.exe` (los `.pdb` son opcionales): copialo donde quieras y ejecutalo. La primera vez extrae sus DLL nativas a una caché de .NET en %TEMP% y aparece una pantalla de bienvenida donde elegís si usar la tecla Windows y si iniciar con Windows.

Para desarrollar: `dotnet build ZeroStart.sln`, `dotnet test ZeroStart.sln` y `dotnet run --project src/ZeroStart.App`. Las compilaciones Debug nunca tocan el registro de Windows.

## Uso

- **Abrir:** tecla Windows (sola) o Alt+Space. Win+E y el resto de los atajos de Windows siguen funcionando.
- **Prefijos de búsqueda:**

  | Prefijo | Qué busca |
  |---|---|
  | `>` | comandos del sistema y de ventanas |
  | `/` | archivos |
  | `=` | calculadora |
  | `cb ` | historial del portapapeles |
  | `w ` | ventanas abiertas |
  | `!` | snippets |

- **Teclas del launcher:** ↑ ↓ mover · ← → moverse en la grilla · Tab cambiar de zona · Enter acción principal · Ctrl+Enter acción secundaria · Ctrl+K panel de acciones · Ctrl+1…9 abrir el anclado N · Esc limpiar o cerrar.
- **Segunda ejecución:** lanzar el `.exe` otra vez muestra el launcher de la instancia que ya corre.

## Configuración

Desde el ícono de la bandeja (Configuración) o el engranaje del launcher: General, Apps y categorías, Archivos, Portapapeles, Snippets, Web y quicklinks, Ventanas, Atajos y Apariencia (tema del sistema, claro u oscuro). Los cambios se aplican en caliente, salvo el idioma y el cambio de fondo entre Sólido y Acrílico/Mica, que piden reiniciar.

## Datos y privacidad

Todo se guarda en `%LOCALAPPDATA%\ZeroStart`: `settings.json`, la base `zerostart.db` (frecencia y portapapeles; si se corrompe se rescata sola y la dañada queda como `zerostart.corrupt-*.db`), el índice de archivos `files.db` (descartable: si se corrompe se borra y se reindexa), `storage.log` (eventos de esas recuperaciones), la caché de íconos y las imágenes del portapapeles.

- Todo es local: ZeroStart no tiene telemetría ni cuentas y no envía nada por la red. Lo único que sale de tu equipo es lo que vos abrís explícitamente (por ejemplo, una búsqueda web en tu navegador).
- El historial del portapapeles y los snippets nunca salen de la máquina. La retención es configurable (500 entradas o 30 días por defecto).
- Podés excluir apps del portapapeles y de la autoexpansión (por defecto KeePassXC, 1Password y Bitwarden), y la autoexpansión se omite en campos de contraseña.

## Desinstalar

1. Salí desde el ícono de la bandeja (Salir).
2. Desactivá "Iniciar con Windows" en Configuración antes de salir, o borrá el valor `ZeroStart` de `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
3. Borrá la carpeta del programa y `%LOCALAPPDATA%\ZeroStart`.

## Rendimiento

Medido en el ejecutable Release publicado (mediana de 3 corridas; ver `docs/PLAN.md` para el detalle).

| Métrica | Objetivo | Medido |
|---|---|---|
| RAM oculto > 30 s, working set | ≤ 40 MB | 11,6 MB |
| RAM oculto > 30 s, private bytes | ≤ 70 MB | 61,3 MB |
| CPU en reposo (60 s oculto) | ≈ 0 | 31 ms de CPU en 60 s (≈ 0,05 %) |
| RAM con el launcher abierto (Inicio), private bytes | ≤ 120 MB | 76,6 MB |
| RAM con resultados de búsqueda, private bytes | ≤ 120 MB | 84,8 MB |
| Apertura en caliente (orden de mostrar → primer frame) | ≤ 100 ms | 8,3 ms |
| Apertura después del trim | ≤ 300 ms | 69,2 ms |
| Búsqueda de apps (hilo UI, aplicar resultados) | ≤ 16 ms | 0,5–1 ms (5,6 ms la primera) |
| Búsqueda de apps (motor, hilo del pool) | n/a | 1,5–2,8 ms (8 ms la primera) |

Por modo de fondo (build publicado, mediana de 3 corridas, ZS_PERF=1, ocultar = más de 35 s tras ocultar):

| Modo | Private bytes oculto | Working set oculto | Private bytes abierto (tras trim) | Apertura en frío / en caliente / tras trim | CPU 60 s oculto |
|---|---|---|---|---|---|
| Sólido (SoftwareOnly) | 66,6 MB | 19,1 MB | 79,1 MB | ~18 / ~16 / 14,6 ms | 62 ms |
| Acrílico (hardware) | 94,7 MB (> 70) | 19,0 MB | 105,4 MB | 21,3 / 13,2 / 15,9 ms | 31 ms |
| Mica (hardware) | 101,0 MB (> 70) | 20,1 MB | 108,3 MB | 17,3 / 13,1 / 15,5 ms | 31 ms |

Acrílico y Mica superan el objetivo de 70 MB oculto (usan D3D); con el launcher abierto sin trim previo llegan a 114-141 MB.
Se mide con `ZS_PERF=1` (escribe `%LOCALAPPDATA%\ZeroStart\perf.log`; sin esa variable no cuesta nada). El tiempo de apertura es hasta el primer frame renderizado (render por software).

## English

ZeroStart is a Raycast-style replacement for the Windows 11 Start menu: tap the Windows key, start typing and find apps, files, commands, windows, clipboard history and snippets. Built with C# / .NET 10 / WPF, focused on very low CPU and RAM use without losing speed.

- **Download:** get `ZeroStart.exe` from [Releases](https://github.com/6402770-sys/ZeroStart/releases/latest) and run it (single self-contained file, Windows 11 23H2+ x64). It is not code-signed, so SmartScreen may warn the first time: "More info" → "Run anyway".
- **Language:** the UI follows your Windows language (Spanish or English); change it in Settings → General → Language.
- **Open:** Windows key (tap) or Alt+Space. Prefixes: `>` commands, `/` files, `=` calculator, `cb ` clipboard, `w ` windows, `!` snippets. Type a path (`C:\…`, `~\…`) to browse folders.
- **Privacy:** everything stays local in `%LOCALAPPDATA%\ZeroStart`. No telemetry, no accounts, nothing sent over the network.
- **Uninstall:** turn off "Start with Windows", quit from the tray icon, then delete the exe and `%LOCALAPPDATA%\ZeroStart`.

## Licencia / License

[MIT](LICENSE)
