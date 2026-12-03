# HANDOFF

Leer esto primero. Se actualiza al cerrar cada tarea.

## Contexto
- Spec, plan, research y diseño aprobados por el usuario. Prioridad extra: mínimo CPU/RAM sin perder velocidad (SPEC §Presupuesto).
- El usuario está ausente y delegó todo: NO preguntarle nada. Decidir y anotar en `docs/PLAN.md` § Decisiones. Commit local por cada tarea aceptada (sin push). Se puede probar el hook de Win en vivo, matando siempre el proceso al terminar.
- Flujo: /savvy-flow. El orquestador revisa; los workers savvy-* implementan, de a uno.

## Estado
- [x] T1 scaffold (commit "T1: scaffold"). Build y test en verde. En reposo: 7,6 MB de working set y 67 MB de private bytes.
- Siguiente: T2 (hook y tecla Win, careful). Después T4 (motor de búsqueda, careful) y luego T3 (UI).

## Notas para T2
- `LauncherWindow.Toggle()` existe. Mostrar la ventana desde el hook requiere robar el foreground (restricciones de SetForegroundWindow): usar el truco de input sintético propio o `AllowSetForegroundWindow` + `SetForegroundWindow` desde el proceso que recibió el último input.
- Hoy el pipe "show" de una segunda instancia hace toggle (es temporal).
