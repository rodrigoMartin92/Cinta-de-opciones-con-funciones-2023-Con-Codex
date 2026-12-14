using Autodesk.Revit.UI;
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._004_ExternalEvents;
using Acciones = CintaDeOpciones_Revit._005_Acciones_Revit;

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

        /// <summary>Encola el acotado entre columnas (cadenas de cotas por fila de columnas alineadas).</summary>
        private void AcotarEntreColumnas_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.EnqueueAccion(app => Acciones.AcotadorColumnasAutomatico.EjecutarEntreColumnas(app));
        }

        /// <summary>Encola la creación de etiquetas estructurales para Revit.</summary>
        private void EtiquetarColumnas_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.EtiquetarColumnas);
        }

        /// <summary>
        /// Lee las medidas de los estacionamientos (mm) y encola la subdivisión del contorno.
        /// Los campos incorrectos se marcan en rojo y no se envía nada.
        /// </summary>
        private void CrearEstacionamientos_Click(object sender, RoutedEventArgs e)
        {
            CintaDeOpciones_Revit._005_Acciones_Revit.ConfiguracionEstacionamiento config;
            if (!LeerConfiguracionEstacionamiento(out config))
                return;

            _requestHandler.EnqueueAccion(app =>
                CintaDeOpciones_Revit._005_Acciones_Revit.CreadorEstacionamientos.Ejecutar(app, config));
        }

        /// <summary>
        /// Igual que el botón de regiones, pero crea suelos en el nivel elegido con los
        /// tipos indicados por nombre (se crean si no existen).
        /// </summary>
        private void CrearEstacionamientosConSuelos_Click(object sender, RoutedEventArgs e)
        {
            CintaDeOpciones_Revit._005_Acciones_Revit.ConfiguracionEstacionamiento config;
            if (!LeerConfiguracionEstacionamiento(out config))
                return;

            string nombreCajon = (TipoSueloCajonTextBox.Text ?? "").Trim();
            string nombreCirculacion = (TipoSueloCirculacionTextBox.Text ?? "").Trim();
            string nombreSobrante = (TipoSueloSobranteTextBox.Text ?? "").Trim();
            if (!NombreDeTipoValido(TipoSueloCajonTextBox, nombreCajon)
                || !NombreDeTipoValido(TipoSueloCirculacionTextBox, nombreCirculacion)
                || !NombreDeTipoValido(TipoSueloSobranteTextBox, nombreSobrante))
            {
                return;
            }
            if (String.Equals(nombreCajon, nombreCirculacion, StringComparison.CurrentCultureIgnoreCase))
            {
                ValidacionCampos.Avisar(TipoSueloCirculacionTextBox, "Usá un nombre distinto al del tipo de los cajones.");
                return;
            }
            if (String.Equals(nombreSobrante, nombreCajon, StringComparison.CurrentCultureIgnoreCase)
                || String.Equals(nombreSobrante, nombreCirculacion, StringComparison.CurrentCultureIgnoreCase))
            {
                ValidacionCampos.Avisar(TipoSueloSobranteTextBox, "Usá un nombre distinto a los de cajones y circulación.");
                return;
            }

            CintaDeOpciones_Revit._005_Acciones_Revit.OpcionNivelEstacionamiento nivel =
                NivelEstacionamientoComboBox.SelectedItem as CintaDeOpciones_Revit._005_Acciones_Revit.OpcionNivelEstacionamiento;
            if (nivel == null)
            {
                // Si la lista está vacía se carga ahora; el usuario elige y vuelve a apretar.
                CargarNivelesEstacionamiento();
                TaskDialog.Show("Estacionamientos", "Elegí el nivel donde se crean los suelos y volvé a apretar \"Crear con suelos\".");
                return;
            }

            string nivelUniqueId = nivel.UniqueId;
            _requestHandler.EnqueueAccion(app =>
                CintaDeOpciones_Revit._005_Acciones_Revit.CreadorEstacionamientos.EjecutarConSuelos(
                    app, config, nombreCajon, nombreCirculacion, nombreSobrante, nivelUniqueId));
        }

        private void ActualizarNivelesEstacionamiento_Click(object sender, RoutedEventArgs e)
        {
            CargarNivelesEstacionamiento();
        }

        /// <summary>Lee los niveles en contexto de Revit y llena el combobox, conservando el elegido.</summary>
        private void CargarNivelesEstacionamiento()
        {
            CintaDeOpciones_Revit._005_Acciones_Revit.OpcionNivelEstacionamiento anterior =
                NivelEstacionamientoComboBox.SelectedItem as CintaDeOpciones_Revit._005_Acciones_Revit.OpcionNivelEstacionamiento;
            string idAnterior = anterior == null ? null : anterior.UniqueId;

            _requestHandler.EnqueueAccion(app =>
            {
                List<CintaDeOpciones_Revit._005_Acciones_Revit.OpcionNivelEstacionamiento> niveles =
                    CintaDeOpciones_Revit._005_Acciones_Revit.CreadorEstacionamientos.ListarNiveles(app.ActiveUIDocument.Document);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    NivelEstacionamientoComboBox.ItemsSource = niveles;
                    NivelEstacionamientoComboBox.SelectedItem =
                        niveles.Find(n => n.UniqueId == idAnterior) ?? (niveles.Count > 0 ? niveles[0] : null);
                }));
            });
        }

        /// <summary>Revit no acepta nombres vacíos ni con estos caracteres: \ : { } [ ] | ; &lt; &gt; ? ` ~</summary>
        private static bool NombreDeTipoValido(System.Windows.Controls.TextBox campo, string nombre)
        {
            if (nombre.Length == 0)
            {
                ValidacionCampos.Avisar(campo, "Escribí un nombre para el tipo de suelo.");
                return false;
            }
            if (nombre.IndexOfAny(new[] { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' }) >= 0)
            {
                ValidacionCampos.Avisar(campo, "El nombre no puede tener estos caracteres: \\ : { } [ ] | ; < > ? ` ~");
                return false;
            }
            return true;
        }

        /// <summary>Valida y lee las medidas y opciones comunes a los dos botones.</summary>
        private bool LeerConfiguracionEstacionamiento(out CintaDeOpciones_Revit._005_Acciones_Revit.ConfiguracionEstacionamiento config)
        {
            config = null;
            if (!ValidacionCampos.Comprobar(AnchoCajonTextBox)
                || !ValidacionCampos.Comprobar(LargoCajonTextBox)
                || !ValidacionCampos.Comprobar(AnchoCalleTextBox)
                || !ValidacionCampos.Comprobar(AnchoTroncalTextBox))
            {
                return false;
            }

            double anchoCajon, largoCajon, anchoCalle, anchoTroncal;
            ValidacionCampos.TryLeerNumero(AnchoCajonTextBox.Text, out anchoCajon);
            ValidacionCampos.TryLeerNumero(LargoCajonTextBox.Text, out largoCajon);
            ValidacionCampos.TryLeerNumero(AnchoCalleTextBox.Text, out anchoCalle);
            ValidacionCampos.TryLeerNumero(AnchoTroncalTextBox.Text, out anchoTroncal);

            config = new CintaDeOpciones_Revit._005_Acciones_Revit.ConfiguracionEstacionamiento
                {
                    AnchoCajonMm = anchoCajon,
                    LargoCajonMm = largoCajon,
                    AnchoCalleMm = anchoCalle,
                    AnchoTroncalMm = anchoTroncal,
                    FilasPerpendiculares = OrientacionFilasComboBox.SelectedIndex == 1,
                    Troncal = (CintaDeOpciones_Revit._005_Acciones_Revit.LadoCalleTroncal)Math.Max(0, CalleTroncalComboBox.SelectedIndex)
                };
            return true;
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

            // Si un campo es incorrecto se marca en rojo con un aviso flotante (sin cartel).
            if (!ValidacionCampos.Comprobar(SeparacionesXTextBox)
                || !ValidacionCampos.Comprobar(SeparacionesYTextBox)
                || !TryParseSpacingList(SeparacionesXTextBox.Text, out separacionesX)
                || !TryParseSpacingList(SeparacionesYTextBox.Text, out separacionesY))
            {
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
            // Misma lectura que la validación visual, para que se use exactamente lo que el campo acepta.
            return ValidacionCampos.TryLeerLista(text, out values);
        }

        private static bool TryParsePositiveDouble(string text, out double value)
        {
            return ValidacionCampos.TryLeerNumero(text, out value) && value > 0.0;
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

            if (!ValidacionCampos.Comprobar(AlturasPisosTextBox)
                || !TryParseSpacingList(AlturasPisosTextBox.Text, out alturasPisosMm))
            {
                return;
            }
            if (alturasPisosMm.Count > 50)
            {
                ValidacionCampos.Avisar(AlturasPisosTextBox, "Escribí como máximo 50 alturas.");
                return;
            }

            if (crearCimientos
                && (!ValidacionCampos.Comprobar(DescensoCimientoTextBox)
                    || !TryParsePositiveDouble(DescensoCimientoTextBox.Text, out descensoCimientoMm)))
            {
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
        // ------------------------------------------------------------ Interferencias

        private List<Acciones.ResultadoInterferencia> _interferencias = new List<Acciones.ResultadoInterferencia>();

        /// <summary>Lee las opciones y encola la búsqueda; el resultado vuelve a la tabla por Dispatcher.</summary>
        private void BuscarInterferencias_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidacionCampos.Comprobar(VolumenMinimoInterferenciaTextBox))
                return;
            double volumenMinimo;
            if (!ValidacionCampos.TryLeerNumero(VolumenMinimoInterferenciaTextBox.Text, out volumenMinimo))
                volumenMinimo = 0;
            if (volumenMinimo < 0)
            {
                ValidacionCampos.Avisar(VolumenMinimoInterferenciaTextBox, "El volumen mínimo no puede ser negativo.");
                return;
            }

            Acciones.ConfiguracionInterferencias config = new Acciones.ConfiguracionInterferencias
            {
                Chequeo = (Acciones.TipoChequeoInterferencias)Math.Max(0, ChequeoInterferenciasComboBox.SelectedIndex),
                SoloVistaActiva = InterferenciasSoloVistaCheckBox.IsChecked == true,
                UsarSeleccionComoGrupoA = InterferenciasSeleccionCheckBox.IsChecked == true,
                IncluirVinculos = InterferenciasVinculosCheckBox.IsChecked == true,
                IgnorarUnidos = InterferenciasIgnorarUnidosCheckBox.IsChecked == true,
                VolumenMinimoM3 = volumenMinimo
            };

            ResumenInterferenciasTextBlock.Text = "Buscando interferencias... (en modelos grandes puede tardar)";
            _requestHandler.EnqueueAccion(app =>
            {
                Acciones.ResumenInterferencias resumen;
                try
                {
                    resumen = Acciones.DetectorInterferencias.Buscar(app, config);
                }
                catch (Exception)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                        ResumenInterferenciasTextBlock.Text = "La búsqueda se interrumpió por un error (ver el registro de errores)."));
                    throw;
                }
                Dispatcher.BeginInvoke(new Action(() => MostrarResumenInterferencias(resumen)));
            });
        }

        private void MostrarResumenInterferencias(Acciones.ResumenInterferencias resumen)
        {
            _interferencias = resumen.Resultados ?? new List<Acciones.ResultadoInterferencia>();
            InterferenciasDataGrid.ItemsSource = _interferencias;

            if (!String.IsNullOrEmpty(resumen.Mensaje))
            {
                ResumenInterferenciasTextBlock.Text = resumen.Mensaje;
                return;
            }

            string texto = _interferencias.Count == 0
                ? "No se encontraron interferencias."
                : _interferencias.Count + (_interferencias.Count == 1 ? " interferencia encontrada." : " interferencias encontradas.");
            texto += " Revisados: " + resumen.ElementosA + " elementos del grupo A y " + resumen.ElementosB + " del grupo B";
            if (resumen.VinculosRevisados > 0)
                texto += ", " + resumen.VinculosRevisados + (resumen.VinculosRevisados == 1 ? " vínculo" : " vínculos");
            texto += ".";
            if (resumen.Descartadas > 0)
                texto += " Se descartaron " + resumen.Descartadas + " contactos por debajo del volumen mínimo.";
            if (resumen.VinculosSinCargar > 0)
                texto += " " + resumen.VinculosSinCargar + " vínculo(s) sin cargar no se revisaron.";
            if (resumen.Truncado)
                texto += " Se muestran solo las primeras " + _interferencias.Count + ": acotá la búsqueda (vista activa o selección).";
            ResumenInterferenciasTextBlock.Text = texto;
        }

        private void InterferenciasDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Acciones.ResultadoInterferencia resultado = InterferenciasDataGrid.SelectedItem as Acciones.ResultadoInterferencia;
            if (resultado == null)
                return;
            _requestHandler.EnqueueAccion(app => Acciones.DetectorInterferencias.MostrarEnVistaActiva(app, resultado));
        }

        private void VerInterferencia3D_Click(object sender, RoutedEventArgs e)
        {
            Acciones.ResultadoInterferencia resultado = InterferenciasDataGrid.SelectedItem as Acciones.ResultadoInterferencia;
            if (resultado == null)
            {
                TaskDialog.Show("Interferencias", "Elegí primero una fila de la lista de interferencias.");
                return;
            }
            _requestHandler.EnqueueAccion(app => Acciones.DetectorInterferencias.MostrarEn3D(app, resultado));
        }

        private void ResaltarInterferencias_Click(object sender, RoutedEventArgs e)
        {
            if (_interferencias.Count == 0)
            {
                TaskDialog.Show("Interferencias", "No hay interferencias en la lista. Buscá primero.");
                return;
            }
            List<Acciones.ResultadoInterferencia> copia = new List<Acciones.ResultadoInterferencia>(_interferencias);
            _requestHandler.EnqueueAccion(app => Acciones.DetectorInterferencias.Resaltar(app, copia));
        }

        private void QuitarResaltadoInterferencias_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.EnqueueAccion(Acciones.DetectorInterferencias.QuitarResaltado);
        }

        private void MostrarDialogoDePrueba_Click(object sender, RoutedEventArgs e)
        {
            _requestHandler.Enqueue(RequestId.MostrarDialogoDePrueba);
        }
    }
}

