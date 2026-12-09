using Autodesk.Revit.UI;
using System.Windows;
using System.Windows.Controls;
using CintaDeOpciones_Revit._004_ExternalEvents;

namespace CintaDeOpciones_Revit._003_PanelWPF_2
{
    /// <summary>Vista WPF del segundo panel acoplable.</summary>
    public partial class PanelDosView : Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;

        internal PanelDosView(RequestHandler requestHandler)
        {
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

        private void MostrarCategorias_Click(object sender, RoutedEventArgs e)
        {
            // La consulta se hará en RequestHandler.Execute, dentro del contexto de Revit.
            _requestHandler.Enqueue(RequestId.MostrarCategoriasConInstancias);
        }
    }
}
