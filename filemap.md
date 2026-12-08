# filemap

CLAUDE.md — reglas para agentes y comandos
filemap.md — este índice
Directory.Build.props — Nullable, ImplicitUsings, LangVersion, warnings como errores en Release
ZeroStart.sln — solución
docs/SPEC.md — especificación del MVP (features, arquitectura, diseño)
docs/PLAN.md — tareas, tiers y estado
src/ZeroStart.Core/ — sin WPF ni Win32: modelos, búsqueda, storage
src/ZeroStart.Core/AppPaths.cs — rutas de datos en %LOCALAPPDATA%\ZeroStart (EnsureCreated)
src/ZeroStart.Core/Localization/L.cs — idioma de la UI (es/en): L.T(es, en), L.Culture, Resolve("System"|"es"|"en"); se fija una vez al arrancar
src/ZeroStart.Core/Localization/LangCache.cs — cache por idioma para catálogos con textos L.T (se reconstruye si cambia el idioma; no se evalúa al inicializar el tipo)
src/ZeroStart.App/Loc.cs — markup extension {l:T 'es', 'en'} para textos de XAML
tests/ZeroStart.Core.Tests/Localization/LTests.cs — tests de L y la colección sin paralelismo "Idioma global" para tests en inglés
tests/ZeroStart.Core.Tests/Localization/EnglishTextsTests.cs — textos visibles de Core en inglés (acciones, carpeta, saludo, comandos) y búsqueda en ambos idiomas
src/ZeroStart.Core/Search/ — contrato de búsqueda (solo interfaces y records): ISearchProvider, ISearchEngine, Query, SearchResult, ResultAction, Shortcut, IconRef, ActionContext
src/ZeroStart.Platform/ — Win32 vía CsWin32 (NativeMethods.txt / NativeMethods.json)
src/ZeroStart.Platform/Memory/WorkingSet.cs — recorte del working set del proceso
src/ZeroStart.Platform/Windowing/WindowEffects.cs — ApplyBackdrop (Acrílico/Mica/Sólido por DWM), esquinas redondeadas y modo oscuro/claro
src/ZeroStart.Platform/Windowing/MonitorWorkArea.cs — work area/DPI del monitor bajo el cursor y colocación de la ventana
src/ZeroStart.App/ — WPF (WinExe): composición, ventana, tray
src/ZeroStart.App/App.xaml(.cs) — arranque: instancia única (mutex), DI, servidor de pipe
src/ZeroStart.App/ZeroBarClient.cs — cliente del pipe "ZeroBar.Control": pide `get-start-anchor` (tope 50 ms, nunca lanza) para abrir la launcher en el botón Zero con la tecla Windows
src/ZeroStart.App/PipeServer.cs — pipe "ZeroStart.Show" (cliente y servidor asíncrono): comandos "show" (segunda ejecución), "toggle-at bottom|top x y" (ZeroBar) y "quit" (`--quit`, lo usa el instalador)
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
src/ZeroStart.Core/Storage/Database.cs — conexiones SQLite (pragmas de bajo consumo), migraciones al abrir, IsCorruption (CORRUPT 11 / NOTADB 26) y barrera SetReadyGate que hace esperar a Open/HoldOpen
src/ZeroStart.Core/Storage/Migrations.cs — migraciones versionadas (agregar al final, nunca editar): All = zerostart.db (launches, clipboard; la 4 quita las tablas de archivos), Files = files.db
src/ZeroStart.Core/Settings/ — AppSettings (árbol de defaults), SettingsStore (JSON atómico, Changed), JSON source-gen
src/ZeroStart.Core/Files/FileIndexer.cs — indexador SQLite+FTS5: carpetas del usuario (con watcher) + modo Liviano (raíces livianas: solo carpetas, 4 niveles) o Completo (unidades fijas enteras, opción "incluir sistema"); sin watcher fuera de las carpetas del usuario
src/ZeroStart.Core/Files/FilesDatabase.cs — files.db (índice descartable): conexiones con conteo, ReportCorruption/Recover (borra db+wal+shm), una recuperación por sesión y luego desactivado hasta "Reindexar"; Open lanza IndexUnavailableException si no hay índice
src/ZeroStart.Core/Storage/UserDatabaseMaintenance.cs — mantenimiento de arranque de zerostart.db (migra quitando tablas de archivos + VACUUM, quick_check, rescate fila por fila y renombrado a zerostart.corrupt-*.db, máx. 2)
src/ZeroStart.App/StorageLog.cs — storage.log (una línea por evento de corrupción/rescate/migración)
tests/ZeroStart.Core.Tests/Storage/UserDatabaseMaintenanceTests.cs — tests de migración, rescate (páginas dañadas, NOTADB, solo las 2 últimas copias) y barrera de apertura
tests/ZeroStart.Core.Tests/Files/FilesRecoveryTests.cs — tests de files.db corrupta (recrear + reindexar), búsqueda sin excepción, desactivado tras la 2ª, cambio de modo
src/ZeroStart.Core/Files/LightRoots.cs — raíces secundarias del indexador: Default() (Archivos de programa + otras unidades fijas) y FixedDrives() (todas las fijas)
tests/ZeroStart.Core.Tests/Files/IndexModeTests.cs — tests de los modos de indexación Liviano/Completo y carpetas del sistema
tests/ZeroStart.Core.Tests/{Search,Storage,Settings}/ — tests del motor, storage y settings (FakeProvider para tests)
src/ZeroStart.Core/Calc/ — calculadora: Lexer, Parser (evaluación directa), Units, NumberFormatter (cultura), CalculatorEngine, CalculatorProvider
src/ZeroStart.Core/Clipboard/IClipboardWriter.cs — escribir texto al portapapeles (la implementa App/Platform)
tests/ZeroStart.Core.Tests/Calc/ — 251 casos de calculadora
src/ZeroStart.Core/Apps/IAppCatalog.cs — IAppCatalog (Apps, Changed) y AppEntry (Id "app:…", Name, Category, Icon, Prepared)
src/ZeroStart.Core/Apps/RefreshScheduler.cs — coordinador puro de refrescos del catálogo: pendiente (nunca se pierde uno pedido en curso) y reintentos a los 2/5/15 s del último evento; reloj y temporizador inyectables (tests en Apps/RefreshSchedulerTests)
src/ZeroStart.Core/Apps/IAppLauncher.cs — IAppLauncher: lanza una app del catálogo desde la vista Inicio (T5 lo implementa)
src/ZeroStart.Core/Apps/Categories.cs — categorías por defecto con su glifo Fluent y GlyphFor
src/ZeroStart.Core/Icons/IIconSource.cs — IIconSource: ruta de PNG por IconRef y tamaño (T5 lo implementa en Platform)
src/ZeroStart.Core/Commands/IPowerCommands.cs — Lock/Sleep/SignOut/Restart/Shutdown para el menú de energía (T7)
src/ZeroStart.Platform/Identity/UserInfo.cs — nombre para mostrar (GetUserNameEx) y ruta de la foto de cuenta (HKLM AccountPicture, valores Image32..96 del SID)
src/ZeroStart.App/Backend.cs — BackendLoader: crea FrecencyStore + SearchEngine en un hilo del pool al arrancar
src/ZeroStart.App/Converters.cs — conversores de visibilidad (inverso de bool, no vacío)
src/ZeroStart.App/Icons/IconImageCache.cs — caché LRU (300) de BitmapImage congelados con DecodePixelWidth
src/ZeroStart.App/Icons/IconView.cs — ícono liviano (OnRender): glifo Fluent o imagen del caché, carga solo al realizarse
src/ZeroStart.App/ViewModels/LauncherViewModel.cs — estado del launcher: búsqueda con debounce, Inicio, categorías, zonas, panel Ctrl+K, anclados
src/ZeroStart.App/ViewModels/LauncherViewModel.Explore.cs — modo exploración de carpetas (F5d): enumeración en el pool con caché de la carpeta actual, entrar (Tab/→/Enter) y subir (Retroceso)
src/ZeroStart.App/ViewModels/RowViewModels.cs — view-models de filas/tiles/acciones y RelativeTime
src/ZeroStart.Core/Apps/CategoryResolver.cs — categoría de una app: override → exe/AUMID exactos → carpeta Menú Inicio (Sistema) → keywords del nombre → "Accesorios" → Otros
src/ZeroStart.Core/Apps/categories.json — tabla de reglas embebida (exe, prefijo AUMID, palabras del nombre) por categoría
src/ZeroStart.Core/Apps/AppsProvider.cs — provider "apps": fuzzy (score mínimo 0.45), máx. 8; BuildActions (Abrir, admin, ubicación, desinstalar) compartido con la vista Inicio
tests/ZeroStart.Core.Tests/Apps/ — tests de CategoryResolver, AppsProvider y RefreshScheduler
src/ZeroStart.Platform/Shell/AppsFolderEnumerator.cs — enumera shell:AppsFolder (IShellItem, STA) con filtro de no-apps
src/ZeroStart.Platform/Shell/StartMenuFolders.cs — mapa nombre de .lnk → carpeta de primer nivel del Menú Inicio
src/ZeroStart.Platform/Shell/AppCatalog.cs — IAppCatalog en memoria; refresca por watchers del Menú Inicio (.lnk y carpetas), eventos de PackageCatalog (MSIX) y por antigüedad (>1 min al mostrar), vía RefreshScheduler
src/ZeroStart.Platform/Shell/IconService.cs — IIconSource: IShellItemImageFactory → PNG en %LOCALAPPDATA%\ZeroStart\icons (clave sha1_tamaño, 30 días)
src/ZeroStart.Platform/Shell/PngWriter.cs — codificador PNG RGBA mínimo (sin WIC ni System.Drawing)
src/ZeroStart.Platform/Shell/AppLauncher.cs — IAppLauncher: IApplicationActivationManager (MSIX) o explorer shell:AppsFolder\…; runas; abrir ubicación; Configuración
src/ZeroStart.Platform/Shell/StaWorker.cs — hilo STA con cola (se apaga a los 30 s ociosos) y helper de hilo STA descartable
src/ZeroStart.Platform/Shell/ShellStrings.cs — lectura de strings de IShellItem/IShellItem2 liberando la memoria COM
src/ZeroStart.App/WpfClipboardWriter.cs — IClipboardWriter en el hilo UI con 5 reintentos (CLIPBRD_E_CANT_OPEN)
src/ZeroStart.App/DebugPower.cs — solo Debug: ZS_NOPOWER=1 reemplaza los comandos de energía por no-ops (pruebas en vivo)
src/ZeroStart.Core/Clipboard/ClipboardEntry.cs — ClipboardEntry (Text/Image/Files), ClipboardKind y NewClipboardEntry
src/ZeroStart.Core/Clipboard/ClipboardStore.cs — historial en SQLite (tabla clipboard): dedupe por hash, búsqueda, fijar, borrar, retención (cantidad/días + PNG)
src/ZeroStart.Core/Clipboard/ClipboardProvider.cs — provider "clipboard" (prefijo "cb "): 50/3 resultados, acciones Pegar/Copiar/Fijar/Eliminar y vista previa
src/ZeroStart.Core/Clipboard/IPasteService.cs — IPasteService: pegar texto/imagen/archivos en la ventana previa (restoreOriginal para snippets) y copiar
src/ZeroStart.Core/Search/ResultPreview.cs — ResultPreview (Text, ImagePath, Files, Meta): vista previa opcional de un SearchResult
src/ZeroStart.Core/RelativeTime.cs — tiempo relativo en español ("hace 5 min", "ayer")
src/ZeroStart.Platform/Clipboard/ClipboardListener.cs — ventana message-only + AddClipboardFormatListener; filtra apps excluidas/formatos de opt-out/marcador interno; guarda en el pool
src/ZeroStart.Platform/Clipboard/ClipboardNative.cs — lectura/escritura cruda del portapapeles (CsWin32): texto, HDROP, DIB↔BGRA, DIBV5+PNG, marcador "ZeroStart.Internal"
src/ZeroStart.Platform/Clipboard/PasteService.cs — IPasteService: escribe, devuelve el foco a la ventana previa, SendInput Ctrl+V y restaura el portapapeles opcionalmente
src/ZeroStart.Platform/Clipboard/PngReader.cs — lector mínimo de los PNG de PngWriter (RGBA, filtro 0) para volver a escribir imágenes al portapapeles
src/ZeroStart.Platform/Windowing/PreviousWindowTracker.cs — HWND en primer plano antes de mostrar el launcher (lo usan PasteService y T10)
tests/ZeroStart.Core.Tests/Clipboard/ — tests de ClipboardStore (dedupe, retención, búsqueda) y ClipboardProvider
src/ZeroStart.Core/Windows/WindowLayouts.cs — geometría pura de layouts (mitades, tercios, centrar, siguiente monitor) con PxRect y FrameInsets del borde invisible
src/ZeroStart.Core/Windows/IWindowService.cs — IWindowService (enumerar, aplicar layout, maximizar, cerrar, activar…) y WindowInfo; lo implementa Platform
src/ZeroStart.Core/Windows/WindowCommandCatalog.cs — catálogo único de comandos de ventana (ids window.*, títulos, alias, glifo) para el provider y los atajos
src/ZeroStart.Core/Windows/WindowsProvider.cs — provider "windows" (prefijo "w "): fuzzy sobre título+app, snapshot de 1,5 s por timestamp, acciones Cambiar/Maximizar/Cerrar
src/ZeroStart.Core/Windows/WindowCommandsProvider.cs — comandos ">" que actúan sobre la ventana previa (PreviousWindowTracker); subtítulo "Ventana: {título}"
src/ZeroStart.Platform/Windows/WindowEnumerator.cs — EnumWindows filtrado como Alt+Tab (visible, sin owner/toolwindow/cloaked, con título, sin el propio proceso) + exe y FileDescription cacheado
src/ZeroStart.Platform/Windows/WindowArranger.cs — SetWindowPos con insets DWM, restaurar al rect previo, topmost, cerrar, activar, siguiente monitor (2 pasadas si cambia el DPI); ignora fallas UIPI
src/ZeroStart.Platform/Windows/WindowService.cs — IWindowService sobre WindowEnumerator + WindowArranger (namespace ZeroStart.Platform.WindowManagement)
src/ZeroStart.Platform/Windows/WindowHotkeys.cs — registra WindowsSettings.Hotkeys (ids ≥100) en GlobalHotkeyService; actúa sobre la ventana en primer plano fuera del hook
tests/ZeroStart.Core.Tests/Windows/ — tests de geometría de layouts y de los dos providers (fake de IWindowService)
tests/ZeroStart.Core.Tests/Input/HotkeyParseTests.cs — Hotkey.TryParse/ToString (ida y vuelta)
src/ZeroStart.Core/Snippets/SnippetTemplate.cs — Expand: {date} (fecha corta de la cultura), {time} (HH:mm), {clipboard} (getter lazy), {{ }} escapan, desconocidos literales
src/ZeroStart.Core/Snippets/SnippetMatcher.cs — buffer acotado (64) + TryMatch por sufijo ordinal, frontera de palabra y keyword más larga (puro)
src/ZeroStart.Core/Snippets/SnippetCrud.cs — validación (keyword 2–32, sin espacios, única) y Add/Update/Remove que devuelven AppSettings nuevo o error en español
src/ZeroStart.Core/Snippets/SnippetsProvider.cs — provider "snippets" (prefijo "!"): 30/3 resultados, fuzzy nombre+keyword, acciones Pegar (restoreOriginal)/Copiar
src/ZeroStart.Platform/Input/KeyEvent.cs — KeyEvent (struct crudo del hook) e IKeyEventSink (sink opcional del callback LL)
src/ZeroStart.Platform/Input/SnippetExpander.cs — autoexpansión: cola SPSC desde el hook → hilo propio (ToUnicodeEx, modificadores, apps excluidas, contraseñas) → backspaces marcados + pegado en primer plano
src/ZeroStart.Platform/Clipboard/ClipboardText.cs — lectura puntual del texto del portapapeles (placeholder {clipboard})
tests/ZeroStart.Core.Tests/Snippets/ — tests de plantilla, matcher, CRUD y provider
src/ZeroStart.Core/Settings/ISettingsLauncher.cs — SettingsPage + ISettingsLauncher.Open(page, appId): abre la configuración (lo implementa App)
src/ZeroStart.Core/Apps/CategoryOrdering.cs — orden efectivo de categorías, mover, ocultar y overrides de apps (puro; lo usan el launcher y la configuración)
src/ZeroStart.Core/Apps/PinPicker.cs — selector "Anclar apps": agrupado por categoría con filtro fuzzy (orden y ocultas de CategoryOrdering) y alternar anclado con tope de 12 (puro; tests en Apps/PinPickerTests)
src/ZeroStart.Core/Web/QuicklinkCrud.cs — validación (keyword única sin espacios, URL http/https con {query}) y Add/Update/Remove de quicklinks
src/ZeroStart.Core/Input/IHotkeySuspender.cs — Suspend/Resume de atajos globales (para el grabador de atajos)
tests/ZeroStart.Core.Tests/{Apps/CategoryOrderingTests,Web/QuicklinkCrudTests}.cs — tests de T12
src/ZeroStart.App/Settings/SettingsService.cs — ISettingsLauncher: ventana única creada a demanda; al cerrar suelta todo + GC compactante + trim
src/ZeroStart.App/Settings/SettingsWindow.xaml(.cs) — FluentWindow 960×680 con NavigationView (páginas creadas a demanda por PageProvider) y ContentDialogHost
src/ZeroStart.App/Settings/SettingsContext.cs — servicios que usan las páginas (store, catálogo, indexador, portapapeles, suspensor de atajos)
src/ZeroStart.App/Settings/SettingsStyles.xaml — estilos compartidos de las páginas (títulos, texto secundario, error, botón de ícono, lista virtualizada, tile seleccionable ChoiceTile)
src/ZeroStart.App/Settings/SettingCard.cs — CardControl con Title/Description (header 14/12 px), baldosa opcional (Glyph/Category) y aparición escalonada
src/ZeroStart.App/Settings/HotkeyBox.cs — grabador de atajos (chips, modo grabación, suspende atajos globales mientras graba)
src/ZeroStart.App/Settings/StringListEditor.xaml(.cs) — lista editable de textos (exclusiones, apps excluidas, carpetas con OpenFolderDialog)
src/ZeroStart.App/Settings/EntryDialogs.cs — ContentDialogs de alta/edición de snippets y quicklinks y de confirmación
src/ZeroStart.App/Settings/AppsViewModel.cs — VM de Apps y categorías (orden, ocultas, overrides, búsqueda)
src/ZeroStart.App/Settings/ThemeService.cs — tema Sistema/Claro/Oscuro con ApplicationThemeManager (Sistema lee AppsUseLightTheme una vez)
src/ZeroStart.App/Settings/Pages/*.xaml(.cs) — General, Apps, Archivos, Portapapeles, Snippets, Web, Ventanas, Atajos, Apariencia, Acerca de
src/ZeroStart.App/Settings/Pages/ShortcutsPage.xaml(.cs) — prefijos (TextBox) y atajos (HotkeyBox en ActionMode) configurables, restablecer por fila/todo, teclas fijas de solo lectura
src/ZeroStart.Core/Startup/StartupEntry.cs — lógica pura del valor Run "ZeroStart" (comando con --background; Decide → None/Write/Delete)
src/ZeroStart.Platform/Startup/RunKey.cs — aplica StartupEntry sobre HKCU\...\Run (Registry de la BCL)
src/ZeroStart.App/Assets/zerostart.ico — ícono de la app (16–256 px): ApplicationIcon, tray y ventanas (Resource embebido)
src/ZeroStart.App/AppIcon.cs — carga el frame del .ico más cercano a un tamaño (tray 32, onboarding 48)
src/ZeroStart.App/Onboarding/OnboardingWindow.xaml(.cs) — primer arranque (520×480): fondo como la configuración, tecla Win, iniciar con Windows, chips de prefijos y atajo alternativo; Empezar y X guardan OnboardingDone
src/ZeroStart.App/PerfLog.cs — mediciones opt-in con ZS_PERF=1 (apertura hasta primer render, búsqueda) en %LOCALAPPDATA%\ZeroStart\perf.log
tests/ZeroStart.Core.Tests/Startup/StartupEntryTests.cs — tests de la decisión add/update/remove de la clave Run
README.md — qué es, instalación, uso, datos, privacidad, desinstalar y métricas medidas
src/ZeroStart.Core/Search/GlyphText.cs — Resolve: "E70B" (4 dígitos hex) → carácter; lo usa IconView para tolerar glifos como hex
tests/ZeroStart.Core.Tests/Search/GlyphTextTests.cs — tests de GlyphText
src/ZeroStart.Core/Shortcuts/ShortcutCatalog.cs — ids estables, títulos en español y defaults de los prefijos (PrefixDef) y atajos de acción (ActionDef)
src/ZeroStart.Core/Shortcuts/ShortcutText.cs — texto canónico de atajos ("Ctrl+Shift+Enter", "Ctrl+OemComma"): TryParse/Format/DisplayKey
src/ZeroStart.Core/Shortcuts/ShortcutValidator.cs — validación pura de prefijos (sin ambigüedad con texto normal, sin choques) y atajos (modificador, duplicados, Ctrl+1…9 reservado)
src/ZeroStart.Core/Shortcuts/ShortcutMap.cs — valores efectivos (override o default), se reconstruye con SettingsStore.Changed y dispara Changed solo si algo cambió; ChipFor(texto)
tests/ZeroStart.Core.Tests/Shortcuts/ShortcutTests.cs — validador, mapa, settings viejo, motor con prefijo cambiado y provider con atajo cambiado
src/ZeroStart.Core/Appearance/BackdropKind.cs — BackdropKind (Transparent/Acrylic/Mica/Solid) + Backdrop (Parse, Effective, RestartRequired, TintAlpha con la opacidad de Transparente, transparencia de Windows)
src/ZeroStart.Core/Appearance/CategoryPalette.cs — paleta de categorías (color, tinte 16 %/12 %, texto) y superficies oscura/clara
src/ZeroStart.Core/Appearance/ColorMath.cs — Rgb, mezcla, aclarar/oscurecer y contraste WCAG (puro)
src/ZeroStart.Core/Home/Greeting.cs — saludo por hora, primer nombre y fecha es-AR del Inicio
src/ZeroStart.Core/Home/RecentFiles.cs — RecentFilesReader: .lnk de Recent de Windows con caché por LastWriteTime (siempre fuera del hilo UI)
src/ZeroStart.Core/Home/RecentsMixer.cs — mezcla apps (frecencia) y archivos recientes por fecha, sin repetidos
src/ZeroStart.Core/Home/Suggestions.cs — sugeridos para anclar (frecencia o apps comunes) y nombres del navegador predeterminado
src/ZeroStart.Platform/Shell/DefaultBrowser.cs — ProgId del navegador predeterminado (HKCU, se lee una vez)
src/ZeroStart.App/AppRestart.cs — reinicio de la app (--background --restarted); el proceso nuevo espera el mutex hasta 5 s
src/ZeroStart.App/Visuals/AppearanceService.cs — estado de fondo/tema/animaciones (Changed, RestartRequired)
src/ZeroStart.App/Visuals/CategoryBrushes.cs — pinceles congelados de la paleta por categoría y tema
src/ZeroStart.App/Visuals/Motion.cs — única puerta de animaciones (apertura, escalonado, hover, drill-in, panel); sin storyboards
src/ZeroStart.App/Visuals/SelectableSurface.cs — fondo/hover/selección/indicador de un item pintado en OnRender
tests/ZeroStart.Core.Tests/Appearance/ — tests de paleta, contraste, Backdrop y carga de settings viejos
tests/ZeroStart.Core.Tests/Home/ — tests de saludo, mezcla de recientes, sugeridos y lector de archivos recientes
src/ZeroStart.Core/Appearance/AppearancePreview.cs — lógica pura de F3b: opacidad de la vista previa por fondo, gradiente del escritorio, tinte de acento y categoría de color por página de configuración
tests/ZeroStart.Core.Tests/Appearance/AppearancePreviewTests.cs — tests de AppearancePreview
src/ZeroStart.App/Visuals/WindowAppearance.cs — fondo de SettingsWindow/OnboardingWindow (Sólido/Acrílico/Mica + capa de tinte), en caliente; se suelta al cerrar
src/ZeroStart.App/Settings/CategoryTile.cs — baldosa 36×36 con glifo y color de la paleta (o acento); se repinta al cambiar el tema
src/ZeroStart.App/Settings/PageHeader.xaml(.cs) — encabezado de página (baldosa + título 24 + subtítulo 12); reemplaza al PageTitle
src/ZeroStart.App/Settings/LivePreview.xaml(.cs) — vista previa en vivo de la página Apariencia (mini launcher sobre "escritorio", repite la aparición al cambiar algo)
src/ZeroStart.App/Settings/MiniWindow.xaml(.cs) — dibujo de ventana en miniatura (superficie con opacidad + barras) para los tiles de tema y fondo
src/ZeroStart.App/Settings/DesktopBrush.cs — gradiente del "escritorio" simulado (acento oscurecido → aclarado), pincel compartido congelado
src/ZeroStart.App/Settings/Pages/AppearancePage.xaml(.cs) — vista previa, tiles de Tema y Fondo (RadioButton con flechas propias), avisos de GPU/reinicio y Animaciones
src/ZeroStart.Core/Commands/WindowsSettingsCatalog.cs — catálogo de ~85 páginas de Configuración de Windows 11 (id estable, título, ruta "Configuración › …", URI ms-settings:, glifo, alias); lo consume SystemCommandsProvider
src/ZeroStart.Core/Commands/ISystemAnimations.cs — ISystemAnimations (Enabled, TryEnable): interruptor "Efectos de animación" de Windows
src/ZeroStart.Platform/Accessibility/SystemAnimations.cs — ISystemAnimations con SystemParametersInfo (SPI_GET/SETCLIENTAREAANIMATION)
src/ZeroStart.App/SystemAnimationState.cs — estado de animaciones de Windows para la UI (lo lee Motion; Changed); en Debug ZS_FAKE_NOANIM=1 simula apagadas sin tocar Windows
tests/ZeroStart.Core.Tests/Commands/WindowsSettingsCatalogTests.cs — catálogo (ids únicos, URIs, alias) y ranking global (accesibilidad, efectos visuales, vpn…; apps no tapadas)
src/ZeroStart.Core/Shell/IShellItemActions.cs — IShellItemActions: copiar/cortar (CF_HDROP), acceso directo en el Escritorio, papelera, Propiedades, Anclar a Acceso rápido, resolver .lnk, buscar el .lnk del Menú Inicio, wt.exe disponible
src/ZeroStart.Core/Files/FileActions.cs — única fuente de las acciones de un archivo o carpeta, en orden y grupos del menú contextual de Windows 11 (Abrir … Mostrar más opciones); también las de los archivos recientes
src/ZeroStart.Core/Files/FileRename.cs — Cambiar nombre: ValidateName (mensajes en español), NameSelection (nombre sin extensión) y Apply (mover con System.IO)
src/ZeroStart.Core/Files/FileIndexEdits.cs — actualiza files.db al cambiar nombre o eliminar (incluye hijos de una carpeta); best effort
src/ZeroStart.Platform/Shell/ShellItemActions.cs — IShellItemActions: portapapeles (+ Preferred DropEffect), IShellLink, IFileOperation a la papelera sin diálogos, SHObjectProperties (+ trae el diálogo al frente), verbo pintohome
src/ZeroStart.Platform/Shell/ShellContextMenu.cs — "Mostrar más opciones": IContextMenu real (GetUIObjectOf, QueryContextMenu, TrackPopupMenuEx RETURNCMD, owner-draw por IContextMenu2/3) en el hilo UI
tests/ZeroStart.Core.Tests/Files/FileActionsTests.cs — listas de acciones por tipo (orden, grupos, atajos, extensiones), validación y aplicación de Cambiar nombre, índice
tests/ZeroStart.Core.Tests/Files/FakeShell.cs — IShellItemActions falso para tests
src/ZeroStart.Core/Files/ExplorePath.cs — parseo puro del texto como ruta a explorar (C:…, ~…, %VAR%…; sin UNC), carpeta padre para Retroceso
src/ZeroStart.Core/Files/FolderListing.cs — enumeración de una carpeta (sin ocultos/sistema, tope 5.000), orden natural, filtro fuzzy, encabezado, subtítulo y mensajes de error
tests/ZeroStart.Core.Tests/Files/ExploreTests.cs — tests de ExplorePath y FolderListing
tests/ZeroStart.Core.Tests/Apps/AppActionsTests.cs — acciones de apps (Win32 vs Store): Copiar ruta, Crear acceso directo, Propiedades, Mostrar más opciones
src/ZeroStart.Core/Input/ElevatedHookProtocol.cs — F7: protocolo del ayudante elevado de la tecla Win (pipe por sesión, hello/go/tap), rutas de instalación en Archivos de programa, IsInstalledExe y XML de la tarea programada (bajo demanda, HighestAvailable)
tests/ZeroStart.Core.Tests/Input/ElevatedHookProtocolTests.cs — tests del protocolo (líneas inválidas, versión, rutas) y del XML de la tarea
src/ZeroStart.App/Program.cs — punto de entrada (StartupObject): modos --elevated-hook / --install-elevated-hook / --uninstall-elevated-hook sin cargar WPF; el camino normal está en RunWpf (NoInlining)
src/ZeroStart.Platform/Input/ElevationInfo.cs — IsElevated y IsLimitedAdministrator (token de UAC, CsWin32)
src/ZeroStart.Platform/Input/ElevatedHookInstaller.cs — instalar/desinstalar el ayudante: Request*Async (runas, desde Medium), IsInstalled/StartHelper (schtasks) y InstallFromElevated/UninstallFromElevated (copia en %ProgramFiles%\ZeroStart\ElevatedHook + tarea \ZeroStart\ElevatedHook)
src/ZeroStart.Platform/Input/ElevatedHookHost.cs — el ayudante (proceso elevado): conecta al pipe, hello/go, instala solo el hook de Win y manda "tap" (con AllowSetForegroundWindow); sale cuando ZeroStart cierra el pipe
src/ZeroStart.Platform/Input/ElevatedHookConnection.cs — servidor del pipe del lado de ZeroStart (async, una instancia): valida hello, responde go, entrega los taps y avisa conectado/desconectado
src/ZeroStart.App/ElevatedHookService.cs — política: conecta si ElevatedHook && WinKeyEnabled && CanUse, arranca el ayudante (schtasks /Run), apaga el hook propio de Win mientras está conectado y reintenta una vez por sesión
src/ZeroStart.Platform/Input/PipeInfo.cs — PID del servidor de un pipe (GetNamedPipeServerProcessId), lo usa "--quit" para esperar a que la app termine
installer/ZeroStart.iss — instalador Inno Setup por usuario (%LOCALAPPDATA%\Programs\ZeroStart): cierra la app (--quit + taskkill de copias sueltas), apunta el valor Run al exe instalado, actualiza el ayudante (--update-elevated-hook) y al desinstalar lo quita (--remove-elevated-hook), borra el valor Run y ofrece borrar los datos
installer/build.ps1 — publica y arma dist\ZeroStart-Setup-<versión>.exe, el zip portable y los .sha256 (versión de Directory.Build.props)
src/ZeroStart.Core/Windowing/AnchoredPlacement.cs — AnchorEdge, StartAnchor, PipeCommand.TryParseToggleAt ("toggle-at bottom|top x y", lo manda ZeroBar) y TryParseAnchorReply (respuesta "anchor bottom|top x y" / "none" a get-start-anchor) y AnchoredPlacement.Compute (posición anclada + clamp)
src/ZeroStart.Core/Windowing/DefaultEdge.cs — DefaultEdge.Choose: borde (Top/Bottom) de la launcher sin ancla según la reserva del work area; fallback al último toggle-at
tests/ZeroStart.Core.Tests/Windowing/DefaultEdgeTests.cs — los 4 casos de reserva y el fallback
tests/ZeroStart.Core.Tests/Windowing/AnchoredPlacementTests.cs — parseo de toggle-at, de la respuesta de anclaje y cuenta de la posición anclada
src/ZeroStart.Core/IO/AtomicFile.cs — escritura atómica (temp + File.Move) y lectura sin BOM; copiado de ZeroBar, lo usa ZeroTheme
src/ZeroStart.Core/Appearance/ZeroTheme.cs — tema compartido con ZeroBar (`%LOCALAPPDATA%\Zero\theme.json`, AppPaths.ThemeFile): TryRead (Missing/Invalid/Ok), Load/Save atómico que conserva propiedades ajenas, TryNormalizeHexColor
src/ZeroStart.Core/Appearance/ThemeSync.cs — decisiones puras de la sincronización con theme.json (AtStartup, OnSettingsChanged, OnFileChanged → ThemeSyncPlan); solo escribe donde hay diferencia (anti-bucle)
src/ZeroStart.App/Settings/ThemeSyncService.cs — I/O de la sincronización: SyncAtStartup (antes del modo de render), Changed → archivo, FileSystemWatcher + debounce 200 ms (timer de un disparo) → settings y acento; IDisposable
tests/ZeroStart.Core.Tests/Appearance/ZeroThemeTests.cs — tests de lectura/escritura de theme.json (ausente, corrupto, BOM, campos desconocidos, hex)
tests/ZeroStart.Core.Tests/Appearance/ThemeSyncTests.cs — tests de las decisiones (arranque con/sin archivo, corrupto, cambio desde ZeroStart/archivo, acento conservado, ecos sin bucle)
