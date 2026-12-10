using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._004_ExternalEvents
{
    /// <summary>
    /// Receptor de solicitudes WPF. Revit llama Execute cuando procesa
    /// ExternalEvent; aquí se despacha cada acción al grupo que la implementa.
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

        /// <summary>Encola una acción sin parámetros adicionales.</summary>
        internal void Enqueue(RequestId requestId)
        {
            Enqueue(new PendingRequest(requestId));
        }

        /// <summary>Encola los valores de entrada de la grilla modular.</summary>
        internal void EnqueueGrid(double spacingXmm, int modulesX, double spacingYmm, int modulesY)
        {
            Enqueue(new PendingRequest(spacingXmm, modulesX, spacingYmm, modulesY));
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

            // Revit ejecutará la cola cuando el contexto de su API esté disponible.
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
                    TaskDialog.Show("Error al ejecutar la solicitud", ex.ToString());
                }
            }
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

        /// <summary>
        /// El handler coordina el flujo; las clases Consulta/Creador realizan
        /// el trabajo concreto con el documento.
        /// </summary>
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

                case RequestId.MostrarDialogoDePrueba:
                    FuncionDePrueba.MostrarMensaje();
                    break;

                default:
                    throw new ArgumentOutOfRangeException(
                        "request", request.Id, "Solicitud desconocida.");
            }
        }
    }
}
