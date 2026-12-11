using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using CintaDeOpciones_Revit._004_ExternalEvents;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._008_PanelWPF_0
{
    /// <summary>
    /// Vista WPF del panel 0: inspector de objetos de la API.
    /// Los objetos de Revit solo se leen dentro de RequestHandler (contexto de la API);
    /// el panel guarda las referencias para navegar y muestra los textos ya armados.
    /// </summary>
    public partial class PanelCeroView : Page, IDockablePaneProvider
    {
        private enum ModoApertura
        {
            Reiniciar,  // punto de partida nuevo: se borra el historial
            Entrar,     // doble clic: se agrega al historial
            Reemplazar  // Atrás o Actualizar: se vuelve a leer sin tocar el historial
        }

        private readonly RequestHandler _requestHandler;

        // Objetos visitados (el último es el actual) y sus títulos para la ruta.
        private readonly List<object> _historial = new List<object>();
        private readonly List<string> _titulos = new List<string>();

        // Agrupa varios cambios de selección seguidos en una sola inspección.
        private readonly DispatcherTimer _temporizadorSeleccion;

        internal PanelCeroView(RequestHandler requestHandler)
        {
            if (requestHandler == null)
                throw new ArgumentNullException("requestHandler");

            InitializeComponent();
            _requestHandler = requestHandler;

            _temporizadorSeleccion = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _temporizadorSeleccion.Tick += (s, e) =>
            {
                _temporizadorSeleccion.Stop();
                // Si la selección quedó vacía se deja lo último inspeccionado.
                InspeccionarSeleccion(null);
            };
        }

        /// <summary>La llama App cada vez que cambia la selección en Revit.</summary>
        internal void NotificarCambioSeleccion()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                // Si el panel está oculto no se inspecciona nada. 
                if (!IsVisible)
                    return;
                _temporizadorSeleccion.Stop();
                _temporizadorSeleccion.Start();
            }));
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

        // ----- Puntos de partida -----

        private void BtnSeleccion_Click(object sender, RoutedEventArgs e)
        {
            InspeccionarSeleccion("No hay elementos seleccionados en Revit.");
        }

        private void InspeccionarSeleccion(string mensajeSiNoHay)
        {
            Abrir(uiApplication =>
            {
                UIDocument uiDocument = uiApplication.ActiveUIDocument;
                List<Autodesk.Revit.DB.Element> elementos = uiDocument.Selection.GetElementIds()
                    .Select(id => uiDocument.Document.GetElement(id))
                    .Where(el => el != null)
                    .ToList();

                if (elementos.Count == 0)
                    return null;
                // Un elemento se abre directo; varios se muestran como lista para elegir.
                return elementos.Count == 1 ? (object)elementos[0] : elementos;
            },
            ModoApertura.Reiniciar,
            mensajeSiNoHay);
        }

        private void BtnVistaActiva_Click(object sender, RoutedEventArgs e)
        {
            Abrir(uiApplication => uiApplication.ActiveUIDocument.Document.ActiveView, ModoApertura.Reiniciar, "No hay vista activa.");
        }

        private void BtnDocumento_Click(object sender, RoutedEventArgs e)
        {
            Abrir(uiApplication => uiApplication.ActiveUIDocument.Document, ModoApertura.Reiniciar, "No hay documento activo.");
        }

        private void BtnAplicacion_Click(object sender, RoutedEventArgs e)
        {
            Abrir(uiApplication => uiApplication.Application, ModoApertura.Reiniciar, "No se pudo leer la aplicación.");
        }

        // ----- Navegación -----

        private void Lista_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            FrameworkElement origen = e.OriginalSource as FrameworkElement;
            object fila = origen != null ? origen.DataContext : null;

            object destino = null;
            FilaPropiedadInspector propiedad = fila as FilaPropiedadInspector;
            FilaParametroInspector parametro = fila as FilaParametroInspector;
            if (propiedad != null)
                destino = propiedad.Destino;
            else if (parametro != null)
                destino = parametro.Destino;

            if (destino == null)
                return;

            object capturado = destino;
            Abrir(uiApplication => capturado, ModoApertura.Entrar, "");
        }

        private void BtnAtras_Click(object sender, RoutedEventArgs e)
        {
            if (_historial.Count < 2)
                return;

            _historial.RemoveAt(_historial.Count - 1);
            _titulos.RemoveAt(_titulos.Count - 1);
            object anterior = _historial[_historial.Count - 1];
            Abrir(uiApplication => anterior, ModoApertura.Reemplazar, "");
        }

        private void BtnActualizar_Click(object sender, RoutedEventArgs e)
        {
            if (_historial.Count == 0)
                return;

            object actual = _historial[_historial.Count - 1];
            Abrir(uiApplication => actual, ModoApertura.Reemplazar, "");
        }

        /// <summary>
        /// Obtiene el objeto e inspecciona dentro del contexto de Revit; después actualiza
        /// el historial y las tablas en el hilo de la interfaz.
        /// </summary>
        private void Abrir(Func<UIApplication, object> obtenerObjeto, ModoApertura modo, string mensajeSiNoHay)
        {
            MostrarEstado("");
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                object objeto;
                ResultadoInspeccion resultado = null;
                string error = null;

                try
                {
                    objeto = obtenerObjeto(uiApplication);
                    if (objeto != null)
                        resultado = InspectorObjetos.Inspeccionar(uiApplication, objeto);
                }
                catch (Exception ex)
                {
                    // Por ejemplo, un elemento del historial que ya fue borrado.
                    objeto = null;
                    error = "No se pudo inspeccionar: " + ex.Message;
                }

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (resultado == null)
                    {
                        MostrarEstado(error ?? mensajeSiNoHay);
                        return;
                    }

                    if (modo == ModoApertura.Reiniciar)
                    {
                        _historial.Clear();
                        _titulos.Clear();
                    }

                    if (modo == ModoApertura.Reemplazar && _historial.Count > 0)
                    {
                        _historial[_historial.Count - 1] = objeto;
                        _titulos[_titulos.Count - 1] = resultado.Titulo;
                    }
                    else
                    {
                        _historial.Add(objeto);
                        _titulos.Add(resultado.Titulo);
                    }

                    MostrarResultado(resultado);
                }));
            });
        }

        private void MostrarResultado(ResultadoInspeccion resultado)
        {
            TxtTitulo.Text = resultado.Titulo;
            TxtSubtitulo.Text = resultado.Subtitulo;
            TxtRuta.Text = String.Join("  ›  ", _titulos.Select(Acortar));
            BtnAtras.IsEnabled = _historial.Count > 1;
            BtnActualizar.IsEnabled = _historial.Count > 0;

            bool hayUbicacion = resultado.Ubicacion.Count > 0;
            // La sección plegable entera se oculta cuando el objeto no tiene ubicación.
            ExpUbicacion.Visibility = hayUbicacion ? Visibility.Visible : Visibility.Collapsed;
            TxtUnidadUbicacion.Text = "Solo consulta. Longitudes en " + resultado.UnidadUbicacion
                + ", respecto del origen interno; ángulos en grados.";
            LstUbicacion.ItemsSource = resultado.Ubicacion;

            bool hayParametros = resultado.Parametros.Count > 0;
            ExpParametros.Visibility = hayParametros ? Visibility.Visible : Visibility.Collapsed;

            LstParametros.ItemsSource = resultado.Parametros;
            LstPropiedades.ItemsSource = resultado.Propiedades;
            AplicarFiltro();
        }

        // ----- Búsqueda -----

        private void TxtBuscar_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (LstParametros == null || LstPropiedades == null || LstUbicacion == null)
                return;
            AplicarFiltro();
        }

        private void AplicarFiltro()
        {
            string texto = (TxtBuscar.Text ?? "").Trim();

            ICollectionView vistaParametros = CollectionViewSource.GetDefaultView(LstParametros.ItemsSource);
            if (vistaParametros != null)
            {
                vistaParametros.Filter = texto.Length == 0
                    ? (Predicate<object>)null
                    : item => Contiene(((FilaParametroInspector)item).Nombre, texto);
            }

            ICollectionView vistaUbicacion = CollectionViewSource.GetDefaultView(LstUbicacion.ItemsSource);
            if (vistaUbicacion != null)
            {
                vistaUbicacion.Filter = texto.Length == 0
                    ? (Predicate<object>)null
                    : item => Contiene(((FilaUbicacion)item).Concepto, texto);
            }

            ICollectionView vistaPropiedades = CollectionViewSource.GetDefaultView(LstPropiedades.ItemsSource);
            if (vistaPropiedades != null)
            {
                vistaPropiedades.Filter = texto.Length == 0
                    ? (Predicate<object>)null
                    : item => Contiene(((FilaPropiedadInspector)item).Nombre, texto);
            }
        }

        private static bool Contiene(string texto, string buscado)
        {
            return texto != null && texto.IndexOf(buscado, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private static string Acortar(string texto)
        {
            return texto != null && texto.Length > 40 ? texto.Substring(0, 37) + "..." : texto;
        }

        private void MostrarEstado(string texto)
        {
            if (TxtEstado != null)
                TxtEstado.Text = texto ?? "";
        }

        private void LstPropiedades_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

        }
    }
}
