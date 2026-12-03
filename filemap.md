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
src/ZeroStart.Core/Input/WinTapStateMachine.cs — lógica pura del toque solitario de Win (cuándo inyectar la máscara y abrir)
src/ZeroStart.Core/Input/Hotkey.cs — Hotkey + HotkeyModifiers (valores = MOD_*)
src/ZeroStart.Core/Input/KeyboardOptions.cs — opciones de teclado (WinKeyEnabled, atajo alternativo)
src/ZeroStart.Platform/Input/HookThread.cs — hilo dedicado con message loop para el hook y los hotkeys
src/ZeroStart.Platform/Input/KeyboardHook.cs — WH_KEYBOARD_LL: detecta el toque de Win, inyecta VK 0xE8 marcado
src/ZeroStart.Platform/Input/GlobalHotkeyService.cs — RegisterHotKey por id con callback (reutilizable para ventanas)
src/ZeroStart.Platform/Windowing/ForegroundWindow.cs — ForceForeground con fallback AttachThreadInput
tests/ZeroStart.Core.Tests/Input/ — tests de WinTapStateMachine
src/ZeroStart.Core/Search/Query.cs — Query.Parse, SearchPrefixes (>, /, =, "cb ", "w ", !), SearchSections
src/ZeroStart.Core/Search/FuzzyMatcher.cs — PreparedText (normalizado una vez) + Score sin allocations
src/ZeroStart.Core/Search/FrecencyStore.cs — frecencia (suma con decaimiento de 7 días) en memoria + SQLite
src/ZeroStart.Core/Search/SearchEngine.cs — providers en paralelo, ranking, merge por secciones, mejor coincidencia
src/ZeroStart.Core/Storage/Database.cs — conexiones SQLite (pragmas de bajo consumo) y migraciones al abrir
src/ZeroStart.Core/Storage/Migrations.cs — lista versionada de migraciones: agregar al final, nunca editar las existentes
src/ZeroStart.Core/Settings/ — AppSettings (árbol de defaults), SettingsStore (JSON atómico, Changed), JSON source-gen
tests/ZeroStart.Core.Tests/{Search,Storage,Settings}/ — tests del motor, storage y settings (FakeProvider para tests)
src/ZeroStart.Core/Calc/ — calculadora: Lexer, Parser (evaluación directa), Units, NumberFormatter (cultura), CalculatorEngine, CalculatorProvider
src/ZeroStart.Core/Clipboard/IClipboardWriter.cs — escribir texto al portapapeles (la implementa App/Platform)
tests/ZeroStart.Core.Tests/Calc/ — 251 casos de calculadora
