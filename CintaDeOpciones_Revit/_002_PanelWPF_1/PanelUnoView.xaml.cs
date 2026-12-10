using Autodesk.Revit.UI;
using System;
using System.Globalization;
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

        /// <summary>
        /// Valida los campos WPF y envía solo valores numéricos a Revit.
        /// El handler no manipula el modelo desde este evento de interfaz.
        /// </summary>
        private void CrearRejillaModular_Click(object sender, RoutedEventArgs e)
        {
            double separacionX;
            double separacionY;
            int modulosX;
            int modulosY;

            if (!TryParsePositiveDouble(SeparacionXTextBox.Text, out separacionX)
                || !TryParsePositiveDouble(SeparacionYTextBox.Text, out separacionY)
                || !Int32.TryParse(ModulosXTextBox.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out modulosX)
                || !Int32.TryParse(ModulosYTextBox.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out modulosY)
                || modulosX < 1 || modulosX > 100
                || modulosY < 1 || modulosY > 100)
            {
                TaskDialog.Show(
                    "Rejilla modular",
                    "Ingresa separaciones mayores que cero y cantidades enteras entre 1 y 100.");
                return;
            }

            _requestHandler.EnqueueGrid(separacionX, modulosX, separacionY, modulosY);
        }

        private static bool TryParsePositiveDouble(string text, out double value)
        {
            bool parsed = Double.TryParse(
                text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);

            if (!parsed)
            {
                parsed = Double.TryParse(
                    text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            }

            return parsed && value > 0.0 && !Double.IsNaN(value) && !Double.IsInfinity(value);
        }
        private void MostrarDialogoDePrueba_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarDialogoDePrueba);
        }
    }
}
