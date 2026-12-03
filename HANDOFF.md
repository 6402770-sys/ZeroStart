# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados por el usuario. Prioridad extra: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario está ausente y delegó todo: NO preguntarle nada. Decidir y anotar en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Se puede probar el hook de Win en vivo, matando siempre el proceso al terminar.
- Flujo: /savvy-flow. El orquestador revisa; los workers savvy-* implementan, de a uno.

## Estado
- [x] T1 scaffold (commit "T1: scaffold"). Build y test en verde. En reposo: 7,6 MB de working set y 67 MB de private bytes.
- [x] T2 hook + tecla Win (commit "T2"). Verificado en vivo: toque de Win, Win+R, Alt+Space. 18 tests de input.
- [x] T4 motor de búsqueda, ranking, storage y settings (commit "T4"). 56 tests en verde; fuzzy de 2000 candidatos en 0,06 ms.
- [x] T6 calculadora (commit "T6"), 251 tests.
- En curso: T3 (UI del launcher, medium). Siguiente: revisar T3 (capturas en scratchpad/shots), registrar CalculatorProvider en DI (falta la implementación de IClipboardWriter en App), luego T5 (apps) y T7.

## Notas para T2
- `LauncherWindow.Toggle()` existe. Mostrar la ventana desde el hook requiere robar el foreground (restricciones de SetForegroundWindow): usar el truco de input sintético propio o `AllowSetForegroundWindow` + `SetForegroundWindow` desde el proceso que recibió el último input.
- Hoy el pipe "show" de una segunda instancia hace toggle (es temporal).
