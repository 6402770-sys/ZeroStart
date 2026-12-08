# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados. Prioridad: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario delegó todo: NO preguntarle. Las decisiones van en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Nunca ejecutar comandos de energía reales (`ZS_NOPOWER=1` en Debug).
- Pruebas en vivo: NUNCA mandar teclas con SendInput (ya fueron a la ventana activa del usuario). Usar el pipe "ZeroStart.Show", UI Automation o código. Hacer backup y restaurar `%LOCALAPPDATA%\ZeroStart\settings.json` y el valor Run "ZeroStart", y matar ZeroStart al terminar.
- Flujo /savvy-flow: el orquestador revisa y los workers savvy-* implementan.

## Hecho (commits)
MVP completo, T1 a T13 (scaffold, hook de Win, UI, motor, apps, calculadora, comandos/web, archivos, portapapeles, ventanas, snippets, configuración, arranque/onboarding/ícono/README) más el arreglo del fuzzy, F1 (arreglos de la prueba manual), F2 (atajos y prefijos configurables), F3 (rediseño completo), F4 (indexación Liviano/Completo, DB a prueba de corrupción, páginas de Configuración de Windows, aviso de animaciones) y F5 (modo "Anclar apps", acciones como el menú contextual de Windows 11, explorar carpetas desde la búsqueda) y F6 (español e inglés). F3a: launcher (fondo Sólido/Acrílico/Mica, `Motion`, paleta de categorías, Inicio nuevo, resultados, drill-in y panel). F3b: configuración y onboarding (`PageHeader`, transición entre páginas, Apariencia con vista previa en vivo, tiles de tema y fondo y "Reiniciar ahora"). 942 tests en verde (F6), Release sin warnings. Métricas en README y PLAN; con el fondo Sólido (default) todo cumple el presupuesto. Acrílico/Mica ocupan 95/101 MB privados ocultos, por encima de los 70 MB del presupuesto: es el costo aceptado de esa opción.

## Próximo paso
- **2026-12-08: release v1.3.0 PUBLICADA e instalada: apps nuevas sin reiniciar** (https://github.com/6402770-sys/ZeroStart/releases/tag/v1.3.0; Setup silencioso; pareja ZeroBar v0.3.0). Reporte del usuario: una app recién instalada no aparecía hasta reiniciar.
  Causas confirmadas con sonda: el refresco corría a los 2 s y shell:AppsFolder lista el .lnk nuevo a ~2,6 s (sin reintento hasta el
  stale de 10 min), y carpetas movidas/renombradas no generaban evento; además un refresco pedido durante otro se perdía (código) y
  MSIX no crea .lnk. Arreglo: `Core/Apps/RefreshScheduler` (pendiente nunca perdido, reintentos 2/5/15 s tras el último evento),
  watcher de carpetas, `Error` del watcher = evento, `PackageCatalog` (MSIX, sin probar con un paquete real), stale 10 min → 1 min
  (refresco 50–125 ms). Probado en vivo por UIA con la build de dev: un .lnk nuevo aparece en ~7 s y desaparece igual al borrarlo.
  Archivos ya andaban (~2 s; con la launcher abierta el indexador pausa por diseño). 1109 tests.
- **2026-12-08: release v1.2.0 PUBLICADA** (https://github.com/6402770-sys/ZeroStart/releases/tag/v1.2.0: Setup, zip y .sha256; notas en `dist\notes.md`; `<Version>` 1.2.0). Instalada en la máquina del usuario (Setup silencioso, 2026-12-08; arrancada con `--background`). Pareja: ZeroBar v0.2.0. Scroll con la sombra medido por UIA: igual o mejor que Acrílico (594 vs 719 ms CPU en 4,4 s).
- **2026-12-08: fondo Transparente (commit "Fondo Transparente"; probado en vivo 2026-12-08: la launcher se ve translúcida con sombra en el texto;
  sobre una ventana con mucho texto, al 45 % el texto de atrás competía: el usuario pidió subir el default a 60 %, hecho).** Pedido del usuario (Acrílico/Mica no le convencen). Se SUMA
  `BackdropKind.Transparent` (render por hardware, DWMSBT_NONE, ~+30 MB como Acrílico) y es el default de fábrica; tinte propio
  `General.TransparentOpacity` 60 % (0–80; opaco si Windows apagó la transparencia); sombra de legibilidad en `Root`, sin `PanelShadow`.
  Configuración/onboarding se ven como Acrílico con Transparente. 1098 tests en verde. Falta: prueba en vivo (Solid → Transparent pide
  reinicio), revisar fluidez del scroll con la sombra, release. Detalle en PLAN § Decisiones 2026-12-08.
- **Z2 hecho (2026-12-06), SIN release: la tecla Win abre anclada al botón Zero de ZeroBar.** `ZeroBarClient` pregunta
  `get-start-anchor` al pipe `ZeroBar.Control` (≤ 50 ms, sin pipe = default al instante); `LauncherWindow.Toggle/ShowFromPipe` usan
  la respuesta (`_showVersion` descarta consultas viejas). Parser en `Core/Windowing/AnchoredPlacement`. SPEC § Pipes e integración
  con ZeroBar. 1072 tests. Probado en vivo con el usuario corriendo `bin\Release\...\ZeroStart.App.exe --background` (la instalada
  1.1.0 no lo tiene). **Versión 1.1.1 armada e instalada (2026-12-07)**: Setup, zip, .sha256 y `dist/notes.md` en `dist/`; instalada por el usuario desde su terminal y probada (Win anclada con ZeroBar). Release v1.1.1 PUBLICADA en GitHub (Setup, zip y .sha256).
- **Z1 hecho (2026-12-05): integración con ZeroBar** (ver PLAN § Z1): `toggle-at` por el pipe y la tecla Win respeta la barra arriba. **Release v1.1.0 PUBLICADA** (tag v1.1.0: Setup + zip + .sha256) e instalada en la máquina del usuario (Setup silencioso; no reabre la app: hubo que arrancarla con `--background`). También el tema compartido `%LOCALAPPDATA%\Zero\theme.json` (modo, acento, fondo), probado en vivo con ZeroBar.
- **F8 hecho (2026-12-04): instalador Inno Setup, release v1.0.2 PUBLICADA** (tag v1.0.2: Setup + zip + .sha256) (ver PLAN § F8). `installer\build.ps1` arma `dist\ZeroStart-Setup-<v>.exe`, el zip portable y los .sha256. Requiere Inno Setup 6, instalado por usuario en `%LOCALAPPDATA%\Programs\Inno Setup 6`. Modos nuevos del exe: `--quit`, `--update-elevated-hook` y `--remove-elevated-hook`. Si el ayudante no existe al arrancar, la opción se apaga sola. El usuario tiene instalada la 1.0.2 en `%LOCALAPPDATA%\Programs\ZeroStart` (corre de ahí, valor Run correcto). La opción de administrador quedó apagada tras la prueba de desinstalación; la vuelve a prender si quiere. Sin verificar: actualizar desde una versión instalada anterior real (la primera instalada es esta) y Windows en otro idioma.
- **F7 hecho (2026-12-04): tecla Win sobre apps de administrador, release v1.0.1 PUBLICADA** (tag v1.0.1, zip + .sha256 en GitHub) (ver PLAN § F7). Causa: UIPI. Con AmericasLauncher elevado (High), el hook de ZeroStart (Medium) no recibe Win. OJO: medir la elevación con el token (TokenIntegrityLevel), no con `Process.Handle`.
  - Solución: ayudante elevado opcional (mismo exe con `--elevated-hook`, copia en `%ProgramFiles%\ZeroStart\ElevatedHook`, tarea `\ZeroStart\ElevatedHook` y pipe hello/go/tap).
  - La release pasa a ser un ZIP (exe + 6 DLL nativas): el publish ya no extrae nativas a %TEMP%, por seguridad del proceso elevado.
  - También quedaron:
    - `ReplayWithMask`: el hook suprime el Win-up físico e inyecta máscara + Win-up en un solo SendInput.
    - El registro opt-in `ZS_KEYLOG=1` (`%LOCALAPPDATA%\ZeroStart\keylog.txt`).
  - Prueba en vivo OK con el usuario: instalar, Win sobre la app elevada y sobre ventanas normales, desinstalar limpio, reinstalar, cierre y reapertura sin UAC, y reposo de 2 minutos sin fallas. Hubo una falla aislada justo al activar, probablemente porque el ayudante todavía arrancaba (tarda ~1-2 s).
  - Sin verificar:
    - Reinicio real de Windows con "Iniciar con Windows" y el ayudante.
    - Un usuario estándar (la opción debería quedar gris).
    - Win+combos con el ayudante activo (Win+E, etc.).
  - (Superado por F8: el usuario ya usa la versión instalada en %LOCALAPPDATA%\Programs\ZeroStart.)
- **Release v1.0.0 (2026-12-04)**: repo público https://github.com/6402770-sys/ZeroStart (licencia MIT), release `v1.0.0` con `ZeroStart.exe` y su SHA-256. Antes del primer push se reescribió la historia: autor y committer pasaron al noreply de GitHub (`297665749+6402770-sys@users.noreply.github.com`, también en `git config user.email` del repo) y se sacó `docs/RESEARCH.md` de todos los commits (queda local en `%USERPROFILE%\Documents\ZeroStart-privado\RESEARCH.md`). Resguardo de la historia anterior: `zerostart-pre-release.bundle` en el scratchpad de la sesión 554200187159. Versión en `Directory.Build.props` (`<Version>`): subirla en cada release. README con descarga, aviso de SmartScreen (exe sin firmar) y sección en inglés. FilesPerformanceTests corre en una colección sin paralelismo (ya no falla por carga).
- **F6 hecho (2026-12-04): idiomas español/inglés** (ver PLAN § F6). Selector en Configuración → General → Idioma. Prueba en vivo OK en inglés (oscuro/claro, todas las páginas al tamaño mínimo, onboarding, búsqueda cruzada "apagar"→"Shut down") y regresión en español; capturas `i18n-*` en el scratchpad de la sesión 554200187159. "System" con la UI de Windows es-MX arranca en español. Exe publicado con F6. Los nombres de apps de Windows ("Bloc de notas"…) vienen del sistema y no se traducen. Durante la prueba apareció un apagado de Windows programado a 10 min (no lo generó ZeroStart: solo usa ExitWindowsEx inmediato) y el worker lo anuló con `shutdown /a`; avisado al usuario. `FileIndexerTests.Dispose_WhilePaused_DoesNotHang` falló una vez con la máquina cargada (pasa sola).
- **F5 hecho** (eb2d1b6 F5b, 7e1b3e9 F5c, commit F5d de 2026-12-04). Exe publicado con F5 (`src/ZeroStart.App/bin/Release/net10.0-windows10.0.22621.0/win-x64/publish/`). Próximo: la prueba manual del usuario de F4 y F5 (explorar carpetas con Tab/→/Retroceso, acciones del menú contextual, modo "Anclar apps").
- F5d (explorar carpetas escribiendo la ruta: `Core/Files/ExplorePath.cs`, `FolderListing.cs`, `App/ViewModels/LauncherViewModel.Explore.cs`). Prueba en vivo OK en oscuro y claro (capturas `f5d-*` en el scratchpad de la sesión 554200187159): steamapps, filtro, Tab desde un resultado, Retroceso sube, `~\`, carpeta inexistente, WinSxS "Mostrando 5.000 de 21.127…". RAM oculta 53,2 MB → 57,1 MB tras explorar System32 y el trim. Enumeración: System32 14-17 ms, WinSxS 57 ms. Acento en claro: pin anclado 7,0:1 y selección 4,6:1 (el contorno del pin sin anclar queda en 2,95:1). Sin verificar: Enter sobre una carpeta y → en vivo (solo código).
- Sin verificar de F5c: Ejecutar como administrador, Abrir con…, Editar en el Bloc de notas, Abrir en Terminal, Anclar a Acceso rápido, elegir un comando real del menú contextual (solo se mostró y se cerró), Cortar y pegar en el Explorador, y Alt+Enter/Shift+F10 con teclado real. De F5b: el clic y el Enter reales sobre el tile "Anclar" (se entró al modo por código).
- F4 hecho (9bfc18b F4a, e48d398 F4c, 8a02d72 F4b). La zerostart.db real se rescató (16 launches y 12 clipboard intactos); la corrupta quedó como zerostart.corrupt-20261203-212553.db, y hay un resguardo en el scratchpad de la sesión 683259690636 (`zs-backup-f4c`). Próximo: la prueba manual del usuario de F4 (steamapps, modo Completo, "accesibilidad", aviso de animaciones con el SET real). Sin verificar en vivo: la recreación de files.db al cambiar de modo (solo tests), el SET real de animaciones y el refresco por WM_SETTINGCHANGE, y las URIs de ms-settings abiertas de verdad. E: no se indexa porque es extraíble (decisión: solo unidades fijas).
- Sin verificar de F3: hover con escala y botón de pin de los sugeridos, hover de los tiles de Apariencia, tiempos de animación, el error de "No se pudo reiniciar" y el aviso cuando Windows tiene las animaciones apagadas. Un .lnk reciente con destino borrado no se detecta.
## Sin probar en vivo
- Salir desde el tray (solo se revisó el código), grabación de teclas del HotkeyBox, arrastre de apps entre categorías, Reindexar, hotkeys de ventanas, "siguiente monitor" (hay un solo monitor), Ctrl+V del portapapeles hacia otra app, AltGr, teclas muertas y CapsLock del expander, apps excluidas, ícono del tray a simple vista.
- Win+E, Win+D, Win+Shift+S, Win+Tab y RWin en vivo (pendiente desde T2).

## Pendientes chicos
- La "E" recortada y la muesca que aparecieron en capturas viejas no se reprodujeron en T13 (9 estados del launcher).
- Un atajo ya ocupado por otra app falla en silencio (no hay aviso en la configuración).
- CPU en reposo: 16 a 47 ms cada 60 s (≈0,05 %), probablemente por eventos de los watchers.
- El exe pesa ~229 MB sin compresión (comprimir subiría la RAM y el arranque).
- Carpetas `zs-icons-probe-*` sobrantes en %TEMP% (inofensivas).
