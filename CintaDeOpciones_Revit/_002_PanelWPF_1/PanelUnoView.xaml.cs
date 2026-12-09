using Autodesk.Revit.UI;
using System.Windows;
using System.Windows.Controls;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._004_ExternalEvents;

namespace CintaDeOpciones_Revit._002_PanelWPF_1
{
    /// <summary>
    /// Vista WPF del primer panel. Revit conserva esta instancia como contenido
    /// de su ventana acoplable; sus controles piden trabajo mediante ExternalEvent.
    /// </summary>
    public partial class PanelUnoView : Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;

        internal PanelUnoView(RequestHandler requestHandler)
        {
            InitializeComponent();
            _requestHandler = requestHandler;
        }

        /// <summary>
        /// Revit llama este método al registrar el panel para conocer el control
        /// WPF que debe alojar y su posición inicial.
        /// </summary>
        public void SetupDockablePane(DockablePaneProviderData data)
        {
            data.FrameworkElement = this;
            data.InitialState = new DockablePaneState
            {
                DockPosition = DockPosition.Tabbed,
                TabBehind = DockablePanes.BuiltInDockablePanes.ProjectBrowser
            };
        }

        private void MostrarResumen_Click(object sender, RoutedEventArgs e)
        {
            // El clic ocurre en WPF. Encolamos la operación para que Revit la
            // ejecute en un ciclo válido de su API.
            _requestHandler.Enqueue(RequestId.MostrarResumenDocumento);
        }
    }
}
