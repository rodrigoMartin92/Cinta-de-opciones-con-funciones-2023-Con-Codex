using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._004_ExternalEvents
{
    /// <summary>
    /// Receptor de solicitudes WPF. La interfaz solo encola una operación y
    /// llama ExternalEvent.Raise; Revit llama Execute cuando su API está disponible.
    /// </summary>
    internal sealed class RequestHandler : IExternalEventHandler
    {
        private readonly Queue<RequestId> _pendingRequests = new Queue<RequestId>();
        private readonly object _queueLock = new object();
        private ExternalEvent _externalEvent;

        /// <summary>Conecta la instancia creada por Revit con este handler.</summary>
        internal void AttachExternalEvent(ExternalEvent externalEvent)
        {
            if (externalEvent == null)
                throw new ArgumentNullException("externalEvent");

            _externalEvent = externalEvent;
        }

        /// <summary>
        /// Encola la acción y avisa a Revit. La cola evita perder clics si llegan
        /// varias solicitudes antes de que Revit ejecute el evento.
        /// </summary>
        internal void Enqueue(RequestId request)
        {
            if (_externalEvent == null)
                throw new InvalidOperationException("El evento externo no está inicializado.");

            lock (_queueLock)
            {
                _pendingRequests.Enqueue(request);
            }

            // Pending significa que ya hay una ejecución señalada; esa ejecución
            // también encontrará y procesará la solicitud que acabamos de encolar.
            _externalEvent.Raise();
        }

        public void Execute(UIApplication uiApplication)
        {
            RequestId request;
            while (TryDequeue(out request))
            {
                try
                {
                    UIDocument uiDocument = uiApplication.ActiveUIDocument;
                    if (uiDocument == null)
                    {
                        TaskDialog.Show("Revit", "Abre un documento antes de ejecutar esta acción.");
                        continue;
                    }

                    Document document = uiDocument.Document;
                    ExecuteRequest(request, document);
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

        private bool TryDequeue(out RequestId request)
        {
            lock (_queueLock)
            {
                if (_pendingRequests.Count == 0)
                {
                    request = default(RequestId);
                    return false;
                }

                request = _pendingRequests.Dequeue();
                return true;
            }
        }

        private static void ExecuteRequest(RequestId request, Document document)
        {
            switch (request)
            {
                case RequestId.MostrarResumenDocumento:
                    TaskDialog.Show(
                        "Resumen del documento",
                        "Documento activo: " + document.Title);
                    break;

                case RequestId.MostrarCategoriasConInstancias:
                    IList<string> categories = ConsultaCategorias.GetNamesWithInstances(document);
                    TaskDialog.Show(
                        "Categorías con instancias",
                        categories.Count == 0
                            ? "No se encontraron categorías."
                            : String.Join(Environment.NewLine, categories));
                    break;

                default:
                    throw new ArgumentOutOfRangeException("request", request, "Solicitud desconocida.");
            }
        }
    }
}
