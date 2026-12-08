# ZeroStart: especificación

Reemplazo del menú Inicio de Windows 11: un launcher con mejor diseño, mejor organizado y con features tipo Raycast.
La investigación previa no está en el repo.

## Objetivos (MVP)
1. Al tocar **Win sola** se abre ZeroStart en lugar del menú Inicio, en menos de 150 ms desde que está en memoria.
2. Inicio útil sin escribir: **Anclados**, **Recientes** y **apps por categoría**, mejor organizado que el de Windows.
3. Un buscador unificado (apps, archivos, comandos, calculadora, portapapeles, snippets, quicklinks, ventanas) que
   se maneja entero con teclado.
4. Features tipo Raycast: calculadora y conversiones, comandos de sistema, búsqueda web y quicklinks, búsqueda de
   archivos con índice propio, historial del portapapeles, gestión de ventanas y snippets con autoexpansión.

## No-objetivos (MVP)
- Extensiones de terceros, IA, dictado, Wi-Fi/Bluetooth, escritorios virtuales.
- Helper UIAccess, que exige firma de código. Limitación documentada: con una ventana admin en primer plano, la tecla Win abre el Inicio de Windows.
- Interceptar el click en el botón Inicio de la barra de tareas (queda como fase 2).
- Everything como backend de archivos (prohibido por requisito).
- Instalador MSIX: el MVP se publica como build portable + entrada en "Iniciar con Windows".

## Stack
- C# 14 / **.NET 10** (`net10.0-windows10.0.22621.0`), **WPF**.
- `WPF-UI` (lepoco/wpfui) 4.x para el estilo Fluent y Mica, y `CommunityToolkit.Mvvm` 8.x.
- `Microsoft.Data.Sqlite` (FTS5 incluido en el bundle `SQLitePCLRaw.bundle_e_sqlite3`).
- `Microsoft.Windows.CsWin32` para P/Invoke generado (`NativeMethods.txt`).
- Tests: xUnit 2.x con `FluentAssertions`, solo en `ZeroStart.Core.Tests`.

## Presupuesto de recursos (requisito del usuario: mínimo CPU/RAM sin perder velocidad)
| Métrica | Objetivo |
|---|---|
| CPU en reposo (oculto) | ~0 % (sin timers ni polling: todo por eventos) |
| RAM en reposo, oculto > 30 s | ≤ 40 MB de working set y ≤ 70 MB de private bytes |
| RAM con launcher abierto | ≤ 120 MB de private bytes |
| Apertura (Win → ventana visible) | ≤ 100 ms en caliente y ≤ 300 ms después de un trim |
| Búsqueda tipeada (apps) | ≤ 16 ms por tecla en el hilo UI |
| Indexador de archivos | hilo `BelowNormal` con I/O de baja prioridad. Pausa mientras el launcher está visible y con batería < 20 %. |

Reglas de implementación (aplican a todas las tareas):
- **Sin Generic Host**: solo `Microsoft.Extensions.DependencyInjection` (el host suma memoria y arranque).
- GC: `ServerGarbageCollector=false`, `ConcurrentGarbageCollection=false`, `System.GC.ConserveMemory=7` y
  `TieredPGO`. Publicar con **ReadyToRun** (arranque rápido sin JIT).
- **Trim al ocultar**: 30 s después de ocultar el launcher se liberan los resultados y las previews, se hace un
  `GC.Collect` compactante y se recorta el working set (`SetProcessWorkingSetSizeEx(-1,-1)`), igual que Raycast
  (RESEARCH). Al mostrarlo de nuevo no se recrea nada.
- Íconos: decodificados al tamaño final (`DecodePixelWidth`), `Freeze()`, caché LRU en memoria acotada (≤ 300) y
  caché PNG en disco. Nunca se cargan íconos de resultados que no están visibles.
- Listas siempre virtualizadas (`VirtualizingStackPanel`, recycling). Sin efectos de blur por software: Mica/acrylic
  vía DWM (gratis en CPU).
- Providers lentos (archivos, portapapeles) solo consultan SQLite con `LIMIT`. Nada se carga entero en memoria
  salvo el catálogo de apps (cientos de items).
- Ventana de Settings: se crea al abrirla y se destruye al cerrarla (no vive en memoria).
- SQLite: `cache_size=-2000` (2 MB), `mmap_size=0`, WAL y conexiones cortas.
- Hook de teclado: callback O(1) sin allocations.

## Arquitectura
Un solo proceso, de instancia única (mutex con nombre). La ventana se crea al iniciar y se mantiene oculta, y se
muestra/oculta, nunca se recrea, para abrir al instante.

```
src/
  ZeroStart.App/        WPF: ventana launcher, vistas, view-models, tray, settings UI, composición (DI)
  ZeroStart.Core/       sin WPF: modelos, búsqueda, ranking, providers, calculadora, storage, settings
  ZeroStart.Platform/   Win32: hook de teclado, shell (AppsFolder, íconos), ventanas, portapapeles, SendInput, energía
tests/
  ZeroStart.Core.Tests/
```

Dependencias: App → Core y Platform. Platform → Core (para las interfaces). Core no depende de nada de Windows UI.

### Pipes e integración con ZeroBar
- `ZeroStart.Show` (servidor en ZeroStart, una línea por conexión): `show` (segunda ejecución), `quit` (`--quit`) y
  `toggle-at bottom|top <x> <y>` (lo manda ZeroBar al hacer clic en su botón Zero: abre anclada a ese punto, en píxeles físicos).
- `ZeroBar.Control` (servidor en ZeroBar; ZeroStart es solo cliente): ZeroStart escribe `get-start-anchor` y lee una línea,
  `anchor bottom|top <x> <y>` (el mismo punto que llevaría `toggle-at`) o `none` (la barra no tiene botón Zero). Se hace cuando
  la launcher se abre sin ancla propia (tecla Windows, atajo alternativo, ayudante elevado, pipe `show`), para que quede en el
  mismo lugar que con el botón. Reglas: si el pipe no existe (ZeroBar no corre) se abre en el acto, sin consulta; si existe, la
  consulta (conectar + escribir + leer) tiene un tope total de 50 ms y se hace fuera del hilo de UI; cualquier error, timeout o
  `none` abre con la posición por defecto de siempre (`DefaultEdge`). `ZS_PERF=1` registra su duración en `perf.log`
  (`zerobar-anchor <resultado> <ms> ms`); el `first-render` incluye esa espera.
- Carreras: cada pedido de mostrar sube una versión; solo la última consulta pendiente muestra. Un segundo toque de alternar
  (otra tecla Win, `toggle-at`) con la consulta en curso cancela la apertura pendiente (alternar = cerrar lo que iba a abrirse);
  `show` con una consulta en curso no hace nada (esa misma muestra). Cualquier otra apertura invalida las consultas viejas, así
  la ventana no se abre dos veces ni se reabre después de ocultarse. Se respeta el guard de 300 ms del auto-ocultado.

### Modelo de búsqueda
```csharp
interface ISearchProvider {
  string Id { get; }                       // "apps", "files", "calc", ...
  bool IsFallback { get; }                 // web search: se muestra si no hay nada mejor
  ValueTask<IReadOnlyList<SearchResult>> QueryAsync(Query q, CancellationToken ct);
}
record SearchResult(string Id, string Title, string? Subtitle, IconRef Icon, string Section,
                    double Score, IReadOnlyList<ResultAction> Actions);   // Actions[0] = acción por defecto (Enter)
record ResultAction(string Title, KeyGesture? Shortcut, Func<ActionContext, Task> Execute, bool Destructive = false);
```
- El `SearchEngine` consulta los providers en paralelo con debounce de 30 ms, cancela la consulta anterior y fusiona
  por sección.
- **Ranking:** score fuzzy (por subsecuencia, con bonus por inicio de palabra, iniciales tipo "vsc"→"Visual Studio
  Code" y coincidencia exacta) × peso del provider + **frecencia** (lanzamientos recientes con decaimiento de 7 días).
- Prefijos opcionales: `>` comandos, `/` archivos, `=` calculadora, `cb ` portapapeles, `w ` ventanas, `!` snippets.
  Sin prefijo se busca todo.

### Datos
- `%LOCALAPPDATA%\ZeroStart\settings.json`: configuración del usuario (hotkey, anclados, categorías editadas,
  carpetas indexadas, motores web, quicklinks, snippets, tema). Se guarda de forma atómica (temp + rename).
- `%LOCALAPPDATA%\ZeroStart\zerostart.db` (SQLite, WAL): `launches` (frecencia), `clipboard`, `files` + `files_fts`
  (FTS5 trigram).
- `%LOCALAPPDATA%\ZeroStart\icons\`: PNG cacheados por hash del AUMID/ruta.

### Categorías (la mejora central sobre el Inicio)
Cada app se asigna a una categoría con reglas en orden: 1) override del usuario, 2) carpeta del Start Menu
(ej. "Herramientas de Windows"), 3) tabla de reglas por nombre/publisher/exe (`categories.json` embebido:
VS Code→Desarrollo, Steam→Juegos, etc.), 4) "Otros". Categorías por defecto: **Desarrollo, Juegos, Internet,
Multimedia, Productividad, Creatividad, Sistema, Otros**. El usuario puede mover apps entre categorías y
renombrar, ocultar o reordenar las categorías.

### Fondos de la launcher y tema compartido
- Cuatro fondos (`General.Backdrop`): **Transparent** (default de fábrica), **Solid**, **Acrylic** y **Mica**. Transparente deja ver lo que hay detrás
  sin desenfoque: DWM sin backdrop del sistema (`DWMSBT_NONE`) con el marco extendido, más un tinte de la superficie del tema cuya opacidad
  es `General.TransparentOpacity` (entero en %, default 60, acotado a 0 a 80; solo de ZeroStart, no va en `theme.json`). Si Windows tiene
  apagada la transparencia (`HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency` = 0) el tinte es opaco.
- Transparente, Acrílico y Mica usan render por hardware (~30 MB más); Sólido, por software. El modo de render se fija al arrancar: entre
  Sólido y los otros se pide reiniciar; entre Transparente, Acrílico y Mica el cambio es en caliente.
- Solo en Transparente: el panel de acciones no lleva sombra y todo el contenido de la launcher (por encima de la capa de tinte) lleva una única
  sombra de legibilidad (negra en oscuro, blanca en claro; opacidad 0,6, desenfoque 4, profundidad 1, hacia abajo).
- Configuración → Apariencia: tiles Transparente, Sólido, Acrílico y Mica; con Transparente, el control "Opacidad del fondo" (0 a 80 %) con
  vista previa en vivo. Las ventanas de Configuración y de bienvenida tienen su propio fondo: con Transparente se ven como con Acrílico.
- Contrato de `%LOCALAPPDATA%\Zero\theme.json` (compartido con ZeroBar): `"backdrop": "Transparent|Solid|Acrylic|Mica"` (sin distinguir
  mayúsculas al leer; se escribe exactamente `Transparent`). Campo ausente = Transparent (default de fábrica); texto desconocido = Solid.

## Features del MVP

| # | Feature | Detalle |
|---|---|---|
| F1 | Activación | La tecla Win sola abre/cierra el launcher (se puede apagar). Atajo alternativo configurable (default Alt+Space). Esc o perder el foco lo cierra. Ícono en el tray. |
| F2 | Apps | Enumeración por AppsFolder (Win32 + MSIX), íconos, búsqueda fuzzy y acciones: abrir, ejecutar como admin, abrir ubicación, anclar/desanclar, cambiar categoría, desinstalar (abre Configuración). |
| F3 | Inicio | Anclados (grilla, reordenable con drag), Recientes (últimas 8 apps/archivos), categorías. |
| F4 | Calculadora | Resultado inline al tope. Enter copia el resultado. Unidades, bases y porcentajes. |
| F5 | Comandos de sistema | Bloquear, suspender, hibernar, reiniciar, apagar, cerrar sesión, vaciar papelera, abrir configuración de Windows (ms-settings:). Las destructivas piden confirmación. |
| F6 | Web y quicklinks | Fallback "Buscar «x» en Google/DuckDuckGo/…". Quicklinks con plantilla `{query}` y keyword (ej. `yt gatos`). |
| F7 | Archivos | Índice propio (SQLite FTS5 trigram) de las carpetas configuradas, actualizado con FileSystemWatcher. Acciones: abrir, abrir ubicación, copiar ruta, abrir con… |
| F8 | Portapapeles | Historial (texto, imágenes y archivos; 500 entradas o 30 días, configurable) con vista previa. Enter pega en la app anterior. Se pueden fijar entradas. Ignora apps excluidas (ej. gestores de contraseñas). |
| F9 | Ventanas | Cambiar a ventana abierta (búsqueda). Comandos: mitad izq/der, tercios, maximizar, centrar, restaurar, mover al siguiente monitor, siempre encima. Hotkeys globales opcionales para cada uno. |
| F10 | Snippets | CRUD en settings. Búsqueda y pegado desde el launcher. Autoexpansión por keyword (ej. `;mail`) con placeholders `{date}`, `{time}` y `{clipboard}`. |
| F11 | Settings | Ventana de configuración (Wpf.Ui NavigationView): General, Apps y categorías, Archivos, Portapapeles, Snippets, Quicklinks, Ventanas, Atajos, Apariencia. |
| F12 | Arranque | "Iniciar con Windows" (Run key en HKCU). Instancia única. Si se invoca una segunda vez, muestra la ventana existente. |

## Diseño (UI)
Las referencias visuales están en los mockups aprobados (ver PLAN, tarea de diseño). Resumen:
- Ventana de 720×600 sin bordes, con Mica oscuro y esquinas de 8 px, centrada horizontalmente y 12 px arriba de la
  barra de tareas del monitor activo. Animación de entrada: slide-up de 12 px con fade, en 120 ms.
- **Barra de búsqueda** arriba (alto 52, texto 16 px), con el chip del prefijo activo a la izquierda.
- **Vista Inicio (sin texto):** sección "Anclados" en grilla de 6 columnas (ícono de 32 y label de 12 px, 2 filas
  visibles). Abajo, en dos columnas, "Recientes" (lista compacta) y "Categorías" (lista con conteo; al elegir una se
  ve la grilla de esa categoría, con breadcrumb).
- **Vista Resultados (con texto):** lista con secciones (Calculadora como tarjeta destacada al tope, Mejor
  coincidencia, Apps, Comandos, Archivos, Ventanas, Portapapeles, Web). Fila de 44 px: ícono 24, título, subtítulo
  gris y tag del tipo a la derecha. Con selección, panel de vista previa a la derecha para archivos e imágenes del
  portapapeles.
- **Panel de acciones (Ctrl+K):** popover con las acciones del resultado y sus atajos.
- **Footer** (alto 40): avatar y nombre del usuario a la izquierda; a la derecha hints de teclado
  (`↵ Abrir · Ctrl+K Acciones`), ícono de settings y botón de energía con menú.
- Teclado: ↑↓ mueven, ←→ en la grilla, Tab cambia de foco entre zonas, Enter ejecuta, Ctrl+Enter acción
  secundaria, Ctrl+K acciones, Esc limpia el texto o cierra, Ctrl+1..9 abre el anclado N.
- Colores: los de Wpf.Ui (tema del sistema claro/oscuro) con el acento del sistema.

## Definición de "hecho" (MVP)
- `dotnet build -c Release` sin warnings nuevos y `dotnet test` en verde.
- Win sola abre ZeroStart, Win+E sigue abriendo el Explorador, y el menú Inicio de Windows no aparece al soltar Win.
- Las features F1–F12 funcionan en Windows 11 23H2 o posterior, con teclado y mouse.
- Se cumple el presupuesto de recursos (sección "Presupuesto de recursos"), medido en Release publicado.
- Al salir no queda ningún hook ni listener colgado.
