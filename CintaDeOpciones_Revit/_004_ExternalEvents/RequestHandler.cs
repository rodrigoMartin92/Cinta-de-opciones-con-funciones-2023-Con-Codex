using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._004_ExternalEvents
{
    /// <summary>
    /// Receptor de solicitudes del WPF. ExternalEvent hace que Revit invoque
    /// Execute cuando la API está disponible; aquí se despacha cada acción.
    /// </summary>
    internal sealed class RequestHandler : IExternalEventHandler
    {
        private readonly Queue<RequestId> _pendingRequests = new Queue<RequestId>();
        private readonly object _queueLock = new object();
        private ExternalEvent _externalEvent;

        /// <summary>Conecta el ExternalEvent creado por Revit con este receptor.</summary>
        internal void AttachExternalEvent(ExternalEvent externalEvent)
        {
            if (externalEvent == null)
                throw new ArgumentNullException("externalEvent");

            _externalEvent = externalEvent;
        }

        /// <summary>
        /// Guarda la acción antes de avisar a Revit. La cola conserva clics
        /// consecutivos aunque Revit todavía esté procesando el evento anterior.
        /// </summary>
        internal void Enqueue(RequestId request)
        {
            if (request == RequestId.None)
                throw new ArgumentException("No se puede encolar una solicitud vacía.", "request");
            if (_externalEvent == null)
                throw new InvalidOperationException("El evento externo no está inicializado.");

            lock (_queueLock)
            {
                _pendingRequests.Enqueue(request);
            }

            // Pending indica que Revit ya recibió un aviso. La ejecución pendiente
            // procesará también las solicitudes que estén en la cola al ejecutarse.
            _externalEvent.Raise();
        }

        /// <summary>Revit llama este método dentro de un contexto válido de su API.</summary>
        public void Execute(UIApplication uiApplication)
        {
            RequestId request;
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

        private bool TryDequeue(out RequestId request)
        {
            lock (_queueLock)
            {
                if (_pendingRequests.Count == 0)
                {
                    request = RequestId.None;
                    return false;
                }

                request = _pendingRequests.Dequeue();
                return true;
            }
        }

        /// <summary>
        /// Enruta cada identificador a la clase que contiene esa función.
        /// El handler coordina el flujo; las consultas especializadas realizan el trabajo.
        /// </summary>
        private static void ExecuteRequest(RequestId request, UIApplication uiApplication)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            switch (request)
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

                case RequestId.MostrarDialogoDePrueba:
                    FuncionDePrueba.MostrarMensaje();
                    break;

                default:
                    throw new ArgumentOutOfRangeException("request", request, "Solicitud desconocida.");
            }
        }
    }
}
