using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using CintaDeOpciones_Revit._004_ExternalEvents;
using CintaDeOpciones_Revit._005_Acciones_Revit;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;

namespace CintaDeOpciones_Revit._007_PanelWPF_4
{
    /// <summary>
    /// Vista WPF del cuarto panel acoplable: planos y vistas.
    /// Igual que los otros paneles, no toca el modelo directamente: encola
    /// solicitudes en RequestHandler, que las ejecuta en contexto de Revit.
    /// </summary>
    public partial class PanelCuatroView : Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;
        private readonly DispatcherTimer _temporizadorVistas;

        // Hubo cambios en las vistas mientras el panel estaba oculto.
        private bool _recargaPendiente;

        internal PanelCuatroView(RequestHandler requestHandler)
        {
            if (requestHandler == null)
                throw new ArgumentNullException("requestHandler");

            InitializeComponent();
            _requestHandler = requestHandler;

            // Espera medio segundo sin cambios antes de recargar (una operación puede
            // disparar varios cambios seguidos).
            _temporizadorVistas = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _temporizadorVistas.Tick += (s, e) =>
            {
                _temporizadorVistas.Stop();
                CargarVistas();
            };

            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible && _recargaPendiente)
                {
                    _recargaPendiente = false;
                    ProgramarRecarga();
                }
            };
        }

        /// <summary>
        /// La llama App cuando cambia el modelo. Recarga la lista si se creó o modificó
        /// una vista, o si se borró alguna de las vistas listadas.
        /// </summary>
        internal void NotificarCambioVistas(bool afectaVistas, IList<int> borrados)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                bool recargar = afectaVistas;
                if (!recargar && borrados != null && borrados.Count > 0)
                {
                    IEnumerable<VistaResumen> actuales = LstVistas.ItemsSource as IEnumerable<VistaResumen>;
                    recargar = actuales != null && actuales.Any(v => borrados.Contains(v.Id));
                }
                if (!recargar)
                    return;

                if (!IsVisible)
                {
                    _recargaPendiente = true;
                    return;
                }
                ProgramarRecarga();
            }));
        }

        private void ProgramarRecarga()
        {
            _temporizadorVistas.Stop();
            _temporizadorVistas.Start();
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

        private void BtnCrearPlanos_Click(object sender, RoutedEventArgs e)
        {
            // Pendiente: crear planos con sus vistas y etiquetas.
        }

        // ----- 3. Vistas existentes (solo consulta por ahora) -----

        private void BtnCargarVistas_Click(object sender, RoutedEventArgs e)
        {
            CargarVistas();
        }

        /// <summary>Lee las vistas del modelo y conserva la vista elegida si sigue existiendo.</summary>
        private void CargarVistas()
        {
            MostrarEstadoVistas("Leyendo vistas...");
            int idAnterior = LstVistas.SelectedItem is VistaResumen ? ((VistaResumen)LstVistas.SelectedItem).Id : -1;

            _requestHandler.EnqueueAccion(uiApplication =>
            {
                List<VistaResumen> vistas = uiApplication.ActiveUIDocument != null
                    ? ConsultaVistas.ObtenerVistas(uiApplication.ActiveUIDocument.Document)
                    : new List<VistaResumen>();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    LstVistas.ItemsSource = vistas;
                    AplicarFiltroVistas();
                    LstVistas.SelectedItem = vistas.Find(v => v.Id == idAnterior);
                    MostrarEstadoVistas(vistas.Count + " vistas en el modelo. Elegí una para ver sus datos.");
                }));
            });
        }

        private void LstVistas_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            VistaResumen vista = LstVistas.SelectedItem as VistaResumen;
            if (vista == null)
            {
                LstDatosVista.ItemsSource = null;
                TxtVistaElegida.Text = "Elegí una vista en la lista de arriba.";
                TxtAyudaManipulacion.Text = "";
                return;
            }

            TxtVistaElegida.Text = vista.Nombre + "  (" + vista.Tipo + ")";
            TxtAyudaManipulacion.Text = vista.Manipulacion ?? "";

            int vistaId = vista.Id;
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                List<FilaUbicacion> filas;
                try
                {
                    filas = ConsultaVistas.Detalle(uiApplication.ActiveUIDocument.Document, vistaId);
                }
                catch (Exception ex)
                {
                    RegistroErrores.Registrar("WPF 4: leer los datos de la vista " + vistaId, ex);
                    filas = new List<FilaUbicacion>
                    {
                        new FilaUbicacion { Concepto = "Error", X = "", Y = "", Z = "", Valor = ex.Message }
                    };
                }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    // Si mientras tanto se eligió otra vista, se descarta esta respuesta.
                    VistaResumen actual = LstVistas.SelectedItem as VistaResumen;
                    if (actual != null && actual.Id == vistaId)
                        LstDatosVista.ItemsSource = filas;
                }));
            });
        }

        // ----- 4. Mover y rotar la vista elegida -----

        private void BtnMoverVista_Click(object sender, RoutedEventArgs e)
        {
            VistaResumen vista = VistaElegida();
            double? dx, dy, dz;
            if (vista == null
                || !LeerCampo(TxtVistaDx, "ΔX", out dx) || !LeerCampo(TxtVistaDy, "ΔY", out dy) || !LeerCampo(TxtVistaDz, "ΔZ", out dz))
                return;

            int vistaId = vista.Id;
            EjecutarManipulacion(vista.Nombre, "mover", app => ManipulacionVistas.Mover(app.ActiveUIDocument.Document, vistaId, dx ?? 0, dy ?? 0, dz ?? 0));
        }

        private void BtnRotarVista_Click(object sender, RoutedEventArgs e)
        {
            VistaResumen vista = VistaElegida();
            double? grados;
            if (vista == null || !LeerCampo(TxtVistaAngulo, "Ángulo", out grados))
                return;

            int vistaId = vista.Id;
            PlanoRotacion plano = (PlanoRotacion)Math.Max(0, CmbPlanoVista.SelectedIndex);
            EjecutarManipulacion(vista.Nombre, "rotar en el plano " + plano, app => ManipulacionVistas.Rotar(app.ActiveUIDocument.Document, vistaId, plano, grados ?? 0));
        }

        private VistaResumen VistaElegida()
        {
            VistaResumen vista = LstVistas.SelectedItem as VistaResumen;
            if (vista == null)
                MostrarEstadoManipulacion("Elegí primero una vista en la lista.");
            return vista;
        }

        /// <summary>Ejecuta en Revit (se deshace con Ctrl+Z) y muestra el resultado. La lista se recarga sola.</summary>
        private void EjecutarManipulacion(string nombreVista, string operacion, Func<UIApplication, string> accion)
        {
            MostrarEstadoManipulacion("Aplicando...");
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                string mensaje;
                try
                {
                    mensaje = accion(uiApplication);
                }
                catch (Exception ex)
                {
                    // Cartel de Revit: qué vista, qué se pidió y por qué no se puede.
                    RegistroErrores.Registrar("WPF 4: " + operacion + " la vista \"" + nombreVista + "\"", ex);
                    mensaje = "No se pudo aplicar: " + ex.Message;
                    AvisosRevit.Mostrar("Mover y rotar vistas",
                        "No se puede " + operacion + " la vista \"" + nombreVista + "\"", ex.Message);
                }
                Dispatcher.BeginInvoke(new Action(() => MostrarEstadoManipulacion(mensaje)));
            });
        }

        /// <summary>Lee un número (coma o punto decimal). Vacío devuelve null.</summary>
        private bool LeerCampo(System.Windows.Controls.TextBox campo, string nombre, out double? valor)
        {
            valor = null;
            string texto = (campo.Text ?? "").Trim();
            if (texto.Length == 0)
                return true;

            double numero;
            if (!double.TryParse(texto.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out numero))
            {
                MostrarEstadoManipulacion("El valor de " + nombre + " no es un número válido.");
                ValidacionCampos.Avisar(campo, "El valor de " + nombre + " no es un número válido.");
                return false;
            }
            valor = numero;
            return true;
        }

        private void MostrarEstadoManipulacion(string texto)
        {
            if (TxtEstadoManipulacion != null)
                TxtEstadoManipulacion.Text = texto ?? "";
        }

        private void TxtBuscarVista_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (LstVistas != null)
                AplicarFiltroVistas();
        }

        private void AplicarFiltroVistas()
        {
            ICollectionView vista = CollectionViewSource.GetDefaultView(LstVistas.ItemsSource);
            if (vista == null)
                return;

            string texto = (TxtBuscarVista.Text ?? "").Trim();
            vista.Filter = texto.Length == 0
                ? (Predicate<object>)null
                : item => item.ToString().IndexOf(texto, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private void MostrarEstadoVistas(string texto)
        {
            if (TxtEstadoVistas != null)
                TxtEstadoVistas.Text = texto ?? "";
        }
    }
}
