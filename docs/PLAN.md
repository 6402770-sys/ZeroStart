# ZeroStart: plan

Estado: `[ ]` pendiente · `[~]` en curso · `[x]` aceptada. Tiers: savvy-light / medium / careful / heavy.
Cada tarea referencia [SPEC.md](SPEC.md); los workers actualizan `filemap.md` cuando agregan o mueven archivos.

## Orden
T1 → (T2 ∥ T4) → T3 → (T5, T6, T7) → (T8, T9, T10) → T11 → T12 → T13

---

### [x] T1 · Scaffold · medium
Solución `ZeroStart.sln` con `src/ZeroStart.App` (WPF, WinExe), `src/ZeroStart.Core` (classlib),
`src/ZeroStart.Platform` (classlib, CsWin32) y `tests/ZeroStart.Core.Tests` (xUnit), con los paquetes de SPEC §Stack.
Incluye `Directory.Build.props` (nullable, warnings como errores en Release, LangVersion latest) y el contrato de
búsqueda de SPEC §Modelo de búsqueda en `Core/Search/` (solo interfaces y records, sin lógica). Ajustes de GC y
ReadyToRun de SPEC §Presupuesto. App: DI con `ServiceCollection` (sin Generic Host), instancia única (mutex + named pipe para "mostrar"), ventana `LauncherWindow` vacía con Mica creada oculta,
ícono en el tray (mostrar, settings, salir) y `AppPaths` (`%LOCALAPPDATA%\ZeroStart`).
**Verifica:** `dotnet build` y `dotnet test` en verde; la app arranca, aparece el tray y una segunda instancia sale sola.

### [x] T2 · Hook de teclado y tecla Win · careful
`Platform/Input/KeyboardHook` (WH_KEYBOARD_LL en un hilo dedicado con message loop, callback < 1 ms, eventos
despachados fuera del hook). `WinKeyInterceptor`: Win sola (down→up sin otra tecla) → se inyecta la máscara VK 0xE8
y se dispara `Activated`. Win+cualquier tecla pasa intacta. Ignora input inyectado propio (LLKHF_INJECTED + extra
info marcador). `GlobalHotkeyService` para el atajo alternativo (RegisterHotKey) con hotkeys de ventanas a futuro.
Se apaga con setting. Unhook garantizado al salir. Ver RESEARCH §Hotkeys.
**Verifica:** manual: Win abre/cierra, Win+E, Win+D, Win+Shift+S siguen andando y el Inicio de Windows no aparece. Tests unitarios de la máquina de estados del interceptor (pura, sin hook).

### [x] T3 · Ventana launcher y vistas · medium
UI según SPEC §Diseño y los mockups aprobados: posicionamiento sobre la barra de tareas del monitor del cursor,
animación, SearchBox, vista Inicio (anclados, recientes, categorías), vista Resultados (lista virtualizada con
secciones y tarjeta de calculadora), panel de acciones Ctrl+K, footer con usuario y menú de energía, y navegación
completa por teclado. MVVM (`LauncherViewModel`) contra `ISearchEngine`, con un provider fake para probar.
**Verifica:** build; captura de la vista Inicio y de Resultados; la navegación por teclado funciona.

### [x] T4 · Motor de búsqueda, ranking y storage · careful
`Core/Search/SearchEngine` (paralelo, debounce, cancelación, merge por sección, fallback), `FuzzyMatcher` (score
de SPEC §Ranking), `FrecencyStore`, `Core/Storage/Database` (SQLite WAL, migraciones versionadas) y
`SettingsStore` (JSON atómico, defaults, evento Changed).
**Verifica:** tests del fuzzy (casos: "vsc", "code", acentos, mayúsculas), de frecencia, de cancelación y de
migraciones.

### [x] T5 · Provider de apps y categorías · medium
`Platform/Shell/AppsFolderEnumerator` (IShellItem + PKEY_AppUserModel_ID, destino y ruta del exe),
`IconService` (IShellItemImageFactory, caché PNG), `AppLauncher` (abrir, admin, ubicación, desinstalar vía
ms-settings:appsfeatures), `AppsProvider`, `CategoryResolver` (SPEC §Categorías + `categories.json`
embebido), anclados en settings. Refresco ante cambios (watch de las carpetas del Start Menu y evento de
paquetes MSIX). Ver RESEARCH §Apps.
**Verifica:** lista ≥ las apps del Inicio de Windows; tests de `CategoryResolver`.

### [x] T6 · Calculadora · careful
`Core/Calc/`: tokenizer y parser de descenso recursivo, precedencia y asociatividad, `^`, `%`, funciones,
constantes, unidades (longitud, masa, temperatura, volumen, datos, tiempo, velocidad) con `to`/`in`, bases
(`0x`, `0b`, `to hex`), y separador decimal por cultura (`,` en es-AR). `CalculatorProvider`.
**Verifica:** ≥ 60 casos de test que incluyen errores y entradas que no son matemáticas (no deben mostrar resultado).

### [x] T7 · Comandos de sistema, web y quicklinks · medium
`Platform/Power` (lock, sleep, hibernate, restart, shutdown, sign out, vaciar papelera), comandos `ms-settings:`
más comunes, `SystemCommandsProvider` con confirmación en las destructivas, `WebSearchProvider` (fallback,
motores configurables) y `QuicklinksProvider` (keyword + `{query}` url-encoded).
**Verifica:** tests de expansión de quicklinks; manual: lock y vaciar papelera.

### [x] T8 · Indexador de archivos · careful
`Core/Files/FileIndexer`: escaneo inicial en background con baja prioridad, exclusiones (AppData, node_modules,
.git, bin/obj, ocultos/sistema), tabla `files` + `files_fts` (trigram), `FileSystemWatcher` con coalescing y
re-escaneo diario. `FilesProvider` (prefijo `/`, y sin prefijo solo si la query tiene ≥ 3 caracteres) y
acciones. Ver RESEARCH §Archivos.
**Verifica:** tests con un árbol temporal (alta, baja, rename) y búsqueda < 50 ms sobre 200k filas.

### [x] T9 · Historial del portapapeles · medium
`Platform/Clipboard/ClipboardListener` (AddClipboardFormatListener), captura de texto, imagen (PNG en disco) y
lista de archivos, dedupe por hash, apps excluidas (por proceso dueño), retención. `PasteService` (restaurar foco a
la ventana previa y SendInput Ctrl+V, restaurando el portapapeles original opcionalmente). `ClipboardProvider` con
vista previa y fijado de entradas.
**Verifica:** tests de retención y dedupe; manual: copiar texto o imagen y pegarlo desde el historial en el Bloc de notas.

### [x] T10 · Ventanas · medium
`Platform/Windows/WindowEnumerator` (EnumWindows, filtra cloaked, tool y owner), `WindowArranger` (layouts sobre el
work area con compensación de DWM frame bounds, siguiente monitor, topmost), `WindowsProvider` (cambiar a ventana)
y `WindowCommandsProvider`. La ventana objetivo es la que estaba en primer plano antes de abrir ZeroStart. Ver
RESEARCH §Ventanas.
**Verifica:** tests de la geometría de layouts (pura); manual con 2 monitores si hay.

### [x] T11 · Snippets · careful
Modelo y CRUD en settings, `SnippetsProvider` (pegar vía `PasteService`), `SnippetExpander` sobre el
`KeyboardHook` de T2 (buffer, match de keyword, backspaces + pegado, placeholders, apps excluidas, no expandir
en campos de contraseña si es detectable).
**Verifica:** tests del matcher y los placeholders; manual: `;mail` en el Bloc de notas.

### [x] T12 · Ventana de configuración · medium
Wpf.Ui `FluentWindow` + `NavigationView` con las páginas de SPEC F11, enlazadas a `SettingsStore`, con grabador de
atajos y editores de categorías (drag de apps), snippets, quicklinks y carpetas indexadas.
**Verifica:** cada setting persiste y se aplica en caliente.

### [x] T13 · Arranque, pulido y rendimiento · medium
Iniciar con Windows (HKCU Run), primer arranque (onboarding de una pantalla con la opción "Usar tecla Win"),
medición de tiempo de apertura y memoria, publicar `dotnet publish` self-contained single-file, README.
**Verifica:** métricas de SPEC §Definición de hecho medidas y anotadas.

---

## Decisiones (tomadas sin el usuario; revisar)
- T1: tray con `WPF-UI.Tray` (ícono "Z" dibujado en código, hay que reemplazarlo por un .ico en T13). Mica con `Window` + `WindowChrome` + DWM, sin `FluentWindow`. Ventana ubicada en píxeles físicos según el DPI del monitor destino. `Microsoft.Extensions.DependencyInjection` fijado en 10.*.
- T1: medición en reposo de 7,6 MB de working set y 67 MB de private bytes. Cumple, pero con poco margen en private bytes: lo vigilo en cada tarea.
- T1: se agregó una guarda de 300 ms en `Toggle()` para que el clic en el tray no cierre y reabra la ventana.
- T2: el callback del hook es `[UnmanagedCallersOnly]` estático (CsWin32 genera HOOKPROC como puntero), con una única instancia activa. `Foreground` se renombró a `ForegroundWindow` porque chocaba con `Window.Foreground`. Agregué detección de Win-up perdido (Win+L): si pasan más de 1,5 s sin eventos de Win, el siguiente Win-down arranca un gesto limpio.
- T2, pendiente de verificar en vivo: Win+E, Win+D, Win+Shift+S, Win+Tab y RWin (cubiertos por tests unitarios, no probados en vivo).
- T4: `SearchEngine` espera a todos los providers antes de devolver (no hay resultados progresivos). Alcanza porque los providers lentos solo hacen consultas con LIMIT. Si archivos o portapapeles superan 16 ms, se pasa a resultados por provider (T8/T9). El debounce de 30 ms y la cancelación los hace el ViewModel (T3).
- T4: Frecencia guardada como suma acumulada con el último timestamp (O(1)). Settings con `{get;set;}` por la source-gen. El `FrecencyStore` carga en el constructor, así que se crea fuera del hilo UI.
- T6: sin prefijo, `12/03` y `1/2` se toman como fechas y `2024-12-03` o `555-1234` como no-matemática, así que no dan resultado; con `=` se calcula todo. La coma siempre es separador decimal, salvo dentro de `min(`/`max(`. Atajos: Enter copia el resultado y Ctrl+Shift+C copia la expresión. Unidades de datos en base 1000 (kb, mb) y 1024 (kib, mib).
- T3: `RenderMode.SoftwareOnly` reduce unos 30 MB de RAM (oculto: 54,5 MB de private bytes; abierto: 101 MB). La contra es que Mica no se ve: el fondo queda gris oscuro plano. Lo acepto por la prioridad de RAM; si el usuario quiere Mica, se saca esa línea en `App.OnStartup`. El foco real queda siempre en el SearchBox y las zonas se manejan desde el ViewModel. El panel de acciones y el menú de energía son overlays dentro de la ventana, no Popups. Se agregó la interfaz `IAppLauncher`.
- T3: queda pendiente un umbral mínimo de score por provider ("vs" matchea "Explorador de archivos"). Se aplica en T5.
- T8: se indexan las reparse points de OneDrive; solo se saltean symlinks y junctions reales (si no, se perdía todo OneDrive). FTS5 usa `trigram remove_diacritics 1` ("camion" encuentra "Camión"). La prioridad de I/O no se baja (no hay API en .NET puro), solo la de CPU. Agregué `ISearchProvider.MaxResultsFor(Query)` (método default) para que `/` devuelva 30 resultados.
- T8, medido: el perfil real (48k entradas) se indexa en 2,7 s y ocupa 22 MB de DB; cada consulta tarda 1-3 ms.
- T5: COM sin marshaling (structs de CsWin32). Sin PackageCatalog (pesa): el catálogo se refresca al mostrar si pasaron más de 10 min, más un watcher de los .lnk del Start Menu. PNG con un writer propio. Se borraron los fakes de Dev/; `ZS_NOPOWER=1` en Debug evita ejecutar comandos de energía reales. Acciones destructivas: confirmación con segundo Enter o clic (3 s). Medido: 79 apps, enumeración en 97 ms, 60 MB de private bytes oculto.
- T7: comandos (con alias es/en), web como fallback y quicklinks por keyword; solo se aceptan URLs http(s).
- Fuzzy (post T8): DP con dos estados (inicial suelta vs. chunk contiguo o caracter sin bonus). Saltar a un chunk nuevo desde un chunk contiguo o un caracter sin bonus resta 2,0; desde una inicial no resta nada. La query contigua desde un inicio de palabra puntúa 0,885 + 0,01·ratio (debajo de los prefijos). AppsProvider descarta lo que quede a más de 0,2 del mejor si el mejor es ≥ 0,85. "code": VS Code ≥ 0,88, "Copias de seguridad…" y "Configuración del sistema" < 0,7.
- T9: la vista previa (280 px) reemplaza al panel de detalle cuando el resultado trae `Preview`. Retención: MaxEntries cuenta solo las no fijadas y MaxDays se mide desde el último uso. Al capturar, se prioriza archivos, después texto (hasta 2M caracteres) y después imagen (hasta 40 MP). Las escrituras propias llevan el formato "ZeroStart.Internal" y el listener las ignora. `PreviousWindowTracker` captura la ventana con foco antes de `Show()` (T10 la reutiliza). No se verificó en vivo: el Ctrl+V en una ventana real, restoreOriginal, las apps excluidas ni el panel visual.
- T10: el namespace de Platform es `ZeroStart.Platform.WindowManagement`, para no chocar con `Windows.Win32`. `Hotkey.TryParse` exige al menos un modificador. "Restaurar" vuelve al rect anterior al primer layout. Los hotkeys de ventanas actúan sobre la ventana en primer plano y se re-registran en cada `Settings.Changed`. Medido en vivo con 1 monitor (2560×1392): los bordes visibles quedan exactos. No se probaron en vivo "siguiente monitor" ni los hotkeys.
- T11: el callback del hook solo copia un struct a un ring SPSC de 1024 y llama a `AutoResetEvent.Set` (sin locks de .NET). El expander corre en un hilo propio que espera bloqueado: traduce con ToUnicodeEx (flag 0x4), lleva sus propios modificadores e ignora ZeroStart, las apps excluidas y los campos ES_PASSWORD. Resetea el buffer tras 5 s sin teclas (por timestamp, sin timer), con teclas muertas o al cambiar de ventana. Borra con backspaces marcados y pega en la ventana en primer plano, restaurando el portapapeles. Probado en vivo con un host de prueba, no con la app completa. Sin probar: AltGr, layouts con teclas muertas, CapsLock y apps excluidas.
- T12: la ventana de configuración (FluentWindow + NavigationView, 9 páginas y "Acerca de") se crea al abrirla y se libera al cerrarla. Medido: 75,6 MB de private bytes abierta y 57 MB después de cerrarla. Todo se guarda al instante. Ahora `StartInput` lee `General` de los settings (antes usaba los defaults). El HotkeyBox suspende los atajos globales mientras graba. En el diálogo, Wpf.Ui oculta "Guardar" (no lo deshabilita) cuando el formulario es inválido. "Mover a categoría…" (Ctrl+M) abre la página de Apps con la app seleccionada. Sin probar en vivo: grabar teclas en el HotkeyBox, el arrastre con mouse, Reindexar y el aviso cuando un atajo ya está ocupado (hoy falla en silencio).
- T13: "Iniciar con Windows" escribe `HKCU\...\Run\ZeroStart` = `"exe" --background` (Core decide add/update/remove; en Debug nunca toca el registro). Un arranque normal (sin `--background`) muestra el launcher; con `--background` queda oculto, salvo en el primer arranque, que muestra el onboarding y al cerrarlo abre el launcher. `General.OnboardingDone` (default false); un settings.json existente sin la propiedad cuenta como hecho. Ícono `Assets/zerostart.ico` (Z #111 sobre #4CC2FF) para exe, tray y ventanas. Medición con `ZS_PERF=1` (perf.log). Hallazgo: cada tecla tenía ~150 ms de latencia en el motor porque dos providers abrían una conexión SQLite a la vez (recovery/checkpoint de WAL con una sola conexión activa); ahora `Database.HoldOpen()` mantiene una conexión ociosa y el motor baja a 1,5–3 ms. El artefacto visual "E recortada / muesca" no se reprodujo (launcher en 9 estados, PrintWindow y captura de pantalla). El exe publicado pesa ~230 MB (autocontenido + ReadyToRun, sin compresión). Corrección del orquestador: con `IncludeNativeLibrariesForSelfExtract` las DLL nativas van dentro del exe, que queda como un archivo único. `SettingsStore` aceptaba mal un settings.json con BOM UTF-8 (lo tomaba como corrupto y lo renombraba): ahora se saltea el BOM.

- 2026-12-08, fondo Transparente: cuarto fondo (`BackdropKind.Transparent`, `DWMSBT_NONE` con hardware + marco extendido: se ve lo de atrás sin desenfoque) con tinte de opacidad propia (`General.TransparentOpacity`, 0 a 80 %, default 60; subido de 45 tras la prueba en vivo: sobre ventanas con texto, al 45 % lo de atrás competía con la launcher). Usa render por hardware, así que cuesta ~30 MB más, igual que Acrílico. **Pasa a ser el default de fábrica por decisión del usuario** (antes Sólido, que cumplía el presupuesto de RAM): solo afecta a quien no tiene el valor guardado; un valor desconocido sigue cayendo a Sólido. `theme.json` default y lectura de campo ausente = Transparent. Con la transparencia de Windows apagada el tinte es opaco. En Transparente el panel de acciones no lleva sombra y el contenido lleva una única sombra de legibilidad (`Root.Effect`, congelada, negra/blanca según el tema). Las ventanas de Configuración y bienvenida se ven como con Acrílico.
- 2026-12-08, apps nuevas sin reiniciar (reporte: "instalo una app y ZeroStart no la encuentra hasta reiniciar"). Causas confirmadas con una sonda fuera del repo (`AppCatalog` real, un .lnk de prueba en `%APPDATA%\...\Start Menu\Programs\ZsProbe-*`, medido sin reiniciar): (1) **shell atrasado**: shell:AppsFolder lista el .lnk nuevo ~2,6 s después de crearlo y el refresco corría a los 2 s; sin reintento, la app NO aparecía nunca (60 s de espera), igual que una ráfaga de 6 accesos (0/6 en 40 s); (2) **carpetas movidas o renombradas**: una carpeta con .lnk movida de golpe al menú Inicio no emite eventos de .lnk y el filtro `*.lnk` no ve el renombre de la carpeta (nunca aparecía en 40 s); (3) **refresco perdido** (`Interlocked` que descartaba el pedido si había otro en curso): confirmado por lectura del código, no se reprodujo en vivo (ventana angosta); (4) **MSIX/Store** no crean .lnk: solo se veían con el refresco por antigüedad (10 min), no probado con un MSIX real. Solución: `Core/Apps/RefreshScheduler` (puro, reloj y temporizador inyectables, 11 tests): un refresco pedido durante otro se marca pendiente y corre uno más al terminar (nunca dos en paralelo, nunca se pierde); cada evento reinicia una secuencia de refrescos a los 2, 5 y 15 s del ÚLTIMO evento, sin cortarla si un refresco vio cambios (no se sabe cuántas apps esperaba el instalador); sin eventos no hay temporizador (en reposo no corre nada). `AppCatalog` agrega un segundo watcher `*` solo de carpetas (`DirectoryName`: creadas, movidas, renombradas), `Error` de los watchers (desborde del buffer) como evento, y se suscribe a `PackageCatalog.OpenForCurrentUser()` (instalación, desinstalación y actualización completas, y cambio de estado; en segundo plano, sin romper si falla; se desuscribe en `Dispose`). Esto **revierte** la decisión de T5 de no usar PackageCatalog: medido en una sonda, abrir y suscribir cuesta ~40 ms en un hilo del pool, ~0,8 MB privados y ~7 MB de working set (la proyección WinRT ya viaja en el exe por el TFM), a cambio de ver MSIX en segundos. `RefreshIfStale` baja de 10 min a 1 min: `LastLoadTime` medido 50 a 125 ms (enumeración en hilo STA aparte al mostrar el launcher; no bloquea). Resultado de la sonda tras el arreglo: la app aparece a los ~5 s de crearse (la etapa de 5 s; el shell la lista a los ~2,6 s) y desaparece a los ~5 s de borrarse; carpeta movida/renombrada y ráfaga de 6 apps también (antes: nunca). Archivos: `FileIndexer` ya estaba bien (Channel sin pérdida, rescan de la raíz ante `Error`, renombres con ruta vieja y nueva); sonda con período de silencio de 2 s: archivo nuevo ~2,0 s, en subcarpeta nueva ~2,0 s, dentro de carpeta renombrada ~2,0 s, ráfaga de 40 archivos 1,9 s tras el último, baja ~2,0 s. Con el launcher visible el indexador está pausado por diseño (`Gate`): un archivo que llega con el launcher abierto se indexa recién al ocultarlo (27 ms después de reanudar). No se tocó.

## Post-MVP (feedback de la prueba manual del 2026-12-03)
### [x] F1 · Arreglos de la prueba manual · medium
Íconos en cuadraditos (glifos hex como texto; ContextMenu hereda la fuente de íconos), chips negros en Atajos, scroll en todas las páginas de configuración, NumberBox recortado, Ctrl+M que no trae la configuración al frente, clic derecho = panel de acciones, foto de la cuenta de Windows en el footer (con fallback a iniciales).
### [x] F2 · Atajos y prefijos configurables · medium
Todos los prefijos y los atajos de acción (Ctrl+K, Ctrl+Enter, Ctrl+M, Ctrl+P…) se editan en la página Atajos. Flechas, Enter, Esc y Tab quedan fijas.
### [x] F3 · Rediseño · careful
Aprobado por el usuario (mockup del Inicio). Inicio: saludo con fecha y hora, chips de prefijos, sugeridos para anclar cuando no hay anclados, recientes mezclando apps y archivos, categorías como tarjetas de color. Animaciones (apertura, aparición escalonada, selección deslizante, drill-in, hover) con un toggle. Fondo Acrílico/Mica/Sólido en Apariencia: Sólido = render por software (bajo consumo); Acrílico/Mica = render por hardware. Configuración con el mismo lenguaje visual.
### [x] F4 · Feedback de la prueba del rediseño (2026-12-03)
F4c (careful): la zerostart.db del usuario apareció corrupta en files_fts. El índice de archivos pasa a `files.db` (descartable: si se corrompe, se borra y se reindexa; un cambio de modo también la recrea), con migración, y `zerostart.db` se rescata sola (copia lo legible y renombra la corrupta).
F4a (careful): el usuario elige el tipo de indexación (`Files.IndexMode`). Liviano (default): sus carpetas completas más un índice de solo carpetas, hasta 4 niveles, de Archivos de programa y otras unidades fijas, para encontrar "steamapps" (antes solo se indexaba %USERPROFILE%). Completo: todas las unidades fijas; en vivo solo se vigilan las carpetas del usuario y el resto se refresca con el rescan diario. En Completo, `Files.IncludeSystemFolders` (default false) suma Windows, ProgramData y otras carpetas internas; $Recycle.Bin y System Volume Information quedan siempre fuera. F4b (medium): catálogo completo de páginas de Configuración de Windows en la búsqueda ("accesibilidad" no aparecía) y aviso grande con "Activar animaciones" cuando Windows las tiene apagadas.
- F1: los ScrollViewer internos de las páginas se tragaban la rueda del mouse y se quitaron; ahora scrollea el de Wpf.Ui. La foto de perfil sale de `HKLM\...\AccountPicture\Users\{SID}` y, si no hay, quedan las iniciales. Ctrl+M no se reprodujo desde código (la configuración quedaba al frente); igual se agregó `ForegroundWindow.BringToFront` como refuerzo. Los atajos muestran ⌫ y Supr en vez de BACKSPACE y DELETE.
- F3a (launcher): `General.Backdrop` ("Solid" por defecto, "Acrylic", "Mica") y `General.Animations`. El modo de render se fija al arrancar y no aplica en caliente: Sólido = SoftwareOnly; Acrílico/Mica = hardware. Pasar entre Sólido y los otros pide reiniciar (`AppearanceService.RestartRequired` + `AppRestart.RestartNow()`: lanza `--background --restarted` y el proceso nuevo espera el mutex hasta 5 s). Acrílico ↔ Mica se cambia en caliente (no se probó en vivo). Todas las animaciones pasan por `Motion` y se apagan con el toggle o con `ClientAreaAnimation`. El reloj del saludo es un DispatcherTimer de un solo disparo que se detiene al ocultar. Los recientes mezclan frecencia y `%APPDATA%\Microsoft\Windows\Recent` (caché por LastWriteTime y lectura en el pool); un .lnk con el destino borrado no se detecta. En Debug, la apertura en frío subió de ~92 a ~135 ms y la apertura en caliente quedó igual (11-18 ms). Medido en el publicado (mediana de 3, README § Rendimiento): apertura en frío ~17-21 ms (sin regresión frente a ~92 ms), en caliente 13-16 ms, tras trim ~15 ms. Sólido: 66,6 MB privados ocultos y 79 MB abierto (cumple el presupuesto). Acrílico/Mica: 95/101 MB ocultos (NO cumple el objetivo de 70 MB, por el render por hardware), 105/108 MB abiertos tras trim (cumple 120; sin trim llegan a 114-141 MB). CPU en reposo ≈ 0 en los 3 modos. Por eso el orquestador cambió el default a Sólido (cumple el presupuesto); Acrílico y Mica quedan como opción en Apariencia (F3b), con el aviso de RAM.
- F3b (configuración y onboarding): `PageHeader` con baldosa tintada de la paleta en las 10 páginas (Apariencia usa el acento), transición entre páginas y aparición escalonada de las cards vía `Motion`. La configuración y el onboarding siguen el fondo efectivo (`WindowAppearance`, se desuscribe en Closed), con cambio en caliente Acrílico ↔ Mica. Apariencia rehecha: vista previa en vivo (`LivePreview`, XAML liviano sin imágenes), tiles de tema y de fondo (RadioButton con plantilla `ChoiceTile`; las flechas se manejan a mano porque el ScrollViewer de la página se las traga), aviso de GPU y "Reiniciar ahora" superpuesto a la derecha de la InfoBar (`ui:InfoBar` no muestra Content). El onboarding pasó a 480 de alto. Medido en Debug con Sólido: 107 MB privados con Apariencia abierta, igual que antes. Sin verificar: el error de "No se pudo reiniciar", el aviso con las animaciones de Windows apagadas y el hover de los tiles.
- F2: los atajos se guardan como texto con nombres de tecla de WPF ("Ctrl+OemComma"). Se rechaza cualquier duplicado, también contra Ctrl+Enter de la acción secundaria; Ctrl+1..9 y Win quedan reservados. Si alguien edita el JSON a mano con un valor inválido o en conflicto, se ignora y queda el default. Los resultados que ya están en pantalla conservan el atajo viejo hasta la próxima búsqueda. Para intercambiar dos atajos hay que pasar por un valor intermedio. Sin probar en vivo: grabar teclas reales en ActionMode, restablecer, y Ctrl+, desde el launcher.
- F4b: `WindowsSettingsCatalog` con 84 páginas de Windows 11 (título es-AR, `ms-settings:`, glifo, alias es/en, subtítulo "Configuración › …"), con los ids viejos conservados. "Sistema" y "Escala y diseño" apuntan a `ms-settings:display`, porque Windows no tiene una URI propia para Sistema. `ISystemAnimations` (SPI_GET/SETCLIENTAREAANIMATION vía CsWin32) y `SystemAnimationState`: Motion vuelve a animar apenas se activan. El aviso de Apariencia es un Border con los pinceles Caution, porque `ui:InfoBar` no muestra contenido. `ZS_FAKE_NOANIM=1` (solo Debug) simula las animaciones apagadas. No se probaron el SET real ni el refresco por WM_SETTINGCHANGE (no se tocó la configuración real de Windows), ni se abrieron las URIs.

### [x] F5 · Segunda prueba del usuario (2026-12-03)
Arreglos chicos (orquestador): texto negro en "Navegación (fija)" de Atajos e ícono en la barra de título de la configuración. F5b (medium): el tile "Anclar" abre el modo "Anclar apps" dentro de la launcher (lista por categoría, filtro, alterna anclar/desanclar, tope de 12). F5c (careful): acciones como el menú contextual de Windows 11 (Copiar/Cortar CF_HDROP, Cambiar nombre en el panel, Crear acceso directo, Eliminar a la Papelera, Propiedades, Anclar a Acceso rápido, Abrir en Terminal, Editar en el Bloc de notas) y "Mostrar más opciones" con el IContextMenu real; el panel mantiene su tamaño y scrollea. F5d (careful): explorar carpetas escribiendo la ruta en la búsqueda (Tab o → entran, Retroceso sube, enumeración en el pool, tope de 5.000). Briefs `f5b`–`f5d` en el scratchpad de la sesión 683259690636.

### [x] F6 · Idiomas español e inglés (2026-12-04)
Cada texto visible lleva las dos versiones juntas: `L.T("es", "en")` (`Core/Localization/L.cs`) y `{l:T 'es', 'en'}` en XAML (`App/Loc.cs`); sin .resx ni ensamblados satélite (cero RAM extra). Configuración → General → Idioma: "Igual que Windows" (default; español si la UI de Windows es español, si no inglés), Español o English; cambiar pide reiniciar ("Reiniciar ahora"). `L.Set` corre tras `SettingsStore.Load()` y antes de `BackendLoader`. Los catálogos usan `LangCache`. Comandos y páginas de Configuración de Windows se encuentran en los dos idiomas siempre. Las categorías por defecto se guardan en español y se muestran con `Categories.DisplayName`. Prueba en vivo en inglés (oscuro y claro, todas las páginas al tamaño mínimo, onboarding) y regresión en español: sin recortes.

### [x] F7 · Tecla Windows sobre apps de administrador (2026-12-04, v1.0.1)
Bug del usuario: con una app elevada en primer plano (AmericasLauncher, integridad High) Win abría el Inicio de Windows porque UIPI no le pasa las teclas al hook WH_KEYBOARD_LL de ZeroStart (Medium). Solución elegida por el usuario: ayudante elevado opcional (Configuración → General → "También sobre apps de administrador"). Es el mismo exe en modo `--elevated-hook` (`App/Program.cs`, sin WPF), copiado a `%ProgramFiles%\ZeroStart\ElevatedHook` y lanzado con la tarea `\ZeroStart\ElevatedHook` (bajo demanda, HighestAvailable; `schtasks /Run` desde Medium no pide UAC). Se comunica por el pipe `ZeroStart.ElevatedHook.<sesión>` con hello/go/tap. Mientras está conectado, el hook propio de Win se apaga para que no se dispare dos veces. El ayudante sale cuando ZeroStart cierra el pipe.
Seguridad:
- Publish con `IncludeNativeLibrariesForSelfExtract=false`: las DLL nativas van sueltas junto al exe, porque la caché de extracción en %TEMP% es escribible por el usuario y un proceso elevado cargaría de ahí una DLL plantada. Por eso la release pasa a ser un zip.
- El instalador copia el exe más una lista cerrada de 6 DLL nativas.
- El XML de la tarea se escribe dentro de la carpeta protegida y schtasks se llama por ruta absoluta.
- El ayudante solo corre si está elevado y desde la ruta instalada.
- El ayudante valida que el dueño del pipe es su usuario. No usa `CurrentUserOnly`: con un token elevado .NET lo compara contra el grupo Administradores y rechazaba el pipe, y eso fue el bug de la primera prueba en vivo (salida 3).
- Suplantación limitada a `Identification`.
- `StartupHookSupport=false`.

Riesgo residual documentado en el README: malware que ya corra con el usuario podría usar la tarea para elevarse sin UAC (por ejemplo, con variables de entorno de perfilador de HKCU\Environment).

El ayudante ocupa ~21 MB privados y ~14 MB de working set tras recortarse una vez.

Prueba en vivo del usuario: instalar (UAC), Win sobre AmericasLauncher y sobre ventanas normales sin doble disparo, desinstalar (tarea y carpeta borradas) y reinstalar. Una falla aislada justo al activar, probablemente porque el ayudante todavía arrancaba; después de 2 minutos de reposo, ninguna falla. Al cerrar ZeroStart el ayudante sale y al reabrirlo arranca sin UAC.

### [x] F8 · Instalador (2026-12-04, v1.0.2)
El usuario pidió un instalador porque el zip suelto (exe + 6 DLL) "no va". Se usa Inno Setup 6 (`installer/ZeroStart.iss`, `installer/build.ps1`), instalado por usuario con winget con OK del usuario. Instala por usuario, sin admin, en `%LOCALAPPDATA%\Programs\ZeroStart`, con acceso en el menú Inicio y entrada en Aplicaciones. Usa lzma2 sólido: el Setup pesa 59 MB contra los 85 MB del zip. Idioma según la UI de Windows; inglés si no es español ni inglés.

La app suma modos sin WPF:
- `--quit`: comando "quit" por el pipe ZeroStart.Show; espera a que el proceso salga, en ~1 s.
- `--update-elevated-hook`: reinstala el ayudante con UAC solo si está instalado y es de otro build (compara ProductVersion).
- `--remove-elevated-hook`: lo quita con UAC solo si queda algo.

Si al arrancar el ayudante no existe (se desinstaló conservando datos), la opción se apaga sola.

Instalador:
- Al instalar: `--quit` de la copia instalada y `taskkill /F` de copias sueltas (las v1.0.0/1.0.1 no conocen `--quit`). Después, si "Iniciar con Windows" existía, lo apunta al exe instalado (`"exe" --background`, el mismo formato que `StartupEntry`).
- Al desinstalar: `--quit`, `--remove-elevated-hook`, borra el valor Run y pregunta si borrar `%LOCALAPPDATA%\ZeroStart` (por defecto No).

El zip portable sigue en la release.

Probado:
- Instalación interactiva del usuario sobre el build suelto con el ayudante: UAC de actualización y Win sobre AmericasLauncher OK.
- Actualización en silencio con la app corriendo.
- Migración desde una copia suelta: el valor Run queda apuntando al exe instalado.
- Desinstalación en silencio y la interactiva del usuario con el ayudante instalado: deja todo limpio y conserva los datos.

En el primer intento interactivo, el valor Run quedó apuntando a la copia vieja, y en la reproducción no pasó. Por eso el instalador ahora lo escribe directamente.

### Z1 Integración con ZeroBar (2026-12-05, T12 de ZeroBar)
ZeroBar (`..\ZeroBar`, barra de tareas de reemplazo) manda por el pipe `ZeroStart.Show` la línea `toggle-at bottom|top <x> <y>`
(píxeles físicos: centro de su botón Zero y borde interno de la barra). `Core/Windowing/AnchoredPlacement` parsea y calcula: la
launcher se centra en x a 12 DIP de y (encima con bottom, debajo con top), clampeada al work area del monitor del punto con
12 DIP a los lados; si está visible, se oculta (mismo guard de 300 ms que `Toggle`). Con top la apertura entra desde arriba
(`Motion.Open(..., fromY)`). Los caminos sin ancla (tecla Win, tray, `show`) eligen el borde con `Core/Windowing/DefaultEdge`:
reserva solo arriba en el work area → arriba; solo abajo → abajo; si no se puede decidir, el último borde de `toggle-at` (en
memoria) o abajo. Probado en vivo con el usuario (build de desarrollo en lugar de la instalada, después restaurada): clic en el
botón Zero y tecla Win, con la barra arriba y abajo. 1019 tests. Falta del lado ZeroStart (T12b de ZeroBar): tema compartido
`%LOCALAPPDATA%\Zero\theme.json`. La versión instalada (1.0.2) todavía no entiende `toggle-at`: hace falta una release.
Tema compartido (T12b de ZeroBar, 2026-12-05): `Core/Appearance/ZeroTheme` (copia del de ZeroBar, mismo JSON) + `ThemeSync`
(decisiones puras) y `App/Settings/ThemeSyncService` (I/O, watcher de `%LOCALAPPDATA%\Zero` con debounce de un tiro de 200 ms).
Arranque: si `theme.json` es válido, su modo y fondo pasan a los settings antes de elegir el modo de render; si falta, se crea con
los de ZeroStart y acento `System`. Cambio en ZeroStart → se escribe el archivo (conservando el acento) solo si modo o fondo
difieren; cambio del archivo → `SettingsStore.Update` solo si difieren (esa dirección nunca escribe), así el eco es un no-op.
Acento hex del archivo → `ApplicationAccentColorManager.Apply`; `System` → el de Windows. Sin selector de acento en ZeroStart
(lo tendrá la configuración de ZeroBar). Probado en vivo con el usuario: archivo → ZeroStart y ZeroBar (claro + rojo), y
Apariencia de ZeroStart → archivo → ZeroBar (oscuro, acento conservado). 1054 tests.
