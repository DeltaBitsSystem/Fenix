# Studio local: implementación y verificación

## Ejecutar

```bash
dotnet run --project src/Fenix.IDE
dotnet run --project src/Fenix.IDE -- --studio /ruta/App.fsproj
dotnet run --project src/Fenix.IDE -- commands
```

Sin argumento se reabre un proyecto reciente existente; sin recientes se muestra
un workspace vacío. No se escribe automáticamente una aplicación de demostración.
La selección de proyecto es un `.fsproj`, no una solución evaluada por MSBuild.

## Funciones implementadas

- Texto: los glifos se rasterizan al tamaño físico de la fuente y se alinean
  a píxeles del framebuffer después de las traslaciones, evitando un segundo
  suavizado por posiciones fraccionarias. Se conserva el antialiasing de FreeType;
  no se fuerza esta alineación sobre texto rotado o escalado por una transformación.
  La escala DPI se actualiza en cada frame aunque no cambie el tamaño en píxeles.
  FreeType usa hinting ligero para antialiasing en escala de grises. Cuando la
  superficie lo permite se prioriza sRGB, mezclando la cobertura en luz lineal
  para no debilitar los bordes de las fuentes pequeñas. Las capturas del canvas
  usan el mismo formato sRGB. No se igualan grosores ni se cambia la familia para
  compensar problemas del renderer.
- Shell nativo F#/WebGPU oscuro, Inter y JetBrains Mono, rail vectorial uniforme,
  menús que abren acciones filtradas, paleta buscable con archivos del proyecto,
  documentos, breadcrumbs, código/diseño/revisión e inspector contextual.
- Divisores interactivos para explorador, inspector, zona inferior y vista
  código/diseño. Disposición, fuente, configuración y proyecto de tests en
  `.fenix/studio.json`; tabs y documento activo en `.fenix/workspace.json`.
- Crear/abrir proyectos, recientes, archivos declarados en `.fsproj`, crear,
  renombrar, borrar con confirmación, guardar documento/todos y cierre dirty.
  No se cambia de proyecto ni se renombra/borra un buffer dirty sin guardarlo.
  El cierre nativo se cancela y muestra confirmación si hay cambios o procesos.
  Nuevo proyecto en la GUI crea una aplicación Fenix ejecutable con diseñador;
  `project.createDesktop` expone el mismo template y `project.create` conserva
  el template de consola para proyectos F# generales.
- Entrada: SDL publica una acción solo en KeyDown. KeyUp ya no repite Ctrl+V,
  borrados, movimiento de cursor ni atajos. Esto corrige el doble pegado y
  acciones duplicadas; se validó con una app de texto real (un pegado inserta
  una sola vez).
- Editor con selección, clipboard y undo/redo del control existente. Ctrl+Shift+Z
  ahora rehace; el atajo global ya no duplica el undo del editor enfocado.
- Buscar/reemplazar literal en documento; búsqueda de proyecto sobre los archivos
  F# declarados, incluyendo buffers abiertos; resultados navegables, máximo 1000.
  Ir a línea y un índice sintáctico de declaraciones locales, no FCS.
- Formato con Fantomas instalado localmente, sobre copia temporal; el resultado
  vuelve al buffer como una edición deshacible únicamente si la base sigue vigente.
  No instala herramientas. El error de herramienta ausente es visible.
- Cambios externos detectados al recuperar foco y comprobados de nuevo al guardar.
  Recargar requiere confirmación que explicita el descarte de buffers. Conservar
  no sobrescribe el disco ni elimina la protección de conflictos.
- Diseño: catálogo, jerarquía/selección, propiedades validadas, agregar/eliminar,
  duplicar/reordenar y undo/redo transaccionales. Los controles no exportables se
  identifican y no se pueden insertar desde la paleta. `project.addDesign` agrega
  JSON y vista generada al proyecto sin tocar `Program.fs`; el proyecto compila
  esa vista, pero no se reescribe el punto de entrada humano para mostrarla.
- Build/Run/Stop sobre proyecto real, Debug/Release, salida streaming acotada,
  cancelación del árbol, estados y exit codes. Se exige guardar antes de ejecutar.
  Diagnósticos MSBuild F# con archivo/línea/columna y navegación desde Problemas.
- Tests: runner declarado en proyecto o `Directory.Build.props` más cercano.
  Expecto siempre usa `dotnet run --project ... -- --summary`. Runner desconocido,
  resumen ausente y cero tests no son éxito. Configurar otro proyecto de tests
  desde Ajustes; no hace falta cambiar el proyecto editado.
- NuGet: búsqueda en feeds configurados, dependencias directas/transitivas,
  add/update con versión exacta y remove; confirmación con argv y directorio,
  advertencia de código de terceros, restore y build después de un cambio exitoso.
  Se delega la gestión central al SDK .NET, sin insertar versiones manualmente
  en `.fsproj`. Los errores y vulnerabilidades informados por el SDK son visibles.
- Git de solo lectura: estado, archivos navegables y diff contra HEAD en revisión
  con colores y scroll, limitado al directorio del proyecto abierto.
  No stage, commit, push ni descarte. El diff contra HEAD
  no incluye el contenido de archivos sin seguimiento; el estado sí los lista.

GUI y CLI comparten `ProjectSystem`, `DesignerWorkspace`, `ProcessRunner` y
`LocalTools`. Los comandos CLI nuevos son `project.addDesign`, `tests`,
`git.status`, `git.diff`, `packages.search`, `packages.list`, `packages.change`.
`packages.change` exige `approved:true`. En los comandos de proceso el envelope
`ok` indica ejecución del handler; hay que consultar `data.success` y
`data.exitCode` para conocer el resultado real de la herramienta.

## Handoff y auto-mejora

El diseño para dejar OpenChamber y trabajar Fenix desde Fenix, con worktrees por
tarea, herramientas controladas y candidata verificable, está en
[studio-agent-workspace.md](studio-agent-workspace.md). El modo elegido es
híbrido: worktree por defecto y edición rápida aprobada para cambios triviales.

El **Centro de tareas** (Tareas en el rail o `Ctrl+Shift+T`) implementa el
primer corte:

- worktree aislado o copia transaccional si el proyecto no es Git;
- tareas persistentes por workspace, con transcript, actividad, tokens, rondas y
  duración;
- herramientas reales `list/read (por rango)/search/git_status/diagnostics/
  semantic_diagnostics/symbol_info/find_references/rename_symbol (FCS)/
  apply/create/delete/move (worktree)/build/test (filtro)/format/diff/capture_ui`;
- diff y aplicación a main con confirmación, `git apply --check`, rollback de
  copias y reversión Git post-apply; sin commit/push;
- candidata opcional, captura `--capture-studio` y evidencia;
- diagnósticos de build con archivo/línea/columna/código y navegación;
- Goal Mode con presupuesto configurable (rondas, tokens, minutos y patches),
  timeout, checkpoints y parada ante validaciones idénticas repetidas; una tarea
  que agota presupuesto queda reanudable con su historial;
- CLI headless: `--task-run`, `--task-list`, `--task-diff`, `--task-validate`,
  `--task-apply`, `--task-revert`, `--task-discard`.

`FENIX_TASK_STORE` permite usar un almacén de tareas temporal en pruebas.

## Asistente DeepSeek

El panel **IA** usa la API oficial `https://api.deepseek.com` con el modelo
`deepseek-flash`, compatible con el proveedor OpenAI ya probado. La credencial se
pega en el campo enmascarado del panel y se guarda en el keyring del sistema
(`secret-tool` en Linux, DPAPI en Windows, Keychain en macOS). Nunca se escribe en
el proyecto, `.fenix`, logs ni en el transcript. Si existe una clave en el
keyring, tiene prioridad; `DEEPSEEK_API_KEY` se usa como alternativa y no se
persiste. El panel permite guardar, comprobar, probar la conexión y borrar la
credencial. `Probar conexión` consulta `GET /models` y muestra el código HTTP y
el mensaje de DeepSeek sin revelar la clave. La validación rechaza claves con
espacios, formato desconocido o más de un `sk-` (por ejemplo, un doble pegado).
Si una versión anterior guardó la misma clave repetida dos veces, Studio la
repara al leerla y guarda una sola copia. También existen `--ai-key-status`,
`--ai-test` (autenticación contra `/models`), `--ai-ping` (una respuesta mínima
del chat), `--ai-key-remove` y `--ai-import-key-file <archivo>` para diagnóstico.

Flujo seguro:

1. Guardar todos los buffers (el envío se bloquea si hay cambios sin guardar).
2. Pedir una mejora. El workspace se limita al repositorio que contiene el
   `.fsproj`; se excluyen `bin`, `obj`, `.git`, `node_modules`, paquetes, archivos
   generados y fuentes con posibles credenciales.
3. La IA puede listar y leer fuentes/proyectos autorizados, y proponer archivos o
   ediciones pequeñas. No tiene shell, escritura directa, red arbitraria ni acceso
   fuera del workspace.
4. Revisar el diff, aplicar o rechazar por archivo. La aplicación verifica que la
   base no cambió; `Deshacer` restaura solo si el archivo sigue igual. Un conflicto
   con trabajo humano se rechaza, no se sobrescribe.
5. Compilar, ejecutar y probar desde la toolbar. Un cambio aplicado no cuenta como
   validado hasta que las herramientas reales terminan correctamente.

Edición rápida: 24 rondas, 40 000 tokens de salida y 30 minutos; hasta 24
propuestas visibles. Las tareas usan un presupuesto configurable en Ajustes:
por defecto 60 rondas, 100 000 tokens, 60 minutos y 50 patches. Al agotarse, la
tarea queda reanudable con su historial. Sin imágenes, sin ejecución de comandos
y sin FCS. El razonamiento del modelo se desactiva para el bucle de herramientas.
Aplicar archivos nuevos o cambios de `.fsproj` requiere reabrir el proyecto para
que el explorador y la compilación los tomen. El consumo se factura a la cuenta de
DeepSeek; la interfaz muestra los tokens que reporta el proveedor.

## Atajos

Ctrl+N nuevo archivo; Ctrl+O abrir proyecto; Ctrl+P archivos/comandos;
Ctrl+Shift+P paleta; Ctrl+S guardar documento; Ctrl+Shift+S guardar todos;
Ctrl+W cerrar documento; Ctrl+Z deshacer; Ctrl+Shift+Z/Ctrl+Y rehacer;
Ctrl+F/Ctrl+H buscar/reemplazar; Ctrl+Shift+F buscar en proyecto;
Ctrl+Shift+E explorador; Ctrl+Shift+G cambios; Ctrl+Shift+T tareas;
Ctrl+G ir a línea (`:12`);
Ctrl+Shift+O declaraciones locales (`@nombre`); Alt+Left volver;
Alt+1 código, Alt+2 diseño, Alt+3 revisión; Ctrl+J panel inferior;
Ctrl+Shift+B build; F5 run; Shift+F5 stop; Ctrl+Alt+T tests;
Ctrl+Alt+F formato. Los diálogos bloquean los atajos globales.
Ctrl+N ahora crea un archivo, no un proyecto; nuevo proyecto queda en Archivo.
Ctrl+, abre ajustes. No se anuncian F12, Ctrl+\\ ni IntelliSense: no están implementados.

## Verificación reproducible

```bash
dotnet build Fenix.slnx
dotnet run --project tests/Fenix.Controls.Tests
dotnet run --project tests/Fenix.IDE.Tests
bash scripts/gates.sh
FENIX_GPU_SMOKE=1 bash scripts/gates.sh
```

`LocalStudioTests` incluye un recorrido real del controlador con proyecto
temporal: crear/abrir, editar/guardar, agregar diseño/control, guardar sin tocar
la lógica humana, compilar la vista generada y ejecutar con salida real.
Es integración del controlador con IO/procesos reales, **no automatización del
ratón ni prueba del foco nativo**. La suite IDE es secuencial porque `IdeRuntime`
mantiene un único proceso activo por instancia; los tests no deben cancelarse
unos a otros.

También se ejecutó el fixture `/tmp/opencode/fenix-studio-local-fixture` con
Expecto 11.1.0, un test real, migración a gestión central y actualización exacta
a 11.1.1 usando `packages.change`, restore/build exitosos y búsqueda real en
nuget.org. Se quitó después la referencia, con restore/build exitosos, y se
ejecutó el fixture en Release. Ningún paquete se instaló en Fenix para esta prueba.
`/tmp/opencode/fenix-studio-desktop-fixture` se creó con
`project.createDesktop`, compiló con exit code 0 y su aplicación nativa quedó
en el event loop hasta el timeout de 12 segundos. El log de esa aplicación no
contiene instrumentación de frames; no se confunde supervivencia con una
comprobación visual de la ventana.

Captura reproducible del árbol de UI real con WebGPU, sin HTML:

```bash
dotnet run --project src/Fenix.IDE -- --capture-studio /tmp/opencode/studio-code.ppm /ruta/App.fsproj code
dotnet run --project src/Fenix.IDE -- --capture-studio /tmp/opencode/studio-design.ppm /ruta/App.fsproj design
dotnet run --project src/Fenix.IDE -- --capture-studio /tmp/opencode/studio-review.ppm /ruta/App.fsproj review
dotnet run --project src/Fenix.IDE -- --capture-studio /tmp/opencode/studio-ai.ppm /ruta/App.fsproj assistant
magick /tmp/opencode/studio-code.ppm /tmp/opencode/studio-code.png
```

Estas son capturas GPU **offscreen**, no capturas de una ventana del escritorio.
El lanzamiento SDL nativo llegó al primer frame con AMD RX 5500 XT/Vulkan;
`timeout 12s dotnet run --project src/Fenix.IDE --no-build -- --studio <fixture>`
termina con 124 como smoke, no como cierre interactivo.

## Verificación nativa adicional (2026-11-06)

```bash
dotnet run --project src/Fenix.IDE -- --verify-studio /tmp/opencode/studio-native-nuevo --with-nuget
```

El directorio debe ser nuevo. El recorrido abre una ventana SDL/WebGPU real,
inyecta eventos `IWindow` por el router Elmish y comprueba edición, foco de
búsqueda, guardar, cierre dirty/cancelar, menús, formato, reemplazo, divisores,
inspector tipado, resize con snap/undo, clipboard de diseño, drag desde catálogo,
build/run/stop, instalación NuGet confirmada, Expecto y revisión Git local.
El fixture Git clona localmente HEAD; no modifica las fuentes del checkout.

Evidencia final: `/tmp/opencode/studio-native-08/report.json` y capturas `.ppm`
en ese directorio. El reporte contiene los pasos y salida de procesos reales.
Las capturas reproducen el draw stream presentado en la misma submission GPU:
no son HTML, pero tampoco capturas físicas del escritorio. Se inspeccionó la
captura de resize y se corrigieron solapes del inspector y botones sin ancho.
La ejecución `studio-native-07` agotó su timeout después de build; el rerun
`studio-native-08`, con comprobación inmediata de aceptación de Run, pasó.

El diseñador usa un artboard lógico 800×600, zoom 25–200%, grid/snap, ocho
handles, selección extendida Ctrl, movimiento de grupos y clipboard con IDs
frescos. Cada gesto aplica una transacción y rechaza una base divergente.
El movimiento es reordenación/reparentado en layout de flujo, no coordenadas
absolutas; resize cambia Width/Height, no posición libre.
Las pruebas incluyen mínimos/snap, clonación sin colisiones, selección,
undo atómico y rechazo de gestos sobre documentos modificados.

Gates finales pasados: formato, `dotnet build Fenix.slnx` (0 warnings/errores),
948 tests Expecto incluyendo GPU y engine, y smokes nativos. Logs:
`/tmp/opencode/fenix-studio-final-gates.log` y
`/tmp/opencode/fenix-studio-final-gpu-gates.log`. El recorrido nativo final
registró 41 pasos exitosos. La suite IA usa fakes, sin llamadas a proveedores.

## Límites y alcance pendiente

La validación nativa automatizada no equivale a una sesión manual diaria con
ratón/teclado físicos. No hay herramientas de control de escritorio disponibles
en esta sesión. El scroll prolongado, IME, gestos cancelados y combinaciones de
multiselección complejas requieren todavía aceptación manual; no se declaran
verificados por el recorrido automático.

El catálogo no tiene exportación para todos los controles; los no exportables
se deshabilitan con motivo. Guías de alineación entre controles y cobertura del
catálogo completo siguen en P3; no se presenta P3 entero como completado.
El botón Documentos y Ctrl+P permiten volver a archivos fuera del área de tabs.
Git no tiene vista de staging separada ni diff intralínea.
No se expone terminal, split de dos editores, FCS ni depuración.
No se verificó Windows/macOS, lectores de pantalla ni equivalencia Cmd completa.
El alta de diseño usa la ubicación local de Fenix.Controls: falta empaquetar un
template independiente para instalar Studio fuera del checkout.

Chat, agentes, DeepSeek, proveedores, credenciales, permisos, consumo y costes de
IA quedan explícitamente diferidos. No se solicitaron claves ni se invocaron
APIs de IA. Las etapas IA del plan aprobado permanecen sin marcar.
