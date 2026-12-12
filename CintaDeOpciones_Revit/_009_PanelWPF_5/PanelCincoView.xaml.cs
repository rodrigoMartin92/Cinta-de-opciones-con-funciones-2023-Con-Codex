using Autodesk.Revit.UI;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CintaDeOpciones_Revit._004_ExternalEvents;
using CintaDeOpciones_Revit._005_Acciones_Revit;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;

namespace CintaDeOpciones_Revit._009_PanelWPF_5
{
    /// <summary>
    /// Vista WPF del panel 5: manipulación precisa de ubicaciones.
    /// Cada acción se encola en RequestHandler y se ejecuta en contexto de Revit,
    /// dentro de una transacción (se puede deshacer con Ctrl+Z).
    /// </summary>
    public partial class PanelCincoView : Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;
        private readonly DispatcherTimer _temporizadorSeleccion;
        private EstadoUbicacion _estado;

        internal PanelCincoView(RequestHandler requestHandler)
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
                // Si el panel está oculto no hace falta leer nada.
                if (!IsVisible)
                    return;
                _temporizadorSeleccion.Stop();
                _temporizadorSeleccion.Start();
            }));
        }

        private PuntoReferencia Referencia
        {
            get { return (PuntoReferencia)Math.Max(0, CmbReferencia.SelectedIndex); }
        }

        private void CmbReferencia_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtReferenciaActual != null && IsLoaded)
                LeerSeleccion();
        }

        private void LeerSeleccion()
        {
            PuntoReferencia referencia = Referencia;
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                EstadoUbicacion estado = UbicacionPrecisa.LeerSeleccion(uiApplication, referencia);
                Dispatcher.BeginInvoke(new Action(() => MostrarEstadoSeleccion(estado)));
            });
        }

        private void MostrarEstadoSeleccion(EstadoUbicacion estado)
        {
            _estado = estado;
            TxtUnidades.Text = "Trabaja sobre la selección actual de Revit. Distancias y coordenadas en "
                + estado.Unidad + ", respecto del origen interno (el mismo origen que usa el WPF 0).";
            TxtSeleccion.Text = estado.Descripcion;
            TxtReferenciaActual.Text = estado.Referencia != null
                ? "Referencia actual: X " + Num(estado.Referencia[0]) + "   Y " + Num(estado.Referencia[1]) + "   Z " + Num(estado.Referencia[2])
                : (estado.Cantidad > 0 ? "El primer elemento no tiene ese punto de referencia." : "");
        }

        // ----- Acciones -----

        private void BtnMoverDelta_Click(object sender, RoutedEventArgs e)
        {
            double? dx, dy, dz;
            if (!LeerCampo(TxtDx, "ΔX", out dx) || !LeerCampo(TxtDy, "ΔY", out dy) || !LeerCampo(TxtDz, "ΔZ", out dz))
                return;

            Ejecutar(app => UbicacionPrecisa.MoverPorDelta(app, dx ?? 0, dy ?? 0, dz ?? 0));
        }

        private void BtnCopiarReferencia_Click(object sender, RoutedEventArgs e)
        {
            if (_estado == null || _estado.Referencia == null)
            {
                MostrarEstado("No hay punto de referencia para copiar. Seleccioná un elemento.");
                return;
            }
            TxtX.Text = Num(_estado.Referencia[0]);
            TxtY.Text = Num(_estado.Referencia[1]);
            TxtZ.Text = Num(_estado.Referencia[2]);
        }

        private void BtnMoverACoordenada_Click(object sender, RoutedEventArgs e)
        {
            double? x, y, z;
            if (!LeerCampo(TxtX, "X", out x) || !LeerCampo(TxtY, "Y", out y) || !LeerCampo(TxtZ, "Z", out z))
                return;

            PuntoReferencia referencia = Referencia;
            Ejecutar(app => UbicacionPrecisa.MoverACoordenada(app, referencia, x, y, z));
        }

        private void BtnCopiarExtremos_Click(object sender, RoutedEventArgs e)
        {
            if (_estado == null || _estado.Inicio == null || _estado.Fin == null)
            {
                MostrarEstado("La selección no tiene un eje recto para copiar.");
                return;
            }
            TxtInicioX.Text = Num(_estado.Inicio[0]);
            TxtInicioY.Text = Num(_estado.Inicio[1]);
            TxtInicioZ.Text = Num(_estado.Inicio[2]);
            TxtFinX.Text = Num(_estado.Fin[0]);
            TxtFinY.Text = Num(_estado.Fin[1]);
            TxtFinZ.Text = Num(_estado.Fin[2]);
        }

        private void BtnAplicarExtremos_Click(object sender, RoutedEventArgs e)
        {
            double? ix, iy, iz, fx, fy, fz;
            if (!LeerCampo(TxtInicioX, "Inicio X", out ix) || !LeerCampo(TxtInicioY, "Inicio Y", out iy) || !LeerCampo(TxtInicioZ, "Inicio Z", out iz)
                || !LeerCampo(TxtFinX, "Fin X", out fx) || !LeerCampo(TxtFinY, "Fin Y", out fy) || !LeerCampo(TxtFinZ, "Fin Z", out fz))
                return;

            double?[] inicio = { ix, iy, iz };
            double?[] fin = { fx, fy, fz };
            Ejecutar(app => UbicacionPrecisa.FijarExtremos(app, inicio, fin));
        }

        private void BtnRotar_Click(object sender, RoutedEventArgs e)
        {
            double? grados;
            if (!LeerCampo(TxtAngulo, "Ángulo", out grados))
                return;

            PuntoReferencia referencia = Referencia;
            PlanoRotacion plano = (PlanoRotacion)Math.Max(0, CmbPlanoRotacion.SelectedIndex);
            Ejecutar(app => UbicacionPrecisa.Rotar(app, referencia, grados ?? 0, plano));
        }

        /// <summary>Ejecuta la acción en Revit, muestra el resultado y relee la selección.</summary>
        private void Ejecutar(Func<UIApplication, string> accion)
        {
            MostrarEstado("Aplicando...");
            PuntoReferencia referencia = Referencia;
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                string mensaje;
                try
                {
                    mensaje = accion(uiApplication);
                }
                catch (Exception ex)
                {
                    RegistroErrores.Registrar("WPF 5: ubicación precisa", ex);
                    mensaje = "No se pudo aplicar: " + ex.Message;
                    AvisosRevit.Mostrar("Ubicación precisa", "No se pudo aplicar", ex.Message);
                }

                EstadoUbicacion estado = UbicacionPrecisa.LeerSeleccion(uiApplication, referencia);
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    MostrarEstadoSeleccion(estado);
                    MostrarEstado(mensaje);
                }));
            });
        }

        // ----- Utilidades -----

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
                MostrarEstado("El valor de " + nombre + " no es un número válido.");
                ValidacionCampos.Avisar(campo, "El valor de " + nombre + " no es un número válido.");
                return false;
            }
            valor = numero;
            return true;
        }

        private static string Num(double valor)
        {
            return valor.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private void MostrarEstado(string texto)
        {
            if (TxtEstado != null)
                TxtEstado.Text = texto ?? "";
        }
    }
}
