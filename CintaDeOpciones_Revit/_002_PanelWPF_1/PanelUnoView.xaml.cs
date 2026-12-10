using Autodesk.Revit.UI;
using System;
using System.Windows;
using System.Windows.Controls;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._004_ExternalEvents;

namespace CintaDeOpciones_Revit._002_PanelWPF_1
{
    /// <summary>
    /// Vista WPF del primer panel. Los eventos de botón solo encolan solicitudes;
    /// RequestHandler las ejecuta después mediante ExternalEvent en contexto de Revit.
    /// </summary>
    public partial class PanelUnoView : Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;

        internal PanelUnoView(RequestHandler requestHandler)
        {
            if (requestHandler == null)
                throw new ArgumentNullException("requestHandler");

            InitializeComponent();
            _requestHandler = requestHandler;
        }

        /// <summary>Configura el control WPF y la ubicación inicial del panel acoplable.</summary>
        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = this;
            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Tabbed,
                TabBehind = DockablePanes.BuiltInDockablePanes.ProjectBrowser
            };
        }

        // Los handlers de WPF no consultan Document directamente. Envían un
        // identificador; Revit luego procesa la acción desde RequestHandler.
        private void MostrarResumenDocumento_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarResumenDocumento);
        }

        private void MostrarCategorias_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarCategoriasConInstancias);
        }

        private void MostrarAlmacenamiento_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarAlmacenamientoSeleccion);
        }

        private void MostrarResumenCategorias_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarResumenCategorias);
        }

        private void MostrarElementosCortables_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarElementosCortables);
        }

        private void MostrarElementosEnOrigen_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarElementosEnOrigen);
        }

        /// <summary>Encola el acotado para ejecutarlo dentro del contexto de la API de Revit.</summary>
        private void AcotarColumnas_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.AcotarColumnasAutomaticamente);
        }

        /// <summary>Encola la creación de etiquetas estructurales para Revit.</summary>
        private void EtiquetarColumnas_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.EtiquetarColumnas);
        }

        private void MostrarDialogoDePrueba_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarDialogoDePrueba);
        }
    }
}
