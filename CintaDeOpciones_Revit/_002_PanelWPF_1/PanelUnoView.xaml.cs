using Autodesk.Revit.UI;
using System;
using System.Globalization;
using System.Collections.Generic;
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
            Loaded += PanelUnoView_Loaded;
        }

        private void PanelUnoView_Loaded(object sender, RoutedEventArgs e)
        {
            // Se cargan los niveles al mostrar el panel; el botón permite refrescarlos
            // si el documento cambia o se crean niveles durante la sesión.
            SolicitarConfiguracion();
        }

        private void ActualizarConfiguracion_Click(object sender, RoutedEventArgs e)
        {
            SolicitarConfiguracion();
        }

        private void SolicitarConfiguracion()
        {
            _requestHandler.EnqueueLoadStructuralSetup(configuracion => Dispatcher.BeginInvoke(new Action(() =>
            {
                string nivelInferiorAnterior = NivelInferiorComboBox.SelectedItem as string;
                string nivelSuperiorAnterior = NivelSuperiorComboBox.SelectedItem as string;
                OpcionTipoEstructural columnaAnterior = TipoColumnaComboBox.SelectedItem as OpcionTipoEstructural;
                OpcionTipoEstructural vigaAnterior = TipoVigaComboBox.SelectedItem as OpcionTipoEstructural;

                NivelInferiorComboBox.ItemsSource = configuracion.Niveles;
                NivelSuperiorComboBox.ItemsSource = configuracion.Niveles;
                TipoColumnaComboBox.ItemsSource = configuracion.TiposColumnas;
                TipoVigaComboBox.ItemsSource = configuracion.TiposVigas;

                NivelInferiorComboBox.SelectedItem = configuracion.Niveles.Contains(nivelInferiorAnterior)
                    ? nivelInferiorAnterior
                    : (configuracion.Niveles.Count > 0 ? configuracion.Niveles[0] : null);
                NivelSuperiorComboBox.SelectedItem = configuracion.Niveles.Contains(nivelSuperiorAnterior)
                    ? nivelSuperiorAnterior
                    : (configuracion.Niveles.Count > 1 ? configuracion.Niveles[1] : null);
                TipoColumnaComboBox.SelectedItem = BuscarTipo(configuracion.TiposColumnas, columnaAnterior)
                    ?? (configuracion.TiposColumnas.Count > 0 ? configuracion.TiposColumnas[0] : null);
                TipoVigaComboBox.SelectedItem = BuscarTipo(configuracion.TiposVigas, vigaAnterior)
                    ?? (configuracion.TiposVigas.Count > 0 ? configuracion.TiposVigas[0] : null);

                if (configuracion.Niveles.Count < 2)
                    TaskDialog.Show("Sistema estructural", "El proyecto debe tener al menos dos niveles.");
                if (configuracion.TiposColumnas.Count == 0 || configuracion.TiposVigas.Count == 0)
                    TaskDialog.Show("Sistema estructural", "Carga al proyecto al menos un tipo de columna y un tipo de viga.");
            })));
        }

        private static OpcionTipoEstructural BuscarTipo(
            IList<OpcionTipoEstructural> opciones,
            OpcionTipoEstructural tipoAnterior)
        {
            if (tipoAnterior == null)
                return null;
            foreach (OpcionTipoEstructural opcion in opciones)
            {
                if (opcion.UniqueId == tipoAnterior.UniqueId)
                    return opcion;
            }
            return null;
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
            IList<double> separacionesX;
            IList<double> separacionesY;

            if (!TryParseSpacingList(SeparacionesXTextBox.Text, out separacionesX)
                || !TryParseSpacingList(SeparacionesYTextBox.Text, out separacionesY))
            {
                TaskDialog.Show(
                    "Rejilla modular",
                    "Ingresa entre 1 y 100 separaciones positivas en cada dirección. Puedes separarlas con coma, punto y coma o saltos de línea.");
                return;
            }

            _requestHandler.EnqueueGrid(separacionesX, separacionesY);
        }

        /// <summary>
        /// Lee una lista de longitudes en milímetros. Cada valor corresponde
        /// a un módulo; el orden se conserva al crear las rejillas.
        /// </summary>
        private static bool TryParseSpacingList(string text, out IList<double> values)
        {
            values = new List<double>();
            if (String.IsNullOrWhiteSpace(text))
                return false;

            string[] tokens = text.Split(
                new[] { ',', ';', '\r', '\n', '\t', ' ' },
                StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 1 || tokens.Length > 100)
                return false;

            foreach (string token in tokens)
            {
                double value;
                if (!TryParsePositiveDouble(token, out value))
                    return false;
                values.Add(value);
            }

            return true;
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
        /// <summary>
        /// Valida los nombres de nivel y los transporta como datos; el handler
        /// resuelve los niveles dentro del contexto de la API de Revit.
        /// </summary>
        private void CrearSistemaEstructural_Click(object sender, RoutedEventArgs e)
        {
            string nivelInferior = NivelInferiorComboBox.SelectedItem as string;
            string nivelSuperior = NivelSuperiorComboBox.SelectedItem as string;
            OpcionTipoEstructural tipoColumna = TipoColumnaComboBox.SelectedItem as OpcionTipoEstructural;
            OpcionTipoEstructural tipoViga = TipoVigaComboBox.SelectedItem as OpcionTipoEstructural;

            if (String.IsNullOrWhiteSpace(nivelInferior)
                || String.IsNullOrWhiteSpace(nivelSuperior)
                || String.Equals(nivelInferior, nivelSuperior, StringComparison.CurrentCultureIgnoreCase))
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "Selecciona dos niveles diferentes.");
                return;
            }

            if (tipoColumna == null || tipoViga == null)
            {
                TaskDialog.Show("Sistema estructural", "Actualiza la lista y selecciona un tipo de columna y un tipo de viga.");
                return;
            }

            _requestHandler.EnqueueStructuralSystem(
                nivelInferior, nivelSuperior, tipoColumna.UniqueId, tipoViga.UniqueId);
        }
        private void MostrarDialogoDePrueba_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarDialogoDePrueba);
        }
    }
}

