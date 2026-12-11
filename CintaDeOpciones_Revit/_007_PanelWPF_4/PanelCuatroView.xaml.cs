using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CintaDeOpciones_Revit._004_ExternalEvents;
using CintaDeOpciones_Revit._005_Acciones_Revit;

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

        internal PanelCuatroView(RequestHandler requestHandler)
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

        private void BtnCrearPlanos_Click(object sender, RoutedEventArgs e)
        {
            // Pendiente: crear planos con sus vistas y etiquetas.
        }

        // ----- 3. Vistas existentes (solo consulta por ahora) -----

        private void BtnCargarVistas_Click(object sender, RoutedEventArgs e)
        {
            MostrarEstadoVistas("Leyendo vistas...");
            int idAnterior = LstVistas.SelectedItem is VistaResumen ? ((VistaResumen)LstVistas.SelectedItem).Id : -1;

            _requestHandler.EnqueueAccion(uiApplication =>
            {
                List<VistaResumen> vistas = ConsultaVistas.ObtenerVistas(uiApplication.ActiveUIDocument.Document);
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
                return;
            }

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
