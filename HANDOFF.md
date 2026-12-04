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
- **F6 hecho (2026-12-04): idiomas español/inglés** (ver PLAN § F6). Selector en Configuración → General → Idioma. Prueba en vivo OK en inglés (oscuro/claro, todas las páginas al tamaño mínimo, onboarding, búsqueda cruzada "apagar"→"Shut down") y regresión en español; capturas `i18n-*` en el scratchpad de la sesión 554200187159. "System" con la UI de Windows es-MX arranca en español. Exe publicado con F6. Los nombres de apps de Windows ("Bloc de notas"…) vienen del sistema y no se traducen. Durante la prueba apareció un apagado de Windows programado a 10 min (no lo generó ZeroStart: solo usa ExitWindowsEx inmediato) y el worker lo anuló con `shutdown /a`; avisado al usuario. `FilesPerformanceTests.Query_On200kRows_IsFast` y `FileIndexerTests.Dispose_WhilePaused_DoesNotHang` fallan a veces con la máquina cargada (pasan solos).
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
