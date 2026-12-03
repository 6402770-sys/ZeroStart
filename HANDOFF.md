# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados. Prioridad: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario delegó todo: NO preguntarle. Las decisiones van en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Se puede probar el hook de Win en vivo, matando siempre el proceso al terminar. Nunca ejecutar comandos de energía reales (usar `ZS_NOPOWER=1`).
- Flujo /savvy-flow: el orquestador revisa y los workers savvy-* implementan (máximo 2 en paralelo, sin compartir archivos).

## Hecho (commits)
T1 scaffold · T2 hook de Win · T3 UI · T4 motor de búsqueda · T5 apps reales, íconos e integración · T6 calculadora · T7 comandos, web y quicklinks · T8 indexador de archivos · arreglo del fuzzy · T9 portapapeles · T10 ventanas · T11 snippets · T12 ventana de configuración (ver PLAN § Decisiones). 577 tests en verde, Release sin warnings.

## Próximo paso (en este orden)
1. T13 arranque, onboarding, ícono, artefacto visual, medición, publish y README (medium, en curso). Después: cierre del MVP.

## Pendientes chicos
- Hay un artefacto visual en las capturas: una "E" recortada en el borde derecho, cerca del footer, y una muesca arriba al centro. Investigar en T12/T13.
- Hay carpetas `zs-icons-probe-*` sobrantes en %TEMP% (inofensivas).

- Sin probar en vivo (no se manda input real): grabación de teclas del HotkeyBox, arrastre de apps, Reindexar, "siguiente monitor", hotkeys de ventanas, Ctrl+V del portapapeles, AltGr/teclas muertas del expander.
