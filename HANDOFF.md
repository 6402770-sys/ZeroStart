# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados. Prioridad: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario delegó todo: NO preguntarle. Las decisiones van en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Nunca ejecutar comandos de energía reales (`ZS_NOPOWER=1` en Debug).
- Pruebas en vivo: NUNCA mandar teclas con SendInput (ya fueron a la ventana activa del usuario). Usar el pipe "ZeroStart.Show", UI Automation o código. Hacer backup y restaurar `%LOCALAPPDATA%\ZeroStart\settings.json` y el valor Run "ZeroStart", y matar ZeroStart al terminar.
- Flujo /savvy-flow: el orquestador revisa y los workers savvy-* implementan.

## Hecho (commits)
MVP completo, T1 a T13 (scaffold, hook de Win, UI, motor, apps, calculadora, comandos/web, archivos, portapapeles, ventanas, snippets, configuración, arranque/onboarding/ícono/README) más el arreglo del fuzzy, F1 (arreglos de la prueba manual) y F2 (atajos y prefijos configurables). 643 tests en verde, Release sin warnings, exe único publicado. Métricas medidas en README y PLAN (todas dentro del presupuesto).

## Próximo paso
- F3a (implementada, sin commit, a revisar por el orquestador): fondo Acrílico/Mica/Sólido, `Motion`, paleta de categorías, Inicio nuevo (chips de prefijos, saludo + reloj de un disparo, sugeridos con botón de pin, recientes con archivos de Windows, tarjetas de categoría), resultados con indicador, drill-in y panel. Build Release 0 warnings, 719 tests en verde, capturas `f3a-*.png` en el scratchpad de la sesión 683259690636. El modo de render (Sólido = software; Acrílico/Mica = hardware) se fija al arrancar: cambiar entre Sólido y los otros pide reiniciar (`AppearanceService.RestartRequired` + `AppRestart.RestartNow()`, probado el espera del mutex); Acrílico <-> Mica es en caliente. Pendiente: medición Release publicada en los 3 modos (RAM/CPU/apertura), commit y F3b. Aviso: la apertura en frío (primera vez) en builds sin R2R subió ~92 -> ~135 ms; en caliente igual (11-18 ms); medir en el publicado (R2R).
- Después: F3b, la configuración y el onboarding con el mismo lenguaje visual. Encabezado de página con ícono tintado de la paleta; Apariencia con vista previa en vivo, tiles de tema, selector Acrílico/Mica/Sólido (avisa que la GPU suma ~30 MB y ofrece "Reiniciar ahora" si cambia el render) y toggle de animaciones; transición entre páginas. Onboarding con backdrop.
- Medir RAM y apertura en los 3 modos de fondo y anotarlo en README y PLAN.
## Sin probar en vivo
- Salir desde el tray (solo se revisó el código), grabación de teclas del HotkeyBox, arrastre de apps entre categorías, Reindexar, hotkeys de ventanas, "siguiente monitor" (hay un solo monitor), Ctrl+V del portapapeles hacia otra app, AltGr, teclas muertas y CapsLock del expander, apps excluidas, ícono del tray a simple vista.
- Win+E, Win+D, Win+Shift+S, Win+Tab y RWin en vivo (pendiente desde T2).

## Pendientes chicos
- La "E" recortada y la muesca que aparecieron en capturas viejas no se reprodujeron en T13 (9 estados del launcher).
- Un atajo ya ocupado por otra app falla en silencio (no hay aviso en la configuración).
- CPU en reposo: 16 a 47 ms cada 60 s (≈0,05 %), probablemente por eventos de los watchers.
- El exe pesa ~229 MB sin compresión (comprimir subiría la RAM y el arranque).
- Carpetas `zs-icons-probe-*` sobrantes en %TEMP% (inofensivas).
