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
- F3a (en curso, worker savvy-careful, sin commit): fondo Acrílico/Mica/Sólido (`Backdrop`, Sólido = SoftwareOnly), toggle `Animations` con helper `Motion`, paleta de categorías y launcher nueva según el mockup aprobado: chips de prefijos, saludo con fecha y hora, sugeridos para anclar, recientes con apps y archivos (`%APPDATA%\Microsoft\Windows\Recent`), categorías como tarjetas de color y animaciones. Los detalles de diseño están en este punto y en PLAN § Post-MVP F3. Si se corta la sesión, revisar `git status`, compilar, correr los tests y mirar las capturas `f3a-*.png` del scratchpad antes de commitear.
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
