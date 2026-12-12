using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._004_ExternalEvents
{
    /// <summary>
    /// Receptor de solicitudes del WPF. Revit ejecuta este handler cuando
    /// procesa ExternalEvent; cada solicitud se envía a su clase de acción.
    /// </summary>
    internal sealed class RequestHandler : IExternalEventHandler
    {
        private readonly Queue<PendingRequest> _pendingRequests = new Queue<PendingRequest>();
        private readonly object _queueLock = new object();
        private ExternalEvent _externalEvent;

        internal void AttachExternalEvent(ExternalEvent externalEvent)
        {
            if (externalEvent == null)
                throw new ArgumentNullException("externalEvent");
            _externalEvent = externalEvent;
        }

        internal void Enqueue(RequestId requestId)
        {
            Enqueue(new PendingRequest(requestId));
        }

        internal void EnqueueGrid(IList<double> spacingsXmm, IList<double> spacingsYmm)
        {
            Enqueue(new PendingRequest(spacingsXmm, spacingsYmm));
        }

        internal void EnqueueStructuralSystem(
            IList<double> floorHeightsMm,
            string columnTypeUniqueId,
            string beamTypeUniqueId,
            string floorTypeUniqueId,
            string foundationTypeUniqueId,
            string wallTypeUniqueId,
            double foundationDropMm,
            string baseLevelUniqueId,
            bool createFoundations,
            bool createFloorAtBaseLevel,
            bool useDrawnContour)
        {
            Enqueue(new PendingRequest(
                floorHeightsMm,
                columnTypeUniqueId,
                beamTypeUniqueId,
                floorTypeUniqueId,
                foundationTypeUniqueId,
                wallTypeUniqueId,
                foundationDropMm,
                baseLevelUniqueId,
                createFoundations,
                createFloorAtBaseLevel,
                useDrawnContour));
        }

        /// <summary>Solicita niveles y tipos desde el contexto seguro de la API de Revit.</summary>
        internal void EnqueueLoadStructuralSetup(Action<ConfiguracionSistemaEstructural> callback)
        {
            Enqueue(new PendingRequest(callback));
        }

        /// <summary>Encola código que debe correr en contexto de la API de Revit.</summary>
        internal void EnqueueAccion(Action<UIApplication> accion)
        {
            Enqueue(new PendingRequest(RequestId.EjecutarAccion, accion));
        }

        private void Enqueue(PendingRequest request)
        {
            if (request == null || request.Id == RequestId.None)
                throw new ArgumentException("La solicitud no puede estar vacía.", "request");
            if (_externalEvent == null)
                throw new InvalidOperationException("El evento externo no está inicializado.");

            lock (_queueLock)
            {
                _pendingRequests.Enqueue(request);
            }

            _externalEvent.Raise();
        }

        public void Execute(UIApplication uiApplication)
        {
            PendingRequest request;
            while (TryDequeue(out request))
            {
                try
                {
                    if (uiApplication == null || uiApplication.ActiveUIDocument == null)
                    {
                        TaskDialog.Show("Revit", "Abre un documento antes de ejecutar esta acción.");
                        continue;
                    }

                    ExecuteRequest(request, uiApplication);
                }
                catch (Exception ex)
                {
                    // Punto central: todo error de una acción de los WPF termina acá,
                    // se anota en el registro y se avisa con un cartel breve.
                    RegistroErrores.Informar(DescribirSolicitud(request), ex);
                }
            }
        }

        /// <summary>Nombre legible de la solicitud, para el registro y el cartel.</summary>
        private static string DescribirSolicitud(PendingRequest request)
        {
            if (request == null)
                return "solicitud desconocida";
            if (request.Id == RequestId.EjecutarAccion && request.Accion != null && request.Accion.Method != null)
            {
                // Las acciones son lambdas: se sube hasta la clase real (por ejemplo, PanelCincoView).
                Type tipo = request.Accion.Method.DeclaringType;
                while (tipo != null && tipo.Name.StartsWith("<", StringComparison.Ordinal) && tipo.DeclaringType != null)
                    tipo = tipo.DeclaringType;
                return "acción de " + (tipo != null ? tipo.Name : "un panel WPF");
            }
            return request.Id.ToString();
        }

        public string GetName()
        {
            return "Complemento Revit: solicitudes de los paneles WPF";
        }

        private bool TryDequeue(out PendingRequest request)
        {
            lock (_queueLock)
            {
                if (_pendingRequests.Count == 0)
                {
                    request = new PendingRequest(RequestId.None);
                    return false;
                }

                request = _pendingRequests.Dequeue();
                return true;
            }
        }

        private static void ExecuteRequest(PendingRequest request, UIApplication uiApplication)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            switch (request.Id)
            {
                case RequestId.MostrarResumenDocumento:
                    TaskDialog.Show("Resumen del documento", "Documento activo: " + document.Title);
                    break;

                case RequestId.MostrarCategoriasConInstancias:
                    IList<string> categories = ConsultaCategorias.GetNamesWithInstances(document);
                    TaskDialog.Show(
                        "Categorías con instancias",
                        categories.Count == 0
                            ? "No se encontraron categorías."
                            : String.Join(Environment.NewLine, categories));
                    break;

                case RequestId.MostrarAlmacenamientoSeleccion:
                    ConsultaAlmacenamientoSeleccion.Mostrar(uiApplication);
                    break;

                case RequestId.MostrarResumenCategorias:
                    ConsultaResumenCategorias.Mostrar(uiApplication);
                    break;

                case RequestId.MostrarElementosCortables:
                    ConsultaElementosCortables.Mostrar(uiApplication);
                    break;

                case RequestId.MostrarElementosEnOrigen:
                    ConsultaElementosEnOrigen.Mostrar(uiApplication);
                    break;

                case RequestId.AcotarColumnasAutomaticamente:
                    AcotadorColumnasAutomatico.Ejecutar(uiApplication);
                    break;

                case RequestId.EtiquetarColumnas:
                    EtiquetadorColumnas.Ejecutar(uiApplication);
                    break;

                case RequestId.CrearRejillaModular:
                    CreadorRejillaModular.Ejecutar(uiApplication, request);
                    break;

                case RequestId.CrearSistemaEstructural:
                    CreadorSistemaEstructural.Ejecutar(uiApplication, request);
                    break;

                case RequestId.CargarConfiguracionSistemaEstructural:
                    CreadorSistemaEstructural.CargarConfiguracion(uiApplication, request.CallbackConfiguracion);
                    break;

                case RequestId.EjecutarAccion:
                    request.Accion(uiApplication);
                    break;

                case RequestId.MostrarDialogoDePrueba:
                    FuncionDePrueba.MostrarMensaje();
                    break;

                default:
                    throw new ArgumentOutOfRangeException("request", request.Id, "Solicitud desconocida.");
            }
        }
    }
}
