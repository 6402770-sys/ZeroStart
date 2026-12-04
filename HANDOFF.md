# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados. Prioridad: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario delegó todo: NO preguntarle. Las decisiones van en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Nunca ejecutar comandos de energía reales (`ZS_NOPOWER=1` en Debug).
- Pruebas en vivo: NUNCA mandar teclas con SendInput (ya fueron a la ventana activa del usuario). Usar el pipe "ZeroStart.Show", UI Automation o código. Hacer backup y restaurar `%LOCALAPPDATA%\ZeroStart\settings.json` y el valor Run "ZeroStart", y matar ZeroStart al terminar.
- Flujo /savvy-flow: el orquestador revisa y los workers savvy-* implementan.

## Hecho (commits)
MVP completo, T1 a T13 (scaffold, hook de Win, UI, motor, apps, calculadora, comandos/web, archivos, portapapeles, ventanas, snippets, configuración, arranque/onboarding/ícono/README) más el arreglo del fuzzy, F1 (arreglos de la prueba manual), F2 (atajos y prefijos configurables), F3 (rediseño completo) y F4 (indexación Liviano/Completo, DB a prueba de corrupción, páginas de Configuración de Windows, aviso de animaciones). F3a: launcher (fondo Sólido/Acrílico/Mica, `Motion`, paleta de categorías, Inicio nuevo, resultados, drill-in y panel). F3b: configuración y onboarding (`PageHeader`, transición entre páginas, Apariencia con vista previa en vivo, tiles de tema y fondo y "Reiniciar ahora"). 793 tests en verde, Release sin warnings. Métricas en README y PLAN; con el fondo Sólido (default) todo cumple el presupuesto. Acrílico/Mica ocupan 95/101 MB privados ocultos, por encima de los 70 MB del presupuesto: es el costo aceptado de esa opción.

## Próximo paso
- F5 en curso (ver PLAN § Post-MVP F5): F5b → F5c → F5d, de a una (las tres tocan la launcher). Los arreglos chicos de Atajos y de la barra de título están sin commit y se suben con F5b.
- F4 hecho (9bfc18b F4a, e48d398 F4c, 8a02d72 F4b) y exe publicado. La zerostart.db real se rescató (16 launches y 12 clipboard intactos); la corrupta quedó como zerostart.corrupt-20261203-212553.db, y hay un resguardo en el scratchpad de la sesión 683259690636 (`zs-backup-f4c`). Próximo: la prueba manual del usuario de F4 (steamapps, modo Completo, "accesibilidad", aviso de animaciones con el SET real). Sin verificar en vivo: la recreación de files.db al cambiar de modo (solo tests), el SET real de animaciones y el refresco por WM_SETTINGCHANGE, y las URIs de ms-settings abiertas de verdad. E: no se indexa porque es extraíble (decisión: solo unidades fijas).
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
