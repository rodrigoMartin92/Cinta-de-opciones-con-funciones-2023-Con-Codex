using Autodesk.Revit.UI;
using System;
using System.Windows;
using System.Windows.Controls;
using CintaDeOpciones_Revit._004_ExternalEvents;

namespace CintaDeOpciones_Revit._006_PanelWPF_3
{
    /// <summary>
    /// Vista WPF del tercer panel acoplable: generador de edificio completo.
    /// Igual que los otros paneles, no toca el modelo directamente: encola
    /// solicitudes en RequestHandler, que las ejecuta en contexto de Revit.
    /// </summary>
    public partial class PanelTresView : Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;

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

        private void BtnCrearEdificio_Click(object sender, RoutedEventArgs e)
        {
            // Pendiente: armar la solicitud con rejilla, estructura e instalaciones.
        }
    }
}
