using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using System;
using CintaDeOpciones_Revit._000_Cinta_De_Opciones;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._002_PanelWPF_1;
using CintaDeOpciones_Revit._003_PanelWPF_2;
using CintaDeOpciones_Revit._004_ExternalEvents;
using CintaDeOpciones_Revit._006_PanelWPF_3;
using CintaDeOpciones_Revit._007_PanelWPF_4;
using CintaDeOpciones_Revit._008_PanelWPF_0;
using CintaDeOpciones_Revit._009_PanelWPF_5;
using CintaDeOpciones_Revit._010_PanelWPF_6;
using CintaDeOpciones_Revit._005_Acciones_Revit;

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
        private PanelCeroView _panelCero;
        private PanelUnoView _panelUno;
        private PanelDosView _panelDos;
        private PanelTresView _panelTres;
        private PanelCuatroView _panelCuatro;
        private PanelCincoView _panelCinco;
        private PanelSeisView _panelSeis;

        // Se obtiene en el primer Idling; hace falta para el evento SelectionChanged.
        private UIApplication _uiApplication;

        /// <summary>
        /// Inicializa una sola vez los recursos compartidos, los paneles
        /// acoplables y la cinta de opciones personalizada.
        /// </summary>
        public Result OnStartup(UIControlledApplication application)
        {
            RegistroErrores.Inicializar(
                application.ControlledApplication.VersionNumber + " (" + application.ControlledApplication.VersionBuild + ")");

            try
            {
                // Errores no controlados del código del complemento en la interfaz WPF:
                // se anotan y se avisan en lugar de dejar que Revit se cierre.
                System.Windows.Threading.Dispatcher.CurrentDispatcher.UnhandledException += OnErrorNoControladoWpf;
                AppDomain.CurrentDomain.UnhandledException += OnErrorNoControladoDominio;

                // El handler es el código que Revit ejecutará dentro de su API.
                // ExternalEvent es el puente que permite solicitarlo desde WPF.
                _requestHandler = new RequestHandler();
                _externalEvent = ExternalEvent.Create(_requestHandler);
                _requestHandler.AttachExternalEvent(_externalEvent);

                // Cada panel es a la vez su contenido WPF y su proveedor de
                // configuración para el sistema de acoplamiento de Revit.
                _panelCero = new PanelCeroView(_requestHandler);
                _panelUno = new PanelUnoView(_requestHandler);
                _panelDos = new PanelDosView(_requestHandler);
                _panelTres = new PanelTresView(_requestHandler);
                _panelCuatro = new PanelCuatroView(_requestHandler);
                _panelCinco = new PanelCincoView(_requestHandler);
                _panelSeis = new PanelSeisView(_requestHandler);

                RegisterPane(
                    application,
                    DockablePaneIds.PanelCero,
                    DockablePaneIds.PanelCeroTitle,
                    _panelCero);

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

                RegisterPane(
                    application,
                    DockablePaneIds.PanelTres,
                    DockablePaneIds.PanelTresTitle,
                    _panelTres);

                RegisterPane(
                    application,
                    DockablePaneIds.PanelCuatro,
                    DockablePaneIds.PanelCuatroTitle,
                    _panelCuatro);

                RegisterPane(
                    application,
                    DockablePaneIds.PanelCinco,
                    DockablePaneIds.PanelCincoTitle,
                    _panelCinco);

                RegisterPane(
                    application,
                    DockablePaneIds.PanelSeis,
                    DockablePaneIds.PanelSeisTitle,
                    _panelSeis);

                // La cinta contiene comandos que muestran u ocultan los paneles.
                RibbonBuilder.CreateRibbon(application);

                // El Panel 2 recarga sus listas cuando cambia el modelo (mover, copiar,
                // borrar...) o cuando se pasa a otro documento.
                application.ControlledApplication.DocumentChanged += OnDocumentChanged;
                application.ViewActivated += OnViewActivated;

                // SelectionChanged es un evento de UIApplication; se suscribe en el
                // primer Idling, que es cuando Revit entrega esa instancia.
                application.Idling += OnPrimerIdling;

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                DisposeExternalEvent();
                _panelCero = null;
                _panelUno = null;
                _panelDos = null;
                _panelTres = null;
                _panelCuatro = null;
                _panelCinco = null;
                _panelSeis = null;
                _requestHandler = null;
                RegistroErrores.Informar("iniciar el complemento", ex);
                return Result.Failed;
            }
        }

        /// <summary>
        /// Libera los recursos que pertenecen al complemento. Revit administra
        /// el registro y el ciclo de vida visual de los DockablePane.
        /// </summary>
        public Result OnShutdown(UIControlledApplication application)
        {
            application.ControlledApplication.DocumentChanged -= OnDocumentChanged;
            application.ViewActivated -= OnViewActivated;
            application.Idling -= OnPrimerIdling;
            System.Windows.Threading.Dispatcher.CurrentDispatcher.UnhandledException -= OnErrorNoControladoWpf;
            AppDomain.CurrentDomain.UnhandledException -= OnErrorNoControladoDominio;
            if (_uiApplication != null)
            {
                _uiApplication.SelectionChanged -= OnSelectionChanged;
                _uiApplication = null;
            }
            DisposeExternalEvent();
            _panelCero = null;
            _panelUno = null;
            _panelDos = null;
            _panelTres = null;
            _panelCuatro = null;
            _panelCinco = null;
            _panelSeis = null;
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

        private void OnDocumentChanged(object sender, DocumentChangedEventArgs e)
        {
            try
            {
                if (_panelDos != null)
                    _panelDos.NotificarCambioModelo();
                if (_panelCinco != null)
                    _panelCinco.NotificarCambio();
                if (_panelSeis != null)
                    _panelSeis.NotificarCambio();
            }
            catch (Exception ex)
            {
                RegistroErrores.Registrar("Avisar a los paneles un cambio del modelo", ex);
            }

            // El WPF 4 recarga su lista cuando se crea, modifica o borra una vista.
            if (_panelCuatro != null)
            {
                try
                {
                    System.Collections.Generic.List<int> borrados;
                    bool afectaVistas = _005_Acciones_Revit.ManipulacionVistas.CambioAfectaVistas(e, out borrados);
                    _panelCuatro.NotificarCambioVistas(afectaVistas, borrados);
                }
                catch (Exception ex)
                {
                    // Nunca interrumpir a Revit por una recarga del panel; queda anotado.
                    RegistroErrores.Registrar("Recargar la lista de vistas del WPF 4", ex);
                }
            }
        }

        private void OnPrimerIdling(object sender, IdlingEventArgs e)
        {
            UIApplication uiApplication = sender as UIApplication;
            if (uiApplication == null)
                return;

            // Solo hace falta una vez.
            uiApplication.Idling -= OnPrimerIdling;
            _uiApplication = uiApplication;
            _uiApplication.SelectionChanged += OnSelectionChanged;
        }

        /// <summary>
        /// Cada vez que cambia la selección, el WPF 0 inspecciona lo seleccionado
        /// y el WPF 5 relee las coordenadas. Acá no se modifica nada del modelo.
        /// </summary>
        private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (_panelCero != null)
                    _panelCero.NotificarCambioSeleccion();
                if (_panelCinco != null)
                    _panelCinco.NotificarCambio();
                if (_panelSeis != null)
                    _panelSeis.NotificarCambio();
            }
            catch (Exception ex)
            {
                RegistroErrores.Registrar("Avisar a los paneles un cambio de selección", ex);
            }
        }

        /// <summary>
        /// Último recurso para errores de la interfaz WPF. Solo se ocupa de los que
        /// pasaron por código del complemento; los de Revit u otros complementos se dejan seguir.
        /// </summary>
        private static void OnErrorNoControladoWpf(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            if (!RegistroErrores.EsDelComplemento(e.Exception))
                return;
            e.Handled = true;
            RegistroErrores.Informar("una operación de los paneles WPF", e.Exception);
        }

        /// <summary>Errores que van a cerrar Revit: solo se pueden anotar.</summary>
        private static void OnErrorNoControladoDominio(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception;
            if (RegistroErrores.EsDelComplemento(ex))
                RegistroErrores.Registrar("Error no controlado (Revit se cierra)", ex);
        }

        private void OnViewActivated(object sender, ViewActivatedEventArgs e)
        {
            if (_panelDos == null && _panelCuatro == null)
                return;

            // Solo interesa cuando cambia el documento, no cada cambio de vista.
            bool mismoDocumento = false;
            try
            {
                mismoDocumento = e.PreviousActiveView != null
                    && e.PreviousActiveView.Document != null
                    && e.PreviousActiveView.Document.Equals(e.Document);
            }
            catch (Exception)
            {
                // La vista anterior puede pertenecer a un documento ya cerrado.
            }

            if (!mismoDocumento)
            {
                try
                {
                    if (_panelDos != null)
                        _panelDos.NotificarCambioModelo();
                    if (_panelCuatro != null)
                        _panelCuatro.NotificarCambioVistas(true, null);
                }
                catch (Exception ex)
                {
                    RegistroErrores.Registrar("Avisar a los paneles un cambio de documento", ex);
                }
            }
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
