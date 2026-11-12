# ADR-0007 — Sistema de tema F# con fuente única

- Status: accepted (2026-11-12).
- Context: Fenix usa hoy un `ExtendedTheme` plano de quince campos, un único tema oscuro fijo y `Render.injectTheme`, que sobrescribe cualquier tema explícito en cada frame. Los controles mezclan tokens del tema con colores, radios y tamaños hardcodeados; el Diseñador y el IDE tienen paletas propias. La investigación de KDE Plasma 6 mostró dos ideas útiles: separar el tema del comportamiento y tener una fuente única de estilos; el resto de la arquitectura de Plasma (Global Themes, color schemes, KDecoration, portales y paquetes) es específica de un desktop environment y no aplica a un toolkit.
- Decision:
  - El tema es un valor F# inmutable, `Theme`, definido en `Fenix.Dsl` y compilado con la aplicación. `ExtendedTheme` queda como alias de compatibilidad.
  - Una sola fuente: tokens de color, tipografía, métricas, chrome y estilos por componente. No hay CSS, parser, selectores en strings, paquetes ni archivos de tema externos en esta etapa.
  - Los estados visuales son campos explícitos (`Normal`, `Hover`, `Pressed`, `Selected`, `Disabled`) dentro de estilos de componente tipados. No hay motor de cascada ni especificidad.
  - `Themes.dark`, `Themes.light`, `Themes.withAccent` y `Themes.withDensity` son funciones puras. `ThemeSettings` guarda `Variant`, `Accent` y `Density`; el tema resuelto no se persiste.
  - `Paint` y todos los controles leen el tema para color, tipografía, métricas y estados. No se agregan colores, radios ni tamaños visuales nuevos fuera del tema.
  - `Render.runWithTheme` obtiene el tema desde el modelo. `injectTheme` aplica la precedencia `explícito > heredado > default`; un tema explícito en un elemento no se pisa.
  - Un cambio de tema invalida layout cuando cambian tipografía o métricas, y repinta cuando cambian colores. El IDE guarda `ThemeSettings` en `studio.json` y ofrece la selección en Ajustes.
  - El Diseñador y `StudioCapture` reciben el tema activo; los tests siguen usando `ExtendedTheme.Default` como tema canónico oscuro.
  - Fuera de alcance por ahora: CSS, temas editables por el usuario, Global Themes, icon theme spec, decoraciones de ventana, portales y seguimiento automático del tema del sistema. Si se agrega un formato externo, será un loader de datos que produce el mismo `Theme`; el schema F# no cambia.
- Consequences:
  - Agregar un control o una parte visual nueva obliga a extender `Theme`; el compilador marca todos los temas que hay que actualizar. Es intencional.
  - No hay temas de usuario sin recompilar en esta etapa. El camino de extensión es serializar `ThemeSettings` primero y el `Theme` completo después.
  - Los controles dejan de depender de closures con el tema para el cambio en vivo; el árbol se reconstruye y el runtime propaga el tema activo.
  - La accesibilidad se puede auditar sobre pares token/fondo con `Fenix.Core.Contrast`; el tema debe incluir las variantes Light y Dark con contrastes verificados.
