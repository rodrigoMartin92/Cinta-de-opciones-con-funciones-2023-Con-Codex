using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._004_ExternalEvents;
using CintaDeOpciones_Revit._005_Acciones_Revit;
using WpfComboBox = System.Windows.Controls.ComboBox;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace CintaDeOpciones_Revit._006_PanelWPF_3
{
    /// <summary>
    /// Vista WPF del tercer panel acoplable: generador de edificio completo.
    /// Sección 1 "Estructura y arquitectura": por ahora, vivienda rectangular de
    /// mampostería encadenada (DisenoVivienda arma y verifica, CreadorVivienda crea en Revit).
    /// Igual que los otros paneles, no toca el modelo directamente: encola
    /// solicitudes en RequestHandler, que las ejecuta en contexto de Revit.
    /// </summary>
    public partial class PanelTresView : System.Windows.Controls.Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;
        private bool _listasCargadas;

        internal PanelTresView(RequestHandler requestHandler)
        {
            if (requestHandler == null)
                throw new ArgumentNullException("requestHandler");

            InitializeComponent();
            _requestHandler = requestHandler;
        }

        /// <summary>Proporciona a Revit el contenido y la posición inicial del panel.</summary>
        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = this;
            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Tabbed,
                TabBehind = DockablePanes.BuiltInDockablePanes.ProjectBrowser
            };
        }

        // ----- Tipo de edificio -----

        private void CmbTipoEdificio_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            bool esVivienda = CmbTipoEdificio.SelectedIndex == 0;
            PanelVivienda.Visibility = esVivienda ? Visibility.Visible : Visibility.Collapsed;
            if (esVivienda && !_listasCargadas)
                CargarListas();
        }

        // ----- Listas de Revit -----

        private void BtnRecargarListas_Click(object sender, RoutedEventArgs e)
        {
            CargarListas();
        }

        private void CargarListas()
        {
            _listasCargadas = true;
            MostrarEstado("Leyendo niveles y tipos del proyecto...");
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                ListasVivienda listas = CreadorVivienda.LeerListas(uiApplication);
                Dispatcher.BeginInvoke(new Action(() => MostrarListas(listas)));
            });
        }

        private void MostrarListas(ListasVivienda listas)
        {
            Llenar(CmbNivel, listas.Niveles, null);
            Llenar(CmbMuro, listas.TiposMuro, "200");
            // Se prefieren las familias de hormigón rectangular (tienen parámetros b y h).
            string[] hormigon = { "encadenado", "hormigón-rectangular", "hormigon-rectangular", "Concrete-Rectangular", "hormig", "concrete", "rectangular" };
            Llenar(CmbColumna, listas.TiposColumna, hormigon);
            Llenar(CmbVigaVE, listas.TiposViga, hormigon);
            Llenar(CmbVigaVA, listas.TiposViga, hormigon);
            Llenar(CmbVigaVD, listas.TiposViga, hormigon);
            Llenar(CmbPuerta, listas.TiposPuerta, null);
            Llenar(CmbVentana, listas.TiposVentana, null);
            Llenar(CmbSuelo, listas.TiposSuelo, null);
            Llenar(CmbRelleno, listas.TiposRelleno, "Relleno liviano", "(crear", "chapa", "liviano");
            MostrarEstado(String.IsNullOrEmpty(listas.Error) ? "" : listas.Error);
        }

        /// <summary>
        /// Llena el ComboBox manteniendo la elección anterior; si no había, elige la
        /// primera opción cuyo nombre contenga alguna de las pistas (o la primera de la lista).
        /// </summary>
        private static void Llenar(WpfComboBox combo, List<OpcionVivienda> opciones, params string[] pistas)
        {
            OpcionVivienda anterior = combo.SelectedItem as OpcionVivienda;
            combo.ItemsSource = opciones;
            int indice = anterior != null ? opciones.FindIndex(o => o.UniqueId == anterior.UniqueId && o.Nombre == anterior.Nombre) : -1;
            // Las pistas van en orden de preferencia.
            if (indice < 0 && pistas != null)
                foreach (string pista in pistas.Where(x => x != null))
                {
                    indice = opciones.FindIndex(o => o.UniqueId != null
                        && o.Nombre.IndexOf(pista, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (indice >= 0)
                        break;
                }
            if (indice < 0 && opciones.Count > 0)
                indice = 0;
            combo.SelectedIndex = indice;
        }

        private static string Elegido(WpfComboBox combo)
        {
            OpcionVivienda opcion = combo.SelectedItem as OpcionVivienda;
            return opcion != null ? opcion.UniqueId : null;
        }

        // ----- Verificar y crear -----

        private void BtnVerificar_Click(object sender, RoutedEventArgs e)
        {
            PlantaVivienda planta = Disenar();
            if (planta != null)
                MostrarEstado(planta.Cumple ? "El diseño cumple las verificaciones." : "Hay verificaciones que no cumplen (ver detalle).");
        }

        private void BtnCrearVivienda_Click(object sender, RoutedEventArgs e)
        {
            PlantaVivienda planta = Disenar();
            if (planta == null)
                return;

            TiposVivienda tipos = new TiposVivienda
            {
                NivelBase = Elegido(CmbNivel),
                Muro = Elegido(CmbMuro),
                Columna = Elegido(CmbColumna),
                VigaVE = Elegido(CmbVigaVE),
                VigaVA = Elegido(CmbVigaVA),
                VigaVD = Elegido(CmbVigaVD),
                Puerta = Elegido(CmbPuerta),
                Ventana = Elegido(CmbVentana),
                SueloTecho = Elegido(CmbSuelo),
                Relleno = Elegido(CmbRelleno),
                AcotarEntreColumnas = ChkAcotarColumnas.IsChecked == true
            };

            MostrarEstado("Creando la vivienda...");
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                string mensaje;
                try
                {
                    mensaje = CreadorVivienda.Crear(uiApplication, planta, tipos);
                }
                catch (Exception ex)
                {
                    RegistroErrores.Registrar("WPF 3: crear vivienda", ex);
                    mensaje = "No se pudo crear la vivienda: " + ex.Message;
                    AvisosRevit.Mostrar("Generador de edificio", "No se pudo crear la vivienda", ex.Message);
                }
                Dispatcher.BeginInvoke(new Action(() => MostrarEstado(mensaje)));
            });
        }

        /// <summary>Lee los campos, arma la planta y muestra el resumen. Null si hay datos inválidos.</summary>
        private PlantaVivienda Disenar()
        {
            WpfTextBox[] campos =
            {
                TxtDormitorios, TxtBanos, TxtSuperficie, TxtRelacion, TxtAnchoPasillo, TxtAltura, TxtEspesor, TxtOrigenX, TxtOrigenY,
                TxtLadoCE, TxtAltoVE, TxtAltoVA, TxtAltoVD, TxtPuertaExt, TxtPuertaInt, TxtPuertaAlto,
                TxtVentanaAncho, TxtVentanaAlto, TxtVentanaAntepecho, TxtBanoAncho, TxtBanoAlto, TxtBanoAntepecho, TxtAltoAntepecho,
                TxtSepMaxCE, TxtAreaMaxPano, TxtLargoMinMuro, TxtDensidadMin, TxtRelacionMax, TxtEsbeltezMax,
                TxtMinDormitorio, TxtMinBano, TxtMinCocina, TxtMinEstar, TxtSepMinCE
            };
            foreach (WpfTextBox campo in campos)
                if (!ValidacionCampos.Comprobar(campo))
                    return null;

            ParametrosVivienda p = new ParametrosVivienda
            {
                Dormitorios = (int)Math.Round(Leer(TxtDormitorios)),
                Banos = (int)Math.Round(Leer(TxtBanos)),
                Distribucion = CmbDistribucion.SelectedIndex == 1 ? DistribucionVivienda.PasilloCentral : DistribucionVivienda.CompactaIPV,
                CocinaSeparada = ChkCocinaSeparada.IsChecked == true,
                SuperficieM2 = Leer(TxtSuperficie),
                RelacionLados = Leer(TxtRelacion),
                AnchoPasilloMm = Leer(TxtAnchoPasillo),
                AlturaMm = Leer(TxtAltura),
                EspesorMuroMm = Leer(TxtEspesor),
                OrigenXMm = Leer(TxtOrigenX),
                OrigenYMm = Leer(TxtOrigenY),
                LadoColumnaMm = Leer(TxtLadoCE),
                AltoVEMm = Leer(TxtAltoVE),
                AltoVAMm = Leer(TxtAltoVA),
                AltoVDMm = Leer(TxtAltoVD),
                PuertaExteriorAnchoMm = Leer(TxtPuertaExt),
                PuertaInteriorAnchoMm = Leer(TxtPuertaInt),
                PuertaAltoMm = Leer(TxtPuertaAlto),
                VentanaAnchoMm = Leer(TxtVentanaAncho),
                VentanaAltoMm = Leer(TxtVentanaAlto),
                VentanaAntepechoMm = Leer(TxtVentanaAntepecho),
                VentanaBanoAnchoMm = Leer(TxtBanoAncho),
                VentanaBanoAltoMm = Leer(TxtBanoAlto),
                VentanaBanoAntepechoMm = Leer(TxtBanoAntepecho),
                VigaBajoAntepecho = ChkVigaAntepecho.IsChecked == true,
                AltoAntepechoMm = Leer(TxtAltoAntepecho),
                SinDintel = ChkSinDintel.IsChecked == true,
                SeparacionMaxColumnasMm = Leer(TxtSepMaxCE),
                AreaMaxPanoM2 = Leer(TxtAreaMaxPano),
                LargoMinMuroMm = Leer(TxtLargoMinMuro),
                DensidadMinPct = Leer(TxtDensidadMin),
                RelacionMaxLados = Leer(TxtRelacionMax),
                EsbeltezMax = Leer(TxtEsbeltezMax),
                MinLibreDormitorioMm = Leer(TxtMinDormitorio),
                MinLibreBanoMm = Leer(TxtMinBano),
                MinLibreCocinaMm = Leer(TxtMinCocina),
                MinLibreEstarMm = Leer(TxtMinEstar),
                PermitirFormaL = ChkFormaL.IsChecked == true,
                SeparacionMinCEMm = Leer(TxtSepMinCE)
            };

            if (p.Dormitorios < 1 || p.Dormitorios > 6)
            {
                ValidacionCampos.Avisar(TxtDormitorios, "Entre 1 y 6 dormitorios.");
                return null;
            }
            if (p.Banos < 1 || p.Banos > 3)
            {
                ValidacionCampos.Avisar(TxtBanos, "Entre 1 y 3 baños.");
                return null;
            }
            if (p.RelacionLados < 1)
            {
                ValidacionCampos.Avisar(TxtRelacion, "La relación largo/ancho tiene que ser 1 o más.");
                return null;
            }

            try
            {
                PlantaVivienda planta = DisenoVivienda.Disenar(p);
                TxtResultado.Text = DisenoVivienda.Resumen(planta);
                return planta;
            }
            catch (Exception ex)
            {
                TxtResultado.Text = "No se pudo armar la planta: " + ex.Message;
                return null;
            }
        }

        private static double Leer(WpfTextBox campo)
        {
            double valor;
            ValidacionCampos.TryLeerNumero(campo.Text, out valor);
            return valor;
        }

        private void BtnCrearEdificio_Click(object sender, RoutedEventArgs e)
        {
            // Pendiente: armar la solicitud con estructura, arquitectura e instalaciones.
        }

        private void MostrarEstado(string texto)
        {
            if (TxtEstado != null)
                TxtEstado.Text = texto ?? "";
        }
    }
}
