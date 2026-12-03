# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados. Prioridad: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario delegó todo: NO preguntarle. Las decisiones van en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Se puede probar el hook de Win en vivo, matando siempre el proceso al terminar. Nunca ejecutar comandos de energía reales (usar `ZS_NOPOWER=1`).
- Flujo /savvy-flow: el orquestador revisa y los workers savvy-* implementan (máximo 2 en paralelo, sin compartir archivos).

## Hecho (commits)
T1 scaffold · T2 hook de Win · T3 UI · T4 motor de búsqueda · T5 apps reales, íconos e integración · T6 calculadora · T7 comandos, web y quicklinks · T8 indexador de archivos. 412 tests en verde, Release sin warnings.

## Próximo paso (en este orden)
1. **Arreglo del fuzzy (lo hace el orquestador, es chico).** Problema: "code" matchea "Copias de seguridad" y "Configuración del sistema" con 0,84, porque saltar a un inicio de palabra puntúa igual que la contigüidad. Plan para `src/ZeroStart.Core/Search/FuzzyMatcher.cs`:
   - (a) DP con estados separados de chunk de longitud 1 y de longitud ≥2 (D1/Dk, M1/Mk). Saltar a un chunk nuevo después de un chunk de ≥2 caracteres resta 2.0; saltar después de un chunk de 1 no penaliza, así las iniciales "vsc" siguen dando ≥0,8.
   - (b) Si la query aparece contigua desde un inicio de palabra (no en la posición 0), score = 0,885 + 0,01·ratio.
   - (c) En `Core/Apps/AppsProvider.cs`, si el mejor score es ≥0,85, descartar los resultados con score < mejor − 0,2.
   - Agregar tests: "code" con VS Code ≥0,88 y con "Copias de seguridad de Windows" <0,7; mantener los tests de "vsc".
2. T9 portapapeles (medium). 3. T10 ventanas (medium). 4. T11 snippets (careful, usa el hook de T2 y el PasteService de T9). 5. T12 settings (medium). 6. T13 arranque, onboarding, publish y README.

## Pendientes chicos
- Hay un artefacto visual en las capturas: una "E" recortada en el borde derecho, cerca del footer, y una muesca arriba al centro. Investigar en T12/T13.
- Con Ctrl+Enter en apps MSIX se ejecuta "Desinstalar" (Actions[1]). Reordenar las acciones para que Desinstalar no quede segunda.
- "Mover a categoría…" está como TODO en AppsProvider (va en T12).
- Hay carpetas `zs-icons-probe-*` sobrantes en %TEMP% (inofensivas).
