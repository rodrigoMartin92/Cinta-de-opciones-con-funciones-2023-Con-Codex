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
            // Se cargan los tipos estructurales al mostrar el panel; el botón
            // permite refrescarlos si cambian las familias cargadas.
            // Al cargar no se muestra ningún aviso: el panel se carga al abrir Revit,
            // incluso con proyectos o plantillas que no tienen tipos estructurales.
            SolicitarConfiguracion(false);
        }

        private void ActualizarConfiguracion_Click(object sender, RoutedEventArgs e)
        {
            SolicitarConfiguracion(true);
        }

        /// <param name="avisarSiFaltanTipos">true solo cuando el usuario pidió actualizar.</param>
        private void SolicitarConfiguracion(bool avisarSiFaltanTipos)
        {
            _requestHandler.EnqueueLoadStructuralSetup(configuracion => Dispatcher.BeginInvoke(new Action(() =>
            {
                OpcionTipoEstructural nivelAnterior = NivelBaseComboBox.SelectedItem as OpcionTipoEstructural;
                OpcionTipoEstructural columnaAnterior = TipoColumnaComboBox.SelectedItem as OpcionTipoEstructural;
                OpcionTipoEstructural vigaAnterior = TipoVigaComboBox.SelectedItem as OpcionTipoEstructural;
                OpcionTipoEstructural sueloAnterior = TipoSueloComboBox.SelectedItem as OpcionTipoEstructural;
                OpcionTipoEstructural cimientoAnterior = TipoCimientoComboBox.SelectedItem as OpcionTipoEstructural;
                OpcionTipoEstructural muroAnterior = TipoMuroComboBox.SelectedItem as OpcionTipoEstructural;

                NivelBaseComboBox.ItemsSource = configuracion.Niveles;
                TipoColumnaComboBox.ItemsSource = configuracion.TiposColumnas;
                TipoVigaComboBox.ItemsSource = configuracion.TiposVigas;
                TipoSueloComboBox.ItemsSource = configuracion.TiposSuelos;
                TipoCimientoComboBox.ItemsSource = configuracion.TiposCimientos;
                TipoMuroComboBox.ItemsSource = configuracion.TiposMuros;

                NivelBaseComboBox.SelectedItem = BuscarTipo(configuracion.Niveles, nivelAnterior)
                    ?? (configuracion.Niveles.Count > 0 ? configuracion.Niveles[0] : null);
                TipoColumnaComboBox.SelectedItem = BuscarTipo(configuracion.TiposColumnas, columnaAnterior)
                    ?? (configuracion.TiposColumnas.Count > 0 ? configuracion.TiposColumnas[0] : null);
                TipoVigaComboBox.SelectedItem = BuscarTipo(configuracion.TiposVigas, vigaAnterior)
                    ?? (configuracion.TiposVigas.Count > 0 ? configuracion.TiposVigas[0] : null);
                TipoSueloComboBox.SelectedItem = BuscarTipo(configuracion.TiposSuelos, sueloAnterior)
                    ?? (configuracion.TiposSuelos.Count > 0 ? configuracion.TiposSuelos[0] : null);
                TipoCimientoComboBox.SelectedItem = BuscarTipo(configuracion.TiposCimientos, cimientoAnterior)
                    ?? (configuracion.TiposCimientos.Count > 0 ? configuracion.TiposCimientos[0] : null);
                TipoMuroComboBox.SelectedItem = BuscarTipo(configuracion.TiposMuros, muroAnterior)
                    ?? (configuracion.TiposMuros.Count > 0 ? configuracion.TiposMuros[0] : null);

                if (avisarSiFaltanTipos
                    && (configuracion.Niveles.Count == 0
                    || configuracion.TiposColumnas.Count == 0
                    || configuracion.TiposVigas.Count == 0
                    || configuracion.TiposSuelos.Count == 0
                    || configuracion.TiposCimientos.Count == 0
                    || configuracion.TiposMuros.Count == 0))
                {
                    TaskDialog.Show(
                        "Sistema estructural",
                        "Necesitas un nivel en el proyecto y tipos de columnas, vigas, suelos, cimientos y muros básicos.");
                }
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

        private void CirculoOrigen_Click(object sender, RoutedEventArgs e)
        {
            // Círculo de 1 m de diámetro centrado en (0, 0, 0), plano Z = 0.
            _requestHandler.EnqueueAccion(CintaDeOpciones_Revit._005_Acciones_Revit.CreadorCirculoOrigen.Ejecutar);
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
        /// Valida la lista ordenada de alturas de piso y los tipos seleccionados.
        /// </summary>
        private void CrearSistemaEstructural_Click(object sender, RoutedEventArgs e)
        {
            IList<double> alturasPisosMm;
            OpcionTipoEstructural tipoColumna = TipoColumnaComboBox.SelectedItem as OpcionTipoEstructural;
            OpcionTipoEstructural tipoViga = TipoVigaComboBox.SelectedItem as OpcionTipoEstructural;
            OpcionTipoEstructural tipoSuelo = TipoSueloComboBox.SelectedItem as OpcionTipoEstructural;
            OpcionTipoEstructural tipoCimiento = TipoCimientoComboBox.SelectedItem as OpcionTipoEstructural;
            OpcionTipoEstructural tipoMuro = TipoMuroComboBox.SelectedItem as OpcionTipoEstructural;
            OpcionTipoEstructural nivelBase = NivelBaseComboBox.SelectedItem as OpcionTipoEstructural;
            bool crearCimientos = CrearCimientosCheckBox.IsChecked == true;
            bool crearSueloEnNivelBase = CrearSueloNivelBaseCheckBox.IsChecked == true;
            bool usarContorno = UsarContornoCheckBox.IsChecked == true;
            double descensoCimientoMm = 0.0;

            if (!TryParseSpacingList(AlturasPisosTextBox.Text, out alturasPisosMm)
                || alturasPisosMm.Count > 50)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "Ingresa entre 1 y 50 alturas positivas en milímetros, separadas por coma, punto y coma o saltos de línea.");
                return;
            }

            if (crearCimientos
                && !TryParsePositiveDouble(DescensoCimientoTextBox.Text, out descensoCimientoMm))
            {
                TaskDialog.Show("Sistema estructural", "Ingresa una distancia positiva para bajar los cimientos, en milímetros.");
                return;
            }
            if (!crearCimientos)
                descensoCimientoMm = 0.0;

            if (nivelBase == null || tipoColumna == null || tipoViga == null || tipoSuelo == null
                || tipoMuro == null || (crearCimientos && tipoCimiento == null))
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "Actualiza la lista y selecciona un nivel inicial y los tipos necesarios para los elementos que vas a crear.");
                return;
            }

            _requestHandler.EnqueueStructuralSystem(
                alturasPisosMm,
                tipoColumna.UniqueId,
                tipoViga.UniqueId,
                tipoSuelo.UniqueId,
                tipoCimiento == null ? null : tipoCimiento.UniqueId,
                tipoMuro.UniqueId,
                descensoCimientoMm,
                nivelBase.UniqueId,
                crearCimientos,
                crearSueloEnNivelBase,
                usarContorno);
        }
        private void MostrarDialogoDePrueba_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarDialogoDePrueba);
        }
    }
}

