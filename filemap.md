# filemap

CLAUDE.md — reglas para agentes y comandos
filemap.md — este índice
Directory.Build.props — Nullable, ImplicitUsings, LangVersion, warnings como errores en Release
ZeroStart.sln — solución
docs/SPEC.md — especificación del MVP (features, arquitectura, diseño)
docs/PLAN.md — tareas, tiers y estado
docs/RESEARCH.md — análisis REA de Raycast para Windows y cómo se traduce a ZeroStart
src/ZeroStart.Core/ — sin WPF ni Win32: modelos, búsqueda, storage
src/ZeroStart.Core/AppPaths.cs — rutas de datos en %LOCALAPPDATA%\ZeroStart (EnsureCreated)
src/ZeroStart.Core/Search/ — contrato de búsqueda (solo interfaces y records): ISearchProvider, ISearchEngine, Query, SearchResult, ResultAction, Shortcut, IconRef, ActionContext
src/ZeroStart.Platform/ — Win32 vía CsWin32 (NativeMethods.txt / NativeMethods.json)
src/ZeroStart.Platform/Memory/WorkingSet.cs — recorte del working set del proceso
src/ZeroStart.Platform/Windowing/WindowEffects.cs — Mica oscuro y esquinas redondeadas por DWM
src/ZeroStart.Platform/Windowing/MonitorWorkArea.cs — work area/DPI del monitor bajo el cursor y colocación de la ventana
src/ZeroStart.App/ — WPF (WinExe): composición, ventana, tray
src/ZeroStart.App/App.xaml(.cs) — arranque: instancia única (mutex), DI, servidor de pipe
src/ZeroStart.App/PipeServer.cs — pipe "ZeroStart.Show" (cliente y servidor asíncrono)
src/ZeroStart.App/LauncherWindow.xaml(.cs) — ventana launcher (creada una vez, Show/Hide, Toggle)
src/ZeroStart.App/TrayService.cs — ícono de bandeja (Mostrar, Configuración, Salir)
src/ZeroStart.App/TrimService.cs — a los 30 s oculto: GC compactante + trim de working set
src/ZeroStart.App/runtimeconfig.template.json — System.GC.ConserveMemory=7
src/ZeroStart.App/app.manifest — DPI PerMonitorV2
tests/ZeroStart.Core.Tests/ — tests xUnit + FluentAssertions 7 de Core
