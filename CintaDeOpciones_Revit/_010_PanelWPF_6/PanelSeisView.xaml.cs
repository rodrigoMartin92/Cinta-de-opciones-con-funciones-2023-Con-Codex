using Autodesk.Revit.UI;
using System;
using System.Windows;
using System.Windows.Threading;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._004_ExternalEvents;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._010_PanelWPF_6
{
    /// <summary>
    /// Vista WPF del panel 6: colocación y reacomodo precisos de armaduras.
    /// La lógica está en _005_Acciones_Revit/ArmadurasPrecisas.cs; cada acción se encola
    /// en RequestHandler y corre dentro de una transacción (se deshace con Ctrl+Z).
    /// </summary>
    public partial class PanelSeisView : System.Windows.Controls.Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;
        private readonly DispatcherTimer _temporizadorSeleccion;
        private EstadoBarra _estado;
        private bool _listasCargadas;

        internal PanelSeisView(RequestHandler requestHandler)
        {
            if (requestHandler == null)
                throw new ArgumentNullException("requestHandler");

            InitializeComponent();
            _requestHandler = requestHandler;

            _temporizadorSeleccion = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _temporizadorSeleccion.Tick += (s, e) =>
            {
                _temporizadorSeleccion.Stop();
                LeerSeleccion();
            };

            // Las listas se leen la primera vez que el panel se muestra.
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible && !_listasCargadas)
                {
                    CargarListas();
                    LeerSeleccion();
                }
            };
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

        /// <summary>La llama App cuando cambia la selección o el modelo en Revit.</summary>
        internal void NotificarCambio()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!IsVisible)
                    return;
                _temporizadorSeleccion.Stop();
                _temporizadorSeleccion.Start();
            }));
        }

        // ----- Listas -----

        private void BtnRecargarListas_Click(object sender, RoutedEventArgs e)
        {
            CargarListas();
        }

        private void CargarListas()
        {
            _listasCargadas = true;
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                ListasArmaduras listas = ArmadurasPrecisas.LeerListas(uiApplication);
                Dispatcher.BeginInvoke(new Action(() => MostrarListas(listas)));
            });
        }

        private void MostrarListas(ListasArmaduras listas)
        {
            // Mantiene la elección anterior si sigue existiendo.
            string barraAnterior = Elegida(CmbTipoBarra);
            string ganchoAnterior = Elegida(CmbGancho);
            bool habiaGancho = CmbGancho.SelectedItem != null;

            CmbTipoBarra.ItemsSource = listas.TiposBarra;
            CmbGancho.ItemsSource = listas.TiposGancho;

            int iBarra = listas.TiposBarra.FindIndex(o => o.UniqueId == barraAnterior);
            CmbTipoBarra.SelectedIndex = iBarra >= 0 ? iBarra : (listas.TiposBarra.Count > 0 ? 0 : -1);

            int iGancho = habiaGancho ? listas.TiposGancho.FindIndex(o => o.UniqueId == ganchoAnterior) : -1;
            CmbGancho.SelectedIndex = iGancho >= 0 ? iGancho : listas.IndiceGanchoSugerido;

            if (!String.IsNullOrEmpty(listas.Error))
                MostrarEstado(listas.Error);
        }

        private static string Elegida(System.Windows.Controls.ComboBox combo)
        {
            OpcionArmadura opcion = combo.SelectedItem as OpcionArmadura;
            return opcion != null ? opcion.UniqueId : null;
        }

        // ----- 1. Estribos -----

        private void BtnCrearEstribos_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidacionCampos.Comprobar(TxtDistancia) || !ValidacionCampos.Comprobar(TxtSeparacion)
                || !ValidacionCampos.Comprobar(TxtArranqueInferior) || !ValidacionCampos.Comprobar(TxtArranqueSuperior))
                return;

            if (CmbTipoBarra.SelectedItem == null)
            {
                MostrarEstado("Elegí un tipo de barra (si la lista está vacía, tocá Recargar listas).");
                return;
            }

            double distancia, separacion, inferior, superior;
            ValidacionCampos.TryLeerNumero(TxtDistancia.Text, out distancia);
            ValidacionCampos.TryLeerNumero(TxtSeparacion.Text, out separacion);
            ValidacionCampos.TryLeerNumero(TxtArranqueInferior.Text, out inferior);
            ValidacionCampos.TryLeerNumero(TxtArranqueSuperior.Text, out superior);

            ConfiguracionEstribos cfg = new ConfiguracionEstribos
            {
                TipoBarraUniqueId = Elegida(CmbTipoBarra),
                TipoGanchoUniqueId = Elegida(CmbGancho),
                DistanciaCaraEjeMm = distancia,
                SeparacionMm = separacion,
                ArranqueInferiorMm = inferior,
                ArranqueSuperiorMm = superior,
                InvertirGanchos = ChkInvertirGanchos.IsChecked == true
            };

            Ejecutar(app => ArmadurasPrecisas.CrearEstribosEnColumnas(app, cfg));
        }

        // ----- 2. Reacomodar -----

        private void LeerSeleccion()
        {
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                EstadoBarra estado = ArmadurasPrecisas.LeerBarraSeleccionada(uiApplication);
                Dispatcher.BeginInvoke(new Action(() => MostrarBarra(estado)));
            });
        }

        private void MostrarBarra(EstadoBarra estado)
        {
            // Si cambió la barra seleccionada, los valores escritos ya no aplican.
            bool otraBarra = _estado == null || _estado.RebarUniqueId != estado.RebarUniqueId;
            _estado = estado;
            TxtBarra.Text = estado.Descripcion;
            TxtEjes.Text = estado.Ejes;

            System.Windows.Controls.TextBlock[] etiquetas = Etiquetas();
            for (int i = 0; i < 6; i++)
                etiquetas[i].Text = estado.DistanciasMm != null ? "Actual: " + ArmadurasPrecisas.Num(estado.DistanciasMm[i]) : "";

            if (otraBarra)
                foreach (System.Windows.Controls.TextBox campo in Campos())
                    campo.Text = "";
        }

        private void BtnCopiarActuales_Click(object sender, RoutedEventArgs e)
        {
            if (_estado == null || _estado.DistanciasMm == null)
            {
                MostrarEstado("Seleccioná una barra primero.");
                return;
            }
            System.Windows.Controls.TextBox[] campos = Campos();
            for (int i = 0; i < 6; i++)
                campos[i].Text = ArmadurasPrecisas.Num(_estado.DistanciasMm[i]);
        }

        private void BtnReacomodar_Click(object sender, RoutedEventArgs e)
        {
            if (_estado == null || _estado.RebarUniqueId == null)
            {
                MostrarEstado("Seleccioná una barra en Revit.");
                return;
            }

            System.Windows.Controls.TextBox[] campos = Campos();
            double?[] objetivo = new double?[6];
            for (int i = 0; i < 6; i++)
            {
                if (!ValidacionCampos.Comprobar(campos[i]))
                    return;
                double valor;
                if (ValidacionCampos.TryLeerNumero(campos[i].Text, out valor))
                    objetivo[i] = valor;
            }

            string rebar = _estado.RebarUniqueId;
            Ejecutar(app => ArmadurasPrecisas.Reacomodar(app, rebar, objetivo));
        }

        private System.Windows.Controls.TextBox[] Campos()
        {
            return new[] { TxtMenosX, TxtMasX, TxtMenosY, TxtMasY, TxtAbajo, TxtArriba };
        }

        private System.Windows.Controls.TextBlock[] Etiquetas()
        {
            return new[] { LblMenosX, LblMasX, LblMenosY, LblMasY, LblAbajo, LblArriba };
        }

        // ----- Utilidades -----

        /// <summary>Ejecuta la acción en Revit, muestra el resultado y relee la selección.</summary>
        private void Ejecutar(Func<UIApplication, string> accion)
        {
            MostrarEstado("Aplicando...");
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                string mensaje;
                try
                {
                    mensaje = accion(uiApplication);
                }
                catch (Exception ex)
                {
                    RegistroErrores.Registrar("WPF 6: armaduras", ex);
                    mensaje = "No se pudo aplicar: " + ex.Message;
                    AvisosRevit.Mostrar("Armaduras", "No se pudo aplicar", ex.Message);
                }

                EstadoBarra estado = ArmadurasPrecisas.LeerBarraSeleccionada(uiApplication);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    MostrarBarra(estado);
                    MostrarEstado(mensaje);
                }));
            });
        }

        private void MostrarEstado(string texto)
        {
            if (TxtEstado != null)
                TxtEstado.Text = texto ?? "";
        }
    }
}
