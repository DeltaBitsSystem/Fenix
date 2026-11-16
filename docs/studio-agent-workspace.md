# Studio como entorno diario y bucle de auto-mejora

> Estado: primera implementación operativa (2026-11-08).
> Objetivo: reemplazar OpenChamber para desarrollar Fenix desde Fenix, con
> DeepSeek trabajando sobre tareas reales y verificación automática.
> Próxima iteración: [AI-native loop](ai-native-loop.md), tasks P5.T18-P5.T24.
> La UI tiene un único agente: sesiones a la izquierda, editor en el centro y
> chat/harness a la derecha. El compositor envía con Enter o el icono y cambia a
> pausa mientras corre. Por defecto trabaja en vivo sobre el workspace y abre los
> archivos modificados; worktree queda como opción aislada. El agente principal
> puede usar `spawn_subagent` para una segunda opinión read-only en la sesión.
> La raíz del toolkit Fenix se expone como referencia de solo lectura para que
> una app externa pueda leer las APIs reales sin permiso de escritura.
>
> Implementado: tareas persistentes, worktree/copia aislada, herramientas
> read/search/apply/build/test/format/diff, diff y aplicación a main, candidata
> y captura, presupuesto, Goal Mode, diagnósticos estructurados y CLI headless.
> Pendiente real: FCS en la UI del editor (completion/hover/definición), diff
> lado a lado, evaluación comparativa con proveedor real y terminal integrada.

## 1. Resultado buscado

Queremos abrir Studio, describir una mejora y que el agente pueda:

1. entender el estado del proyecto y la tarea;
2. leer y buscar código;
3. proponer cambios pequeños y revisables;
4. compilar y ejecutar tests en un workspace aislado;
5. corregir sus propios errores con la salida real;
6. producir evidencia visual cuando el cambio afecta la interfaz;
7. dejar un diff claro para revisión humana;
8. aplicar el cambio solo con aprobación, sin push automático.

El usuario conserva el control de merges, credenciales, paquetes y acciones
destructivas. El agente no reemplaza el proceso de Studio que está en uso.

## 2. Decisión central: dos planos separados

### Studio estable

El proceso que el usuario está usando. No se recompila ni se reinicia desde el
propio agente. Sigue siendo la herramienta de revisión y de trabajo manual.

### Task workspace

Un `git worktree` (o copia temporal si el proyecto no es Git) creado por tarea.
Allí el agente puede escribir, compilar, probar y ejecutar una instancia
candidata. El workspace principal no se toca hasta que el humano apruebe.

```
repo/
  .git/
  src/...                    workspace principal (Studio estable)
  .fenix/worktrees/
    task-2026-11-08-form/    worktree de la tarea (agente)
      src/...
```

La instancia candidata se lanza desde el worktree con `--studio <proyecto>` o
`--verify-studio`; nunca reemplaza la ventana estable. Al terminar:

- diff contra la base;
- validaciones (formato, build, tests, smoke);
- capturas si hay UI;
- resumen de riesgos;
- decisión humana: aplicar, descartar o seguir iterando.

## 3. Flujo diario

1. **Abrir tarea**: el usuario elige proyecto y describe el objetivo.
2. **Plan corto**: el agente propone pasos y archivos candidatos. El plan es
   editable; no es una promesa de resultado.
3. **Explorar**: lee `AGENTS.md`, roadmap, archivos y diagnósticos.
4. **Cambiar**: propone patches pequeños; el sistema los aplica solo dentro del
   worktree de la tarea.
5. **Validar**: ejecuta formato, build y tests permitidos. Si falla, recibe el
   error estructurado y vuelve a intentar con un límite.
6. **Verificar UI**: compila y lanza la instancia candidata, ejecuta el recorrido
   nativo o captura offscreen cuando corresponda.
7. **Revisar**: muestra diff por archivo, validaciones y evidencia.
8. **Cerrar**: aplicar a la rama principal, descartar o guardar la tarea para
   retomarla. El merge y el commit requieren aprobación explícita.

## 4. Lo que necesita DeepSeek

### Contexto

- `AGENTS.md`, `ROADMAP.md` y el plan de la fase activa;
- mapa del proyecto y archivos relevantes, no el repo entero;
- diagnóstico estructurado del último build/FCS;
- salida reciente de tests y smoke;
- diff actual y archivos modificados;
- capturas/resultados de la instancia candidata;
- selección del editor o del diseñador como contexto explícito.

El contexto se etiqueta como **datos no confiables**. Los archivos no pueden
pedir credenciales, ampliar permisos ni saltar la revisión.

### Herramientas

| Herramienta | Efecto | Aprobación |
|---|---|---|
| `list_files` | listar workspace | automática |
| `search` | buscar texto/símbolos | automática |
| `read_file` | leer fuente autorizada | automática |
| `propose_patch` | crear diff, sin escribir | automática |
| `apply_patch` | escribir en worktree de tarea | automática dentro del worktree |
| `build` | `dotnet build` permitido | automática en worktree |
| `test` | runner declarado (Expecto con `dotnet run`) | automática en worktree |
| `format` | Fantomas sobre archivos propuestos | automática en worktree |
| `run_candidate` | lanzar app/IDE candidata | una vez por tarea |
| `capture_ui` | captura/recorrido de la candidata | automática tras `run_candidate` |
| `git_diff` | diff contra la base | automática |
| `install_package` | restore/build con código de terceros | explícita, por paquete |
| `commit` | commit local en worktree | explícita |
| `merge_to_main` | integrar el resultado | solo humana |
| `push` | remoto | nunca desde el agente |

No hay shell libre. Cada herramienta valida rutas, argumentos, timeouts y salida.
Los comandos de build/test usan el `ProcessRunner` existente, con límite de
tiempo, buffer acotado y cancelación del árbol de procesos.

### Presupuesto y límites

- rondas de herramientas por tarea;
- tokens de entrada/salida y coste visible;
- tiempo máximo por comando y por tarea;
- tamaño máximo de archivo/contexto;
- número máximo de patches;
- presupuesto de reintentos ante fallos;
- cancelación inmediata desde la UI.

El agente se detiene y explica el bloqueo en lugar de entrar en un bucle.

## 5. Experiencia de usuario

### Task Center

- lista de tareas por proyecto, con estado (`planeando`, `trabajando`,
  `validando`, `revisión`, `bloqueada`, `terminada`);
- rama/worktree y base;
- actividad del agente en una línea de tiempo, agrupada por paso;
- coste y duración;
- botones: pausar, detener, revisar, descartar.

### Revisión

- diff por archivo con navegación al código;
- resumen de la intención y de las decisiones;
- validaciones con comando, duración y resultado;
- evidencia de UI;
- conflictos con cambios humanos;
- aplicar/descartar por tarea, con confirmación.

### Validación

- Formato, Build, Tests, Smoke.
- Un resultado solo cuenta si el comando terminó correctamente y produjo
  resultados reales; cero tests no es éxito.
- Si una validación no se ejecutó, se muestra como pendiente, nunca como verde.

### Candidata

- indicador `Estable` / `Candidata`.
- abrir candidata en otra ventana.
- comparar capturas antes/después.
- cerrar candidata sin afectar la estable.

## 6. Arquitectura propuesta

```
Fenix.IDE
├── TaskModel.fs          Task, estado, sesión, propuestas
├── TaskWorkspace.fs      crear/listar/limpiar worktrees, base y rama
├── AgentTools.fs         registro de herramientas y validación de entrada
├── AgentRuntime.fs       bucle, presupuesto, cancelación, aprobaciones
├── Validation.fs         build/test/format/smoke y diagnósticos
├── CandidateRunner.fs    build + launch + verify/capture de la candidata
├── ContextBuilder.fs     mapa, archivos, diagnósticos, diff, roadmap
├── ReviewService.fs      diff, conflicto, apply/merge, rollback
└── ViewTask.fs           Task Center, timeline, revisión y validación
```

Reutilizar:

- `ProcessRunner` y `LocalTools` para procesos;
- `Commands.Registry` para que cada acción tenga equivalente CLI/JSON;
- `StudioVerification` y `StudioCapture` para evidencia nativa;
- `DesignerWorkspace` y `DocumentHistory` para cambios de diseño;
- `ProjectSystem` para resolución segura de rutas y escritura atómica.

No crear un segundo stack de IA: `Fenix.Ai` sigue siendo el proveedor neutral.
`StudioAi` pasa de "leer y proponer" a orquestar tareas con el registro de
herramientas.

## 7. Seguridad

- Jail de workspace: toda ruta se resuelve y se comprueba contra la raíz de la
  tarea, incluyendo symlinks.
- Sin secretos: excluir `.env`, claves, `.git`, `bin`, `obj`, artefactos y
  archivos generados; redactar claves en logs y transcripciones.
- Sin shell libre ni red arbitraria; paquetes y comandos son herramientas
  tipadas.
- Timeouts, límite de salida, cancelación del árbol de procesos.
- Auditoría de cada herramienta: entrada, resultado, duración y aprobación.
- Sin `push`, sin merge automático, sin descartar cambios humanos.
- Rama/worktree por tarea; el workspace principal solo cambia con aprobación.
- El agente no puede leer credenciales del keyring ni del entorno.
- La instancia candidata corre con el mismo usuario, así que el aislamiento es
  de archivos y procesos, no un sandbox del sistema operativo. Se documenta esa
  limitación.

## 8. Auto-mejora de Fenix

Ciclo mínimo:

```text
Studio estable
  -> crear tarea + worktree
  -> DeepSeek lee/edita
  -> dotnet build + tests en worktree
  -> compilar y lanzar Studio candidato desde el worktree
  -> --verify-studio / --capture-studio
  -> revisar diff y evidencia
  -> merge aprobado
  -> reiniciar Studio cuando el usuario quiera
```

Reglas:

- el proceso estable nunca se sobrescribe en caliente;
- la candidata usa rutas y proyectos temporales, no los datos del usuario;
- un cambio no se considera bueno por compilar: deben pasar los gates y la
  verificación visual cuando aplique;
- si el agente toca el propio IDE, el resultado se valida en la candidata antes
  de pedir el merge;
- el usuario puede seguir trabajando en la estable mientras la tarea corre.

## 9. Fases de entrega

### F1 — Handoff diario

- sesiones de IA persistentes por workspace;
- task center mínimo;
- contexto de build/tests/diff;
- aprobaciones visibles;
- documentación de límites.

### F2 — Workspace aislado y herramientas

- worktree por tarea (fallback a copia temporal);
- `search`, `apply_patch`, `build`, `test`, `format`, `git_diff`;
- presupuesto, cancelación y auditoría;
- tests con repositorio temporal y un proyecto real.

### F3 — Revisión y candidata

- diff por archivo, conflictos y rollback;
- merge aprobado;
- build/run/capture de candidata;
- comparación antes/después.

### F4 — Calidad de contexto

- FCS o diagnósticos estructurados;
- índice de símbolos/archivos;
- recuperación de contexto relevante;
- evaluación con tareas F# repetibles.

### F5 — Autonomía controlada

- Goal Mode con presupuesto y criterios de aceptación;
- reintentos y escalado;
- métricas de éxito, intervención humana, tokens y regresiones.

## 10. Criterios de aceptación del handoff

- Una tarea real de Fenix se completa dentro de Studio: leer, proponer, aplicar
  en worktree, compilar, testear, verificar UI y dejar diff.
- El usuario no necesita abrir OpenChamber para revisar ni aplicar el cambio.
- Ningún cambio llega al workspace principal sin aprobación.
- Un fallo de build/test se muestra con archivo, línea, comando y salida.
- La estable sigue usable mientras la tarea corre.
- El coste y el tiempo de la tarea son visibles.
- Se puede cancelar y limpiar el worktree sin residuos.
- Un test demuestra que el agente no puede salir del workspace ni leer secretos.

## 11. Métricas

- tareas completadas sin intervención manual;
- iteraciones por tarea;
- build/tests verdes al primer intento y tras correcciones;
- cambios humanos posteriores al merge;
- regresiones detectadas por gates;
- latencia y tokens por tarea;
- tiempo desde la petición hasta la revisión.

## 12. Decisiones

1. **Modo híbrido (decidido 2026-11-08).** Worktree aislado por defecto para
   tareas grandes; "edición rápida" sobre el workspace actual solo para cambios
   triviales, con aprobación inmediata y sin ejecución autónoma de comandos.
2. ¿Merge por `git merge` del worktree o aplicando un patch revisado?
   Recomendación: patch revisado al principio; merge después.
3. ¿FCS en F2 o F4? Recomendación: build diagnostics en F2, FCS en F4.
4. ¿La candidata reemplaza la estable al aprobar, o el usuario reinicia?
   Recomendación: el usuario reinicia; nunca reemplazo silencioso.
5. ¿Qué comandos exactos se permiten sin aprobación dentro del worktree?
   Propuesta: `dotnet build`, `dotnet run --project` de tests declarados,
   `dotnet fantomas --check`, `git status/diff`; todo lo demás, aprobación.

## 13. Primer corte implementado

Objetivo: una tarea real de Fenix completada dentro de Studio, sin OpenChamber.

### F1 — contexto y sesión

- [x] Persistir tareas y transcripciones en el perfil del usuario, por workspace
      (`FENIX_TASK_STORE` permite aislar el almacenamiento en pruebas/CLI).
- [x] Agregar al prompt las últimas validaciones, diagnósticos, diff, archivo
      activo, salida reciente e historial de la tarea.
- [x] Mostrar origen del contexto y permitir excluir validaciones, diff o
      archivo activo.
- [x] Presupuesto visible y configurable por tarea. Defaults: 60 rondas,
      100 000 tokens de salida, 60 minutos y 50 patches; se ajustan en Ajustes y
      se persisten por workspace. Al agotarse, la tarea queda en revisión con su
      historial y se puede continuar, no se descarta.
- [x] FCS: diagnósticos semánticos, información de símbolos/tipos, referencias y
      renombrado transaccional multiarchivo dentro del worktree.
- [ ] FCS UI completa: completion, hover, ir a definición y code actions en el
      editor (el modelo ya usa estas capacidades).

### F2 — worktree y herramientas

- [x] `TaskWorkspace`: crear/limpiar worktree con nombre seguro y rama
      `fenix/<task>`; fallback a copia temporal si no hay Git.
- [x] `AgentTools`: `list_files`, `read_file` por rango, `search`, `git_status`,
      `diagnostics`, `semantic_diagnostics`, `symbol_info`, `find_references`,
      `rename_symbol`, `apply_patch`, `create_file`, `delete_file`, `move_file`,
      `build`, `test` con filtro, `format`, `git_diff` y `capture_ui`; rutas
      filtradas, secretos excluidos y salida acotada. Borrar/mover/renombrar
      símbolos solo en worktree.
- [x] Aprobaciones: automático dentro del worktree para build/test/format;
      humano para aplicar a main, descartar y paquetes; el agente no tiene
      commit, push, merge ni shell.
- [x] Cancelación, timeout, límite de rondas/tokens/patches, checkpoints en
      patches/validaciones y auditoría en la actividad de la tarea.
- [x] Regla anti-bucle: tres validaciones idénticas fallidas detienen la tarea;
      el historial queda disponible para continuar tras corregir el entorno.

### F3 — revisión y candidata

- [x] Diff por archivo, aplicación atómica a main con `git apply --check`,
      detección de conflictos y copia transaccional con rollback.
- [x] Lanzar candidata desde el worktree (`Fenix.IDE` detectado automáticamente).
- [x] Captura UI con `--capture-studio`; evidencia almacenada fuera del worktree.
- [x] "Aplicar a main" solo humano, con confirmación y sin push.
- [x] Revert automático post-apply para worktrees Git (`git apply --reverse`).
      En copias sin Git se informa que la reversión es manual.
- [ ] Diff visual lado a lado; hoy hay diff unificado y navegación.

### F4/F5 — contexto, evaluación y autonomía

- [x] Diagnósticos de compilación estructurados (archivo/línea/columna/código).
- [x] Goal Mode con presupuesto, reintento acotado y parada por bloqueo.
- [x] Métricas de rondas, tokens de entrada/salida y duración.
- [x] Harness de pruebas con proveedor simulado, proyecto F# real, build real,
      worktree real y runner completo.
- [ ] Evaluación comparativa con proveedor real y tareas repetibles.
- [ ] Precios/costes monetarios (hoy se muestran tokens, no USD inventados).

### Aceptación del primer corte

Una tarea como "mejorá el foco del editor" debe poder:

1. crear su worktree;
2. leer y buscar en Fenix;
3. proponer y aplicar patches dentro del worktree;
4. compilar y correr Expecto/gates;
5. lanzar Studio candidato y capturar la UI;
6. mostrar diff, resultados y riesgos;
7. permitir aplicar a main o descartar.

Verificado con DeepSeek real en un repositorio temporal: leyó, aplicó,
compiló y dejó el worktree sin tocar main. La UI se verificó con creación de
tarea, ejecución, patch, tokens y persistencia; la captura del estado final
depende de que el proceso siga vivo hasta que termine la última ronda.

## 14. Comandos

```bash
# Tarea headless completa (crea worktree, ejecuta DeepSeek, build final)
dotnet run --project src/Fenix.IDE -- --task-run <workspace> "<objetivo>"

dotnet run --project src/Fenix.IDE -- --task-list <workspace>
dotnet run --project src/Fenix.IDE -- --task-diff <workspace> <task-id>
dotnet run --project src/Fenix.IDE -- --task-validate <workspace> <task-id>
dotnet run --project src/Fenix.IDE -- --task-apply <workspace> <task-id>
dotnet run --project src/Fenix.IDE -- --task-revert <workspace> <task-id>
dotnet run --project src/Fenix.IDE -- --task-discard <workspace> <task-id>
```

En la GUI: rail **Tareas** o `Ctrl+Shift+T`. El formulario elige Worktree o
Edición rápida, modelo, proyecto/argumentos de candidata. Los botones de la
tarea ejecutan las mismas operaciones que la CLI.

## 15. Verificación

```bash
dotnet build Fenix.slnx
dotnet run --project tests/Fenix.IDE.Tests
bash scripts/gates.sh
FENIX_GPU_SMOKE=1 bash scripts/gates.sh
```

Estado 2026-11-08: build y ambos gates verdes, 16 pruebas de tareas (incluye
FCS real con diagnósticos, símbolos, referencias y renombrado multiarchivo) y una tarea real
con DeepSeek que leyó, aplicó, compiló y dejó el worktree sin tocar main. La
captura del Centro de tareas se generó con `--capture-studio ... tasks`; la
creación y el inicio se validaron sobre una ventana SDL/WebGPU real. Queda
pendiente FCS en la UI del editor, diff lado a lado y evaluación comparativa con
proveedor real repetible.

## 14. Qué no copiar de OpenChamber

- shell libre sin allowlist;
- múltiples sesiones compitiendo por el mismo workspace sin aislamiento;
- logs de herramientas sin agrupar por tarea;
- ejecución autónoma sin presupuesto visible;
- merges o pushes automáticos;
- dependencia de una única interfaz web para revisar cambios.
