# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados. Prioridad: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario delegó todo: NO preguntarle. Las decisiones van en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Nunca ejecutar comandos de energía reales (`ZS_NOPOWER=1` en Debug).
- Pruebas en vivo: NUNCA mandar teclas con SendInput (ya fueron a la ventana activa del usuario). Usar el pipe "ZeroStart.Show", UI Automation o código. Hacer backup y restaurar `%LOCALAPPDATA%\ZeroStart\settings.json` y el valor Run "ZeroStart", y matar ZeroStart al terminar.
- Flujo /savvy-flow: el orquestador revisa y los workers savvy-* implementan.

## Hecho (commits)
MVP completo, T1 a T13 (scaffold, hook de Win, UI, motor, apps, calculadora, comandos/web, archivos, portapapeles, ventanas, snippets, configuración, arranque/onboarding/ícono/README) más el arreglo del fuzzy, F1 (arreglos de la prueba manual), F2 (atajos y prefijos configurables) y F3a (launcher rediseñada: fondo Sólido/Acrílico/Mica, `Motion`, paleta de categorías, Inicio nuevo, resultados, drill-in y panel). 719 tests en verde, Release sin warnings. Métricas en README y PLAN; con el fondo Sólido (default) todo cumple el presupuesto. Acrílico/Mica ocupan 95/101 MB privados ocultos, por encima de los 70 MB del presupuesto: es el costo aceptado de esa opción.

## Próximo paso
- F3b: la configuración y el onboarding con el mismo lenguaje visual. Encabezado de página con ícono tintado de la paleta (`CategoryBrushes`). Apariencia con vista previa en vivo, tiles de tema, selector Sólido/Acrílico/Mica (avisa que el render por hardware suma ~30 MB y ofrece "Reiniciar ahora" vía `AppRestart.RestartNow()` cuando `AppearanceService.RestartRequired`) y toggle de animaciones; transición entre páginas vía `Motion`. Onboarding con backdrop. Ver PLAN § Post-MVP F3 y § Decisiones (bullet F3a).
- Sin verificar de F3a: hover con escala, botón de pin de sugeridos, tiempos de animación, cambio en caliente Acrílico <-> Mica. Un .lnk reciente con destino borrado no se detecta.
## Sin probar en vivo
- Salir desde el tray (solo se revisó el código), grabación de teclas del HotkeyBox, arrastre de apps entre categorías, Reindexar, hotkeys de ventanas, "siguiente monitor" (hay un solo monitor), Ctrl+V del portapapeles hacia otra app, AltGr, teclas muertas y CapsLock del expander, apps excluidas, ícono del tray a simple vista.
- Win+E, Win+D, Win+Shift+S, Win+Tab y RWin en vivo (pendiente desde T2).

## Pendientes chicos
- La "E" recortada y la muesca que aparecieron en capturas viejas no se reprodujeron en T13 (9 estados del launcher).
- Un atajo ya ocupado por otra app falla en silencio (no hay aviso en la configuración).
- CPU en reposo: 16 a 47 ms cada 60 s (≈0,05 %), probablemente por eventos de los watchers.
- El exe pesa ~229 MB sin compresión (comprimir subiría la RAM y el arranque).
- Carpetas `zs-icons-probe-*` sobrantes en %TEMP% (inofensivas).
