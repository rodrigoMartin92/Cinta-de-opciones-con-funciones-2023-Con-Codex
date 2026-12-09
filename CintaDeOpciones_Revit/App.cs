using Autodesk.Revit.UI;
using System;
using CintaDeOpciones_Revit._000_Cinta_De_Opciones;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._002_PanelWPF_1;
using CintaDeOpciones_Revit._003_PanelWPF_2;
using CintaDeOpciones_Revit._004_ExternalEvents;

namespace CintaDeOpciones_Revit
{
    /// <summary>
    /// Punto de entrada del complemento. Revit llama OnStartup al cargarlo y
    /// OnShutdown al cerrar Revit o descargar el complemento.
    /// </summary>
    public class App : IExternalApplication
    {
        private ExternalEvent _externalEvent;
        private RequestHandler _requestHandler;
        private PanelUnoView _panelUno;
        private PanelDosView _panelDos;

        /// <summary>
        /// Inicializa una sola vez los recursos compartidos, los paneles
        /// acoplables y la cinta de opciones personalizada.
        /// </summary>
        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                // El handler es el código que Revit ejecutará dentro de su API.
                // ExternalEvent es el puente que permite solicitarlo desde WPF.
                _requestHandler = new RequestHandler();
                _externalEvent = ExternalEvent.Create(_requestHandler);
                _requestHandler.AttachExternalEvent(_externalEvent);

                // Cada panel es a la vez su contenido WPF y su proveedor de
                // configuración para el sistema de acoplamiento de Revit.
                _panelUno = new PanelUnoView(_requestHandler);
                _panelDos = new PanelDosView(_requestHandler);

                RegisterPane(
                    application,
                    DockablePaneIds.PanelUno,
                    DockablePaneIds.PanelUnoTitle,
                    _panelUno);

                RegisterPane(
                    application,
                    DockablePaneIds.PanelDos,
                    DockablePaneIds.PanelDosTitle,
                    _panelDos);

                // La cinta contiene comandos que muestran u ocultan los paneles.
                RibbonBuilder.CreateRibbon(application);

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                DisposeExternalEvent();
                _panelUno = null;
                _panelDos = null;
                _requestHandler = null;
                TaskDialog.Show("Error al iniciar el complemento", ex.ToString());
                return Result.Failed;
            }
        }

        /// <summary>
        /// Libera los recursos que pertenecen al complemento. Revit administra
        /// el registro y el ciclo de vida visual de los DockablePane.
        /// </summary>
        public Result OnShutdown(UIControlledApplication application)
        {
            DisposeExternalEvent();
            _panelUno = null;
            _panelDos = null;
            _requestHandler = null;
            return Result.Succeeded;
        }

        /// <summary>
        /// Centraliza la llamada a la API UIControlledApplication.RegisterDockablePane.
        /// </summary>
        private static void RegisterPane(
            UIControlledApplication application,
            Guid guid,
            string title,
            IDockablePaneProvider provider)
        {
            DockablePaneId paneId = new DockablePaneId(guid);
            application.RegisterDockablePane(paneId, title, provider);
        }

        private void DisposeExternalEvent()
        {
            if (_externalEvent != null)
            {
                _externalEvent.Dispose();
                _externalEvent = null;
            }
        }
    }
}
