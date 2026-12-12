using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CintaDeOpciones_Revit._004_ExternalEvents;
using CintaDeOpciones_Revit._005_Acciones_Revit;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;

namespace CintaDeOpciones_Revit._003_PanelWPF_2
{
    /// <summary>
    /// Vista WPF del segundo panel acoplable: herramienta de selección avanzada.
    /// El panel no toca el modelo: cada lectura o selección se encola en RequestHandler,
    /// que la ejecuta en contexto de Revit, y el resultado vuelve por Dispatcher.
    /// </summary>
    public partial class PanelDosView : Page, IDockablePaneProvider
    {
        private readonly RequestHandler _requestHandler;

        // Agrupa varios cambios seguidos del modelo en una sola recarga.
        private readonly DispatcherTimer _temporizadorRecarga;

        // Datos de la categoría elegida, leídos de Revit (longitudes en mm, áreas en m², volúmenes en m³).
        private CategoriaSeleccionable _categoriaActual;
        private DatosCategoria _datosCategoria;

        // Parámetro que eligió el usuario; se vuelve a elegir después de cada recarga.
        private string _claveParametroElegido;

        // La recarga automática empieza recién después de la primera carga manual.
        private bool _categoriasCargadas;

        internal PanelDosView(RequestHandler requestHandler)
        {
            if (requestHandler == null)
                throw new ArgumentNullException("requestHandler");

            InitializeComponent();
            _requestHandler = requestHandler;

            _temporizadorRecarga = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _temporizadorRecarga.Tick += (s, e) =>
            {
                _temporizadorRecarga.Stop();
                if (_categoriasCargadas)
                    CargarCategorias();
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

        /// <summary>
        /// La llama App cuando el modelo cambia (mover, copiar, borrar, etc.) o cuando se pasa
        /// a otro documento. Recarga categorías y datos sin tener que tocar el botón.
        /// </summary>
        internal void NotificarCambioModelo()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_categoriasCargadas)
                    return;
                // Reinicia la espera: si llegan varios cambios seguidos, se recarga una sola vez.
                _temporizadorRecarga.Stop();
                _temporizadorRecarga.Start();
            }));
        }

        // ----- 1. Categorías -----

        private void BtnCargarCategorias_Click(object sender, RoutedEventArgs e)
        {
            CargarCategorias();
        }

        /// <summary>Si las categorías ya estaban cargadas, al cambiar una casilla se recarga la lista.</summary>
        private void ChkTipoCategoria_Changed(object sender, RoutedEventArgs e)
        {
            if (LstCategorias != null && LstCategorias.ItemsSource != null)
                CargarCategorias();
        }

        private void CargarCategorias()
        {
            bool incluirCortables = ChkCortables.IsChecked == true;
            bool incluirNoCortables = ChkNoCortables.IsChecked == true;

            if (!incluirCortables && !incluirNoCortables)
            {
                LstCategorias.ItemsSource = null;
                MostrarEstado("Tildá al menos una casilla: cortables, no cortables o ambas.");
                return;
            }

            _categoriasCargadas = true;
            MostrarEstado("Leyendo categorías del modelo...");
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                IList<CategoriaSeleccionable> categorias = SeleccionAvanzada.ObtenerCategorias(
                    uiApplication.ActiveUIDocument.Document, incluirCortables, incluirNoCortables);

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    int idAnterior = _categoriaActual != null ? _categoriaActual.Id : -1;
                    LstCategorias.ItemsSource = categorias;
                    // Al volver a elegir la misma categoría se releen sus parámetros y valores.
                    LstCategorias.SelectedItem = categorias.FirstOrDefault(c => c.Id == idAnterior);
                    if (LstCategorias.SelectedItem == null)
                    {
                        MostrarEstado(categorias.Count == 0
                            ? "No hay elementos de las categorías elegidas."
                            : categorias.Count + " categorías con elementos. Elegí una.");
                    }
                }));
            });
        }

        private void LstCategorias_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CategoriaSeleccionable categoria = LstCategorias.SelectedItem as CategoriaSeleccionable;
            _categoriaActual = categoria;
            _datosCategoria = null;
            LstPropiedades.ItemsSource = null;
            RefrescarElementos();

            if (categoria == null)
                return;

            MostrarEstado("Leyendo parámetros de " + categoria.Nombre + "...");
            int categoriaId = categoria.Id;
            _requestHandler.EnqueueAccion(uiApplication =>
            {
                DatosCategoria datos =
                    SeleccionAvanzada.ObtenerDatosCategoria(uiApplication.ActiveUIDocument.Document, categoriaId);

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    // Si mientras tanto se eligió otra categoría, se descarta esta respuesta.
                    if (_categoriaActual == null || _categoriaActual.Id != categoriaId)
                        return;

                    _datosCategoria = datos;
                    MostrarParametros();
                }));
            });
        }

        // ----- 2. Parámetros -----

        private void ChkTipoParametro_Changed(object sender, RoutedEventArgs e)
        {
            if (LstPropiedades != null)
                MostrarParametros();
        }

        /// <summary>Llena la lista de parámetros según las casillas numéricos / no numéricos.</summary>
        private void MostrarParametros()
        {
            if (_datosCategoria == null)
            {
                LstPropiedades.ItemsSource = null;
                return;
            }

            bool numericos = ChkNumericos.IsChecked == true;
            bool noNumericos = ChkNoNumericos.IsChecked == true;
            List<ParametroFiltrable> visibles = _datosCategoria.Parametros
                .Where(p => p.EsNumerico ? numericos : noNumericos)
                .ToList();

            string claveElegida = _claveParametroElegido;
            LstPropiedades.ItemsSource = visibles;
            LstPropiedades.SelectedItem = visibles.FirstOrDefault(p => p.Clave == claveElegida);
            _claveParametroElegido = claveElegida;

            if (!numericos && !noNumericos)
                MostrarEstado("Tildá al menos una casilla: parámetros numéricos, no numéricos o ambos.");
            else if (LstPropiedades.SelectedItem == null)
                MostrarEstado(_datosCategoria.Elementos.Count + " elementos y " + visibles.Count + " parámetros. Elegí un parámetro.");

            RefrescarElementos();
        }

        private void LstPropiedades_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ParametroFiltrable parametro = LstPropiedades.SelectedItem as ParametroFiltrable;
            if (parametro != null)
                _claveParametroElegido = parametro.Clave;

            bool esTexto = parametro != null && !parametro.EsNumerico;
            PnlRango.Visibility = esTexto ? Visibility.Collapsed : Visibility.Visible;
            PnlTexto.Visibility = esTexto ? Visibility.Visible : Visibility.Collapsed;

            if (esTexto)
            {
                TxtAyudaCondicion.Text = "No distingue mayúsculas. Podés escribir o elegir uno de los valores que existen.";
                string textoActual = CmbValorTexto.Text;
                CmbValorTexto.ItemsSource = ValoresTextoExistentes(parametro);
                CmbValorTexto.Text = textoActual;
            }
            else
            {
                TxtAyudaCondicion.Text = parametro != null && !String.IsNullOrEmpty(parametro.Unidad)
                    ? "En " + parametro.Unidad + ". Vacío = sin límite."
                    : "Longitudes en mm, áreas en m², volúmenes en m³. Vacío = sin límite.";
            }

            RefrescarElementos();
        }

        private List<string> ValoresTextoExistentes(ParametroFiltrable parametro)
        {
            if (_datosCategoria == null || parametro == null)
                return new List<string>();

            string clave = parametro.Clave;
            return _datosCategoria.Elementos
                .Select(e => e.Textos.ContainsKey(clave) ? e.Textos[clave] : null)
                .Where(t => !String.IsNullOrWhiteSpace(t))
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        // ----- 3. Condición -----

        private void TxtCondicion_TextChanged(object sender, TextChangedEventArgs e)
        {
            // Durante InitializeComponent los demás controles todavía no existen.
            if (TxtMinimo == null || TxtMaximo == null || CmbValorTexto == null || LstElementosCategoria == null)
                return;
            RefrescarElementos();
        }

        private void CmbOperador_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LstElementosCategoria == null)
                return;
            RefrescarElementos();
        }

        /// <summary>
        /// Muestra los elementos de la categoría con el valor del parámetro elegido
        /// y marca los que cumplen la condición. No consulta a Revit: usa los datos leídos.
        /// </summary>
        private void RefrescarElementos()
        {
            if (LstElementosCategoria == null)
                return;

            LstElementosCategoria.ItemsSource = null;
            if (_datosCategoria == null)
                return;

            List<FilaElementoCategoria> filas = new List<FilaElementoCategoria>();
            ParametroFiltrable parametro = LstPropiedades.SelectedItem as ParametroFiltrable;
            if (parametro == null)
            {
                foreach (ElementoConValores elemento in _datosCategoria.Elementos)
                    filas.Add(new FilaElementoCategoria { Marca = "", Nombre = elemento.Nombre, Id = elemento.Id, Valor = "" });
                LstElementosCategoria.ItemsSource = filas;
                return;
            }

            CriterioFiltro criterio;
            string error;
            bool criterioValido = TryConstruirCriterio(parametro, out criterio, out error);
            int cumplen = 0;

            foreach (ElementoConValores elemento in _datosCategoria.Elementos)
            {
                bool tieneValor;
                bool cumple = false;
                string valorTexto;

                if (parametro.EsNumerico)
                {
                    double valor;
                    tieneValor = elemento.Valores.TryGetValue(parametro.Clave, out valor);
                    cumple = tieneValor && criterioValido && criterio.CumpleNumero(valor);
                    valorTexto = tieneValor
                        ? valor.ToString("0.###", CultureInfo.CurrentCulture) + " " + parametro.Unidad
                        : "sin valor";
                }
                else
                {
                    string texto;
                    tieneValor = elemento.Textos.TryGetValue(parametro.Clave, out texto);
                    cumple = tieneValor && criterioValido && criterio.CumpleTexto(texto);
                    valorTexto = tieneValor ? "\"" + texto + "\"" : "sin valor";
                }

                if (cumple)
                    cumplen++;
                filas.Add(new FilaElementoCategoria
                {
                    Marca = cumple ? "✔" : "",
                    Nombre = elemento.Nombre,
                    Id = elemento.Id,
                    Valor = valorTexto
                });
            }

            LstElementosCategoria.ItemsSource = filas;

            MostrarEstado(criterioValido
                ? cumplen + " de " + _datosCategoria.Elementos.Count + " elementos cumplen la condición."
                : error);
        }

        // ----- 4. Selección -----

        private void BtnSeleccionarCategoria_Click(object sender, RoutedEventArgs e)
        {
            Seleccionar(true);
        }

        private void BtnSeleccionarTodos_Click(object sender, RoutedEventArgs e)
        {
            Seleccionar(false);
        }

        private void Seleccionar(bool elegirEnPantalla)
        {
            CategoriaSeleccionable categoria = _categoriaActual;
            ParametroFiltrable parametro = LstPropiedades.SelectedItem as ParametroFiltrable;
            CriterioFiltro criterio;
            string error;

            if (categoria == null)
            {
                MostrarEstado("Primero elegí una categoría.");
                return;
            }
            if (parametro == null)
            {
                MostrarEstado("Primero elegí un parámetro.");
                return;
            }
            if (!TryConstruirCriterio(parametro, out criterio, out error))
            {
                MostrarEstado(error);
                return;
            }

            MostrarEstado(elegirEnPantalla
                ? "Elegí los elementos en Revit (ventana o clic) y terminá con Finalizar."
                : "Seleccionando...");

            _requestHandler.EnqueueAccion(uiApplication =>
            {
                ResultadoSeleccion resultado = elegirEnPantalla
                    ? SeleccionAvanzada.SeleccionarEnPantalla(uiApplication, categoria.Id, criterio)
                    : SeleccionAvanzada.SeleccionarTodosEnVista(uiApplication, categoria.Id, criterio);

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (resultado.Cancelada)
                    {
                        MostrarEstado("Selección cancelada.");
                        return;
                    }

                    LstElementosSeleccionados.ItemsSource = resultado.Elementos;
                    MostrarEstado(resultado.Elementos.Count == 0
                        ? "Ningún elemento cumple el filtro" + (elegirEnPantalla ? "." : " en la vista activa.")
                        : resultado.Elementos.Count + " elementos seleccionados en Revit.");
                }));
            });
        }

        // ----- Utilidades -----

        /// <summary>Arma la condición con lo que hay escrito en el panel.</summary>
        private bool TryConstruirCriterio(ParametroFiltrable parametro, out CriterioFiltro criterio, out string error)
        {
            criterio = null;
            error = null;

            if (!parametro.EsNumerico)
            {
                criterio = new CriterioFiltro
                {
                    Parametro = parametro,
                    Operador = (OperadorTexto)Math.Max(0, CmbOperador.SelectedIndex),
                    Texto = CmbValorTexto.Text ?? ""
                };
                return true;
            }

            double minimo, maximo;
            if (!TryLeerNumero(TxtMinimo.Text, double.NegativeInfinity, out minimo))
            {
                error = "El valor mínimo no es un número válido.";
                ValidacionCampos.Avisar(TxtMinimo, error);
                return false;
            }
            if (!TryLeerNumero(TxtMaximo.Text, double.PositiveInfinity, out maximo))
            {
                error = "El valor máximo no es un número válido.";
                ValidacionCampos.Avisar(TxtMaximo, error);
                return false;
            }
            if (minimo > maximo)
            {
                error = "El mínimo es mayor que el máximo.";
                return false;
            }

            criterio = new CriterioFiltro { Parametro = parametro, Minimo = minimo, Maximo = maximo };
            return true;
        }

        /// <summary>Acepta coma o punto decimal; vacío significa sin límite.</summary>
        private static bool TryLeerNumero(string texto, double siVacio, out double valor)
        {
            valor = siVacio;
            if (String.IsNullOrWhiteSpace(texto))
                return true;

            return double.TryParse(
                texto.Trim().Replace(',', '.'),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out valor);
        }

        private void MostrarEstado(string texto)
        {
            if (TxtEstado != null)
                TxtEstado.Text = texto;
        }
    }

    /// <summary>Fila de la lista "Elementos pertenecientes a la categoría".</summary>
    public sealed class FilaElementoCategoria
    {
        public string Marca { get; set; }
        public string Nombre { get; set; }
        public int Id { get; set; }
        public string Valor { get; set; }
    }
}
