# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados. Prioridad: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario delegó todo: NO preguntarle. Las decisiones van en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Se puede probar el hook de Win en vivo, matando siempre el proceso al terminar. Nunca ejecutar comandos de energía reales (usar `ZS_NOPOWER=1`).
- Flujo /savvy-flow: el orquestador revisa y los workers savvy-* implementan (máximo 2 en paralelo, sin compartir archivos).

## Hecho (commits)
T1 scaffold · T2 hook de Win · T3 UI · T4 motor de búsqueda · T5 apps reales, íconos e integración · T6 calculadora · T7 comandos, web y quicklinks · T8 indexador de archivos · arreglo del fuzzy (ver PLAN § Decisiones). 416 tests en verde, Release sin warnings.

## Próximo paso (en este orden)
1. T9 portapapeles (medium, en curso). 2. T10 ventanas (medium). 3. T11 snippets (careful, usa el hook de T2 y el PasteService de T9). 4. T12 settings (medium). 5. T13 arranque, onboarding, publish y README.

## Pendientes chicos
- Hay un artefacto visual en las capturas: una "E" recortada en el borde derecho, cerca del footer, y una muesca arriba al centro. Investigar en T12/T13.
- Con Ctrl+Enter en apps MSIX se ejecuta "Desinstalar" (Actions[1]). Reordenar las acciones para que Desinstalar no quede segunda.
- "Mover a categoría…" está como TODO en AppsProvider (va en T12).
- Hay carpetas `zs-icons-probe-*` sobrantes en %TEMP% (inofensivas).
