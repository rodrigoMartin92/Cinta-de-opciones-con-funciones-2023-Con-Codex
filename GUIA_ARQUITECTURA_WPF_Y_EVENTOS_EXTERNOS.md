# Guía de WPF acoplable y ExternalEvent en este complemento

Esta guía sigue las clases que existen en este proyecto. La idea es entender qué responsabilidad tiene cada una y por qué Revit necesita este flujo cuando un panel WPF permanece abierto.

## La idea principal

Hay dos contextos que colaboran:

1. **La interfaz WPF** muestra controles y recibe clics. Un panel acoplable puede permanecer abierto mientras el usuario trabaja en Revit.
2. **La API de Revit** permite consultar y modificar el modelo solo cuando Revit entrega un contexto válido, por ejemplo durante `IExternalCommand.Execute` o `IExternalEventHandler.Execute`.

Un evento `Click` de WPF no es, por sí solo, un punto de entrada autorizado a la API del modelo. Por eso el clic comunica qué quiere hacer y `ExternalEvent` le pide a Revit que ejecute la operación cuando pueda.

```mermaid
sequenceDiagram
    participant Revit
    participant App as App.OnStartup
    participant View as PanelUnoView (WPF)
    participant Queue as RequestHandler / cola
    participant Event as ExternalEvent
    participant Action as Consulta especializada
    Revit->>App: Carga el complemento
    App->>Queue: new RequestHandler()
    App->>Event: ExternalEvent.Create(handler)
    App->>View: new PanelUnoView(handler)
    App->>Revit: RegisterDockablePane(id, título, provider)
    Revit->>View: SetupDockablePane(data)
    Revit->>View: Aloja FrameworkElement
    View->>Queue: Enqueue(PendingRequest)
    Queue->>Queue: Guarda la acción y sus datos simples
    Queue->>Event: Raise()
    Event-->>Revit: Solicita un ciclo disponible
    Revit->>Queue: Execute(UIApplication)
    Queue->>Action: Ejecuta el caso correspondiente
    Action-->>Revit: Consulta o modifica el modelo
```

## 1. ¿Qué ocurre al iniciar el complemento?

Revit lee `CintaDeOpciones_Revit.addin`, que registra `App` como una aplicación externa. Cuando inicia la interfaz de Revit, llama `App.OnStartup(UIControlledApplication)`.

En [App.cs](CintaDeOpciones_Revit/App.cs) se preparan los objetos que deben vivir mientras Revit usa el complemento:

1. `new RequestHandler()` crea el despachador de acciones.
2. `ExternalEvent.Create(_requestHandler)` registra con Revit el mecanismo que luego invocará `RequestHandler.Execute`.
3. `AttachExternalEvent` conecta el objeto `ExternalEvent` con el handler para que este pueda llamar a `Raise()`.
4. `new PanelUnoView(_requestHandler)` y `new PanelDosView(_requestHandler)` crean las vistas WPF y les entregan el mismo handler.
5. `RegisterPane(...)` registra cada vista como panel acoplable.
6. `RibbonBuilder.CreateRibbon(...)` crea los botones de la cinta.

`App` guarda las vistas, el handler y el evento en campos. Así las instancias siguen disponibles después de que `OnStartup` termina. Si se crearan como variables locales y no quedara ninguna referencia que las conservara, su ciclo de vida sería difícil de controlar.

## 2. ¿Cómo se crea una vista WPF?

El primer panel está hecho con dos archivos relacionados:

- `PanelUnoView.xaml` describe controles, texto, disposición y nombres de eventos.
- `PanelUnoView.xaml.cs` contiene la clase parcial, el constructor y los métodos que atienden los clics.

El atributo `x:Class` del XAML y el namespace/nombre de la clase C# deben coincidir. Visual Studio/MSBuild genera la otra parte de la clase; `InitializeComponent()` carga el XAML y crea sus controles.

La vista deriva de `Page` y también implementa `IDockablePaneProvider`. Autodesk recomienda que el proveedor del panel acoplable sea la vista WPF (por ejemplo, una clase derivada de `Page`). En este proyecto se usa una sola instancia para ambas responsabilidades:

- Como `Page`, contiene la interfaz.
- Como `IDockablePaneProvider`, le explica a Revit qué interfaz alojar y dónde colocarla inicialmente.

No se crea otro `Page` dentro de `SetupDockablePane`; se entrega la instancia existente con `data.FrameworkElement = this`.

## 3. ¿Qué es un Dockable Pane?

Un `DockablePane` es un contenedor que Revit administra. El usuario puede acoplarlo al borde de la ventana, moverlo, dejarlo flotante o agruparlo en una pestaña junto a otras ventanas. El panel de este ejemplo inicia en una pestaña detrás del Project Browser.

`RegisterDockablePane` registra el panel una vez durante el inicio. Recibe:

- Un `DockablePaneId` que identifica cuál panel se registra.
- Un título que Revit muestra en la ventana.
- Un proveedor `IDockablePaneProvider` que configura el contenido.

Después, un comando de cinta usa `UIApplication.GetDockablePane(id)` para recuperar ese mismo panel y llama a `Show()` o `Hide()`. **Registrar, configurar y mostrar son pasos diferentes**:

- `RegisterDockablePane`: da de alta el panel en Revit.
- `SetupDockablePane`: Revit consulta su contenido y estado inicial.
- `GetDockablePane` + `Show`/`Hide`: accede al panel ya registrado y cambia su visibilidad.

`InitialState` es la posición inicial sugerida al crear/configurar la interfaz. Revit también puede recordar la ubicación de un panel ya usado. Cambiar `TabBehind` no equivale a registrar otro panel.

## 4. ¿Qué significa ese `new Guid("...")`?

`Guid` es un identificador de 128 bits que normalmente se escribe en cinco grupos hexadecimales, por ejemplo `6f6fe7f8-1f07-4189-8692-7064b5020450`. La cadena no describe el panel ni contiene su título: solo es una identidad única. `new Guid("...")` convierte el texto en el valor `Guid` que espera .NET.

En [DockablePaneIds.cs](CintaDeOpciones_Revit/_001_Paneles_WPF_Acoplables/DockablePaneIds.cs), `PanelUno` guarda esa identidad y `App` la envuelve en `new DockablePaneId(guid)`. El botón para mostrar el panel utiliza el mismo valor. Si se cambia en un lugar, hay que actualizar su definición central; aquí se evita duplicar el GUID escribiéndolo en cada clase.

**El GUID debe ser único y estable.** Para crear un panel nuevo, genera un GUID una sola vez (por ejemplo, con `Guid.NewGuid()` en una utilidad o el generador de Visual Studio), copia el resultado como literal en el código y consérvalo en las siguientes ejecuciones. No llames `Guid.NewGuid()` cada vez que inicia Revit: el complemento registraría un identificador distinto y los comandos que buscan el panel anterior ya no lo encontrarían. También puede dejar de coincidir con el panel que Revit reconoce para guardar su estado.

El GUID del panel no es lo mismo que `ClientId` en el archivo `.addin`: uno identifica una ventana acoplable; el otro identifica la entrada del complemento. Tampoco es el nombre de clase, el título que ve el usuario ni el identificador de un botón.

## 5. ¿Qué es `RequestId` y qué hace `RequestHandler`?

`RequestId` es un `enum`: una lista cerrada de nombres para las acciones que puede solicitar la interfaz. Por ejemplo, `MostrarResumenCategorias` representa la intención; no contiene el código de esa consulta.

En el evento del botón, `PanelUnoView` llama algo como:

```csharp
_requestHandler.Enqueue(RequestId.MostrarResumenCategorias);
```

El code-behind de WPF no obtiene `Document` ni recorre elementos. `Enqueue` guarda una instancia de `PendingRequest` en una `Queue<PendingRequest>` y llama `ExternalEvent.Raise()`. Revit procesa el aviso en un ciclo disponible e invoca `RequestHandler.Execute(UIApplication)`.

`Execute` extrae las solicitudes encoladas, comprueba que haya un documento activo y llama `ExecuteRequest`. El `switch` de `ExecuteRequest` relaciona cada identificador con su clase especializada, por ejemplo `ConsultaResumenCategorias` o `ConsultaAlmacenamientoSeleccion`.

`RequestId` nombra la acción; `PendingRequest`, definido junto a él en `Request.cs`, es el paquete que viaja por la cola. Para acciones simples solo contiene el identificador. Para la rejilla modular lleva separación y cantidad de módulos en X/Y. WPF valida los números y los copia al paquete; `RequestHandler` lo extrae y se lo pasa a `CreadorRejillaModular`, que convierte unidades y llama a la API de Revit.

Este patrón permite pasar parámetros sin que la vista WPF manipule el modelo. Transporta valores simples o `ElementId` y vuelve a obtener los elementos dentro del contexto de Revit; evita guardar controles WPF o referencias de elementos que pueden dejar de ser válidas.

La cola conserva clics consecutivos si se producen antes de que el handler los procese. El `lock` protege el acceso a la cola. `Raise()` avisa a Revit; no ejecuta el código en el mismo instante ni devuelve el resultado de la consulta al botón. Si se necesita mostrar un resultado dentro del panel, el handler debe devolver datos a la vista mediante un mecanismo de actualización de UI apropiado.

## 6. ¿Cuándo hace falta una transacción?

Las consultas actuales son de lectura: enumerar categorías, leer parámetros o buscar cajas envolventes no requiere abrir una `Transaction`.

Para crear, cambiar o borrar elementos del documento, la acción debe ejecutarse dentro de una `Transaction` iniciada desde el contexto de Revit, normalmente dentro del caso correspondiente que atiende `RequestHandler.Execute`. Debe confirmarse con `Commit()` si termina correctamente; ante un error se debe permitir el rollback o gestionarlo explícitamente. No se debe modificar el modelo desde el clic WPF ni dentro de un callback de solo lectura como `DocumentChanged`.

## 7. ¿Se puede hacer más simple?

Depende de si necesitas una ventana persistente:

| Necesidad | Camino sencillo | ¿Hace falta `ExternalEvent`? |
| --- | --- | --- |
| Un comando de cinta que consulta o modifica el modelo y termina | Un `IExternalCommand.Execute` que llama directamente a una clase de acción | No; Revit ya invocó el comando dentro de su contexto. |
| Mostrar una pregunta o mensaje sencillo | `TaskDialog` desde el comando | No. |
| Una ventana WPF modal de una sola operación | Abrirla desde un comando y usar sus datos una vez que se cierra | No para trabajar después de que se cierra; no ejecutes acciones de modelo desde los eventos de una ventana que permanezca abierta. |
| Un panel WPF que queda abierto mientras el usuario vuelve al modelo | `DockablePane` + `ExternalEvent` | Sí, cuando los controles del panel necesitan llamar a la API de Revit. |

Para las funciones que van a vivir como botones normales de la cinta, el `IExternalCommand` directo es más corto que enviar un `RequestId` desde WPF. Para botones dentro de un panel acoplable, el flujo que tienes es el patrón apropiado.

## 8. ¿Está optimizado o se puede ordenar mejor?

Para este complemento pequeño, un `ExternalEvent` y un `RequestHandler` compartidos por los dos paneles es razonable. No hace falta crear un evento por botón. La cola y el `switch` agregan unas líneas, pero hacen explícito el camino de cada acción y son fáciles de estudiar. No son una carga de rendimiento apreciable frente al trabajo real de consultar el modelo.

El límite que conviene recordar es que `Raise()` no está comprobado en el código actual. Devuelve un estado como aceptado, pendiente o rechazado; para una aplicación más robusta, se puede examinar ese resultado y decidir qué hacer si Revit no acepta el aviso. También se puede deshabilitar temporalmente un botón si una operación larga no debe repetirse. No conviene complicar esto hasta que exista un caso que lo necesite.

La estructura actual ya separa varias responsabilidades:

- `App`: ciclo de vida y registro de paneles.
- `DockablePaneIds`: identidades y títulos persistentes.
- `PanelUnoView.xaml`: aspecto y texto de los controles.
- `PanelUnoView.xaml.cs`: captura clics y encola solicitudes.
- `RequestId`: nombres de las operaciones disponibles.
- `PendingRequest`: identificador y datos opcionales que viajan juntos por la cola.
- `RequestHandler`: entrada de `ExternalEvent`, cola y despacho.
- Clases `Consulta...`: lógica concreta del modelo.
- Comandos `TogglePanel...`: muestran u ocultan paneles desde la cinta.

Para aprender, mantén ese reparto. Cuando haya muchos comandos, el `switch` puede dividirse por área funcional o por manejadores; hacerlo antes de que el listado sea difícil de navegar añadiría abstracciones sin mejorar el comportamiento.

## Referencias oficiales

- [Dockable Dialog Panes (Developer Guide)](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API/files/Revit_API_Developers_Guide/Advanced_Topics/Revit_API_Revit_API_Developers_Guide_Advanced_Topics_Dockable_Dialog_Panes_html.html)
- [UIControlledApplication.RegisterDockablePane](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API-MainReference/files/html/3c913e04-4444-319e-04bb-61a4784b5d4d.htm)
- [External Events (Developer Guide)](https://help.autodesk.com/cloudhelp/2025/CHS/Revit-API/files/Revit_API_Developers_Guide/Advanced_Topics/Revit_API_Revit_API_Developers_Guide_Advanced_Topics_External_Events_html.html)
- [ExternalEvent.Raise](https://help.autodesk.com/cloudhelp/2026/ENU/Revit-API-MainReference/files/html/13bf4411-c400-dcd2-458c-7f09357d9ecb.htm)

## Ejemplo de datos de una solicitud: la rejilla modular

El code-behind lee y valida separación X/Y en milímetros y cantidades de módulos X/Y. `EnqueueGrid` empaqueta esos valores en `PendingRequest`; el handler no crea elementos desde WPF. Ya dentro de `Execute`, `CreadorRejillaModular` solicita un punto en la vista de planta, convierte milímetros a unidades internas y crea líneas datum dentro de una `Transaction`. Una cantidad cuenta intervalos: cuatro módulos requieren cinco líneas paralelas en esa dirección. Las líneas siguen los ejes globales X/Y y Revit les asigna sus nombres.
