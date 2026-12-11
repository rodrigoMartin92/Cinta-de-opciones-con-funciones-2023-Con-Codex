# Complemento de Revit: cinta y paneles WPF

Este proyecto es una base didáctica para un complemento de Revit 2023. Está compilado como biblioteca .NET Framework 4.8 y muestra una pestaña de cinta con comandos que abren dos paneles WPF acoplables.

## Estructura

| Carpeta | Responsabilidad |
| --- | --- |
| `_000_Cinta_De_Opciones` | Construcción de la pestaña, paneles y botones de la cinta. Carga iconos incrustados en la DLL. |
| `_001_Paneles_WPF_Acoplables` | GUID estables usados para identificar los paneles acoplables. |
| `_002_PanelWPF_1` | Vista WPF 1 y comando de cinta que la muestra u oculta. |
| `_003_PanelWPF_2` | Vista WPF 2 y comando de cinta que la muestra u oculta. |
| `_004_ExternalEvents` | Tipos de solicitud y receptor que ejecuta operaciones dentro del contexto de Revit. |
| `_005_Acciones_Revit` | Comandos de Revit y consultas del modelo, separados por responsabilidad. |

`App.cs` coordina el inicio y el apagado. `CintaDeOpciones_Revit.addin` registra tanto la aplicación como el comando externo de prueba. El `.csproj` enumera explícitamente los archivos porque este es un proyecto clásico de Visual Studio.

## Cómo inicia y termina

Al cargar el complemento, Revit llama `App.OnStartup`:

1. Crea un `RequestHandler` y un `ExternalEvent`.
2. Conecta ambos y crea una instancia de cada vista WPF.
3. Registra las dos vistas como paneles acoplables.
4. Construye la pestaña y sus botones de cinta.

Al cerrar Revit, `App.OnShutdown` libera el `ExternalEvent` y limpia las referencias estáticas. El registro visual de los paneles pertenece a Revit durante esa sesión; el complemento no necesita intentar eliminarlos manualmente.

## Qué significa registrar un panel

`UIControlledApplication.RegisterDockablePane(...)` es el método de la API de Revit que registra un panel. Recibe tres datos:

- Un `DockablePaneId`, construido desde un GUID único y estable.
- El título que Revit muestra en la pestaña del panel.
- Un objeto que implementa `IDockablePaneProvider`.

En este proyecto, el método auxiliar privado `App.RegisterPane` centraliza esa llamada. No crea ni muestra el panel por sí mismo. Así se distingue claramente del método de API `UIControlledApplication.RegisterDockablePane`.

Revit llama después a `SetupDockablePane(DockablePaneProviderData)` del proveedor. Allí la vista asigna el control WPF en `FrameworkElement` y define la ubicación inicial. Este método configura el panel; no lo registra.

Para mostrar u ocultar un panel, los comandos de cinta llaman `UIApplication.GetDockablePane(id)` y luego `Show()` o `Hide()`. El GUID usado aquí debe ser el mismo que se registró al iniciar. Por eso ambos GUID están centralizados en `DockablePaneIds.cs`.

La API de Revit describe este ciclo en [Dockable Dialog Panes](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API/files/Revit_API_Developers_Guide/Advanced_Topics/Revit_API_Revit_API_Developers_Guide_Advanced_Topics_Dockable_Dialog_Panes_html.html) y en la referencia de [`RegisterDockablePane`](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API-MainReference/files/html/3c913e04-4444-319e-04bb-61a4784b5d4d.htm).

## Cómo funciona Request y RequestHandler

Para una explicación paso a paso de `App.OnStartup`, la creación de las vistas WPF, `RegisterDockablePane`, el GUID estable de cada panel, la secuencia de `RequestId`/`ExternalEvent` y las alternativas más simples, consulta [la guía de arquitectura WPF y eventos externos](GUIA_ARQUITECTURA_WPF_Y_EVENTOS_EXTERNOS.md).

Un control WPF no debe consultar ni modificar directamente el modelo de Revit. El clic del usuario sucede en el hilo de la interfaz, fuera del contexto normal de ejecución de la API. Para cruzar esa frontera se usa el mecanismo de eventos externos de Revit:

```mermaid
sequenceDiagram
    actor Usuario
    participant WPF as Botón WPF
    participant Handler as RequestHandler
    participant Event as ExternalEvent
    participant Revit as API de Revit
    participant Action as Acción del modelo
    Usuario->>WPF: Hace clic
    WPF->>Handler: Enqueue(RequestId)
    Handler->>Handler: Guarda la solicitud en una cola
    Handler->>Event: Raise()
    Event-->>Revit: Revit acepta la solicitud cuando puede procesarla
    Revit->>Handler: Execute(UIApplication)
    Handler->>Handler: Extrae y despacha las solicitudes
    Handler->>Action: Ejecuta la operación con Document
    Action-->>Usuario: Devuelve el resultado (en esta demo, TaskDialog)
```

- `RequestId` enumera las operaciones que pueden solicitar los paneles. Es el mensaje “qué hay que hacer”, no el código que lo hace.
- `RequestHandler.Enqueue` guarda cada solicitud y llama `ExternalEvent.Raise()`.
- `ExternalEvent` es el aviso a Revit para que ejecute el handler cuando la API esté disponible.
- Revit invoca `RequestHandler.Execute(UIApplication)`. Ese método obtiene el documento activo y delega el trabajo.
- Las clases `Consulta...` contienen consultas del modelo. No dependen de controles WPF ni deciden cuándo se ejecutan.

La cola evita que una solicitud nueva sobrescriba una anterior si el usuario hace varios clics antes de que Revit procese el evento. El handler procesa la cola en orden. Revit puede responder que un evento ya está pendiente; esa ejecución encontrará también las solicitudes que se hayan agregado a la cola.

Autodesk explica este patrón en [External Events](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API/files/Revit_API_Developers_Guide/Advanced_Topics/Revit_API_Revit_API_Developers_Guide_Advanced_Topics_External_Events_html.html). En este ejemplo las operaciones solo leen datos. Cuando agregues una operación que cambie el modelo, coloca los cambios dentro de una `Transaction` creada y cerrada en `RequestHandler.Execute` (o en un método llamado desde allí).

## Cómo agregar una operación a un panel

1. Agrega un valor descriptivo a `RequestId`.
2. En el evento `Click` del XAML, encola `_requestHandler.Enqueue(RequestId.TuNuevaOperacion)`; si la acción necesita entradas, valida los campos y pasa valores simples en la solicitud.
3. Añade un `case` en `RequestHandler.ExecuteRequest`.
4. Mantén la operación concreta en una clase de acción bajo `_005_Acciones_Revit` o una carpeta funcional nueva.
5. Si modifica el documento, usa una `Transaction`; si solo lee, no abras una.

El control WPF se ocupa de la presentación. `RequestHandler` coordina el paso hacia Revit. La acción realiza el trabajo del modelo. Mantener esas responsabilidades separadas hace más fácil probar, explicar y ampliar cada parte.

El primer panel WPF ya usa ese flujo para sus botones. El XAML define el texto y conecta cada botón con un evento; el code-behind encola un `PendingRequest` (con solo `RequestId` para acciones simples, o con datos para la rejilla); `RequestHandler` recibe `UIApplication` dentro de `Execute` y llama a la clase que realiza la acción. Así los controles WPF no llaman a `Document` directamente.

| Texto del botón | Solicitud | Clase de trabajo |
| --- | --- | --- |
| Mostrar nombre del documento activo | `MostrarResumenDocumento` | `RequestHandler` |
| Listar categorías con instancias | `MostrarCategoriasConInstancias` | `ConsultaCategorias` |
| Ver tipo y valor de parámetros seleccionados | `MostrarAlmacenamientoSeleccion` | `ConsultaAlmacenamientoSeleccion` |
| Contar instancias por categoría | `MostrarResumenCategorias` | `ConsultaResumenCategorias` |
| Mostrar elementos de categorías cortables | `MostrarElementosCortables` | `ConsultaElementosCortables` |
| Buscar cajas envolventes que contienen (0, 0, 0) | `MostrarElementosEnOrigen` | `ConsultaElementosEnOrigen` |
| Mostrar diálogo de prueba | `MostrarDialogoDePrueba` | `FuncionDePrueba` |
| Crear rejilla modular | `CrearRejillaModular` | `CreadorRejillaModular` |

El panel usa un `ScrollViewer` para que todos los botones sigan accesibles si Revit acopla la vista en una columna angosta. Cada evento tiene un nombre descriptivo y solo encola una solicitud; el trabajo del modelo permanece fuera del code-behind.

`ActivacionFuncionesExternas` es el punto de entrada `IExternalCommand` del comando de prueba en Herramientas externas. Su `Execute` delega en una consulta y devuelve `Result.Succeeded` o `Result.Failed`. Las implementaciones viven en clases especializadas, no en una clase general llamada `FuncionesBasicas`. El manifiesto `.addin` registra el comando externo; los botones de la cinta se registran desde `RibbonBuilder`.

## Consultas y ejemplos migrados de RAPI 2

El panel **Consultas del modelo** de la cinta tiene estos comandos:

| Botón | Clase que ejecuta la consulta | Qué enseña |
| --- | --- | --- |
| Parámetros seleccionados | `ConsultaAlmacenamientoSeleccion` | Lee la selección de `UIDocument`, recorre `Element.Parameters` y usa el accessor que corresponde a `Parameter.StorageType`. |
| Resumen por categoría | `ConsultaResumenCategorias` | Usa `FilteredElementCollector`, descarta tipos con `WhereElementIsNotElementType` y agrupa instancias por `Category.Name`. |
| Elementos en el origen | `ConsultaElementosEnOrigen` | Aplica `BoundingBoxContainsPointFilter` en las coordenadas internas de Revit para encontrar cajas envolventes que contienen `(0,0,0)`. |

Los dos últimos patrones se adaptaron de `ObtenerTodosLosObjetos` y `ObtenerObjetosPuntoCero` en RAPI 2. El filtro del origen examina cajas envolventes: encontrar una caja que contenga el punto no demuestra que la geometría real del elemento lo toque. Es una consulta de diagnóstico y solo lee el modelo.

Cada botón apunta a una clase `IExternalCommand` pequeña. Esa clase recibe el contexto de Revit, delega en la consulta especializada y traduce excepciones al contrato `Result`/`message`. `RibbonBuilder` solo define el nombre visible, tooltip, clase y recurso de icono. Para agregar otro comando, crea la consulta, crea su clase comando y agrega el botón y el archivo al `.csproj` clásico.

El filtro `FiltroDeSeleccionDeCategoriaMultiple` se conserva en un archivo propio para reutilizarlo con `Selection.PickObjects`. Compara nombres de categorías; para herramientas que deban funcionar entre idiomas de Revit, conviene evolucionarlo para comparar identificadores de categoría (`BuiltInCategory`/`ElementId`) en vez de nombres traducidos.

## Eventos de Revit

Se quitó la suscripción anterior a `DocumentChanged`: estaba dentro de `ViewActivated`, así que podía agregarse repetidamente, y cada cambio del documento disparaba cuadros de diálogo y solicitudes de actualización aunque los paneles no mostraran todavía una lista de categorías. Cuando una función real necesite reaccionar a cambios, suscribe el evento una sola vez durante `OnStartup`, guarda el mismo delegado y quítalo en `OnShutdown`.

`DocumentChanged` es un evento de solo lectura. Es apropiado para observar cambios; no para modificar el documento dentro del callback. Para cambios disparados automáticamente por modificaciones del modelo, revisa el framework `IUpdater`; para botones WPF, usa `ExternalEvent`.

## Sistema estructural con contorno dibujado

En el Panel WPF 1, la casilla **Usar contorno dibujado con líneas** cambia cómo se arma el edificio:

1. Se seleccionan las rejillas, como siempre (rectas y paralelas a X/Y).
2. Después se seleccionan líneas rectas o arcos de modelo o de detalle que formen una sola figura cerrada, sin ramas ni cruces. También se pueden preseleccionar junto con las rejillas. Otras curvas, como splines o elipses, no se admiten.
3. Muros y suelos siguen ese contorno: un muro por lado y piso, con el eje sobre la línea (curvo si el lado es un arco), y un solo suelo por nivel con la forma del contorno. El tipo de muro puede ser básico o muro cortina. Con muro cortina, cada arco se divide en muros rectos de 1 m como máximo, con los extremos sobre el arco, para que el vidrio aparente la curva (constante `LargoTramoMuroCortinaMm`).
4. Hay columnas en las esquinas del contorno, donde cada eje de rejilla corta el contorno y en los cruces de rejillas que quedan dentro. Las columnas más cercanas que 50 mm se fusionan en una sola.
5. Las vigas recorren los ejes de rejilla solo por dentro del contorno, y también los lados del contorno, uniendo las columnas que quedan sobre cada lado. Sobre un arco, las vigas de borde también son curvas.

La geometría en planta se calcula en `GeometriaContorno.cs`, sin crear elementos. `CreadorSistemaEstructural` usa ese resultado para crear niveles, columnas, vigas, suelos, muros y cimientos. Sin la casilla, la herramienta conserva el comportamiento rectangular original.

## Construcción e instalación

El proyecto referencia las DLL de Revit desde `$(ProgramW6432)\Autodesk\Revit 2023`. En Visual Studio, compila la solución con la configuración `Debug` o `Release`. El post-build copia el `.addin` y la DLL a `$(RevitAddinsPath)` cuando esa carpeta ya existe. Por defecto, esa propiedad apunta a `%AppData%\Autodesk\Revit\Addins\2023`; se puede cambiar desde MSBuild. Para compilar sin copiar el complemento, usa `DeployToRevit=false`.

La acción **Clean** solo limpia archivos de compilación; no borra el complemento instalado. Los iconos se leen desde los recursos incrustados de la DLL, por lo que no dependen de rutas locales de Dropbox.

## Referencias de la API

- [External Events](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API/files/Revit_API_Developers_Guide/Advanced_Topics/Revit_API_Revit_API_Developers_Guide_Advanced_Topics_External_Events_html.html)
- [Dockable Dialog Panes](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API/files/Revit_API_Developers_Guide/Advanced_Topics/Revit_API_Revit_API_Developers_Guide_Advanced_Topics_Dockable_Dialog_Panes_html.html)
- [`UIControlledApplication.RegisterDockablePane`](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API-MainReference/files/html/3c913e04-4444-319e-04bb-61a4784b5d4d.htm)
- [`ControlledApplication.DocumentChanged`](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API-MainReference/files/html/f7acc5b4-a1b4-12ca-802b-0ee78942589e.htm)

La rejilla solicita un punto de origen en la vista de planta. Las separaciones se ingresan en milímetros; cada cantidad representa intervalos, por lo que cuatro módulos crean cinco líneas paralelas en esa dirección. Las líneas siguen los ejes globales X/Y del proyecto.
