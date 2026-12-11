using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Categoría de modelo que tiene al menos una instancia en el documento.</summary>
    public sealed class CategoriaSeleccionable
    {
        public int Id { get; set; }
        public string Nombre { get; set; }
        public int CantidadElementos { get; set; }

        public override string ToString()
        {
            return Nombre + " (" + CantidadElementos + ")";
        }
    }

    /// <summary>
    /// Parámetro que se puede usar para filtrar. Numérico: Double o Integer (salvo Sí/No).
    /// No numérico: texto, Sí/No y referencias a otros elementos (por ejemplo el nivel).
    /// </summary>
    public sealed class ParametroFiltrable
    {
        public string Nombre { get; set; }
        public bool EsDeTipo { get; set; }
        public bool EsNumerico { get; set; }
        public string Unidad { get; set; }

        /// <summary>"Ejemplar" o "Tipo", para la columna Origen.</summary>
        public string Origen
        {
            get { return EsDeTipo ? "Tipo" : "Ejemplar"; }
        }

        /// <summary>Unidad para la columna Unidad ("texto" en los no numéricos).</summary>
        public string UnidadMostrada
        {
            get { return EsNumerico ? (Unidad ?? "") : "texto"; }
        }

        /// <summary>Clave única: el mismo nombre puede existir como parámetro de ejemplar y de tipo.</summary>
        internal string Clave
        {
            get { return (EsDeTipo ? "T|" : "E|") + Nombre; }
        }

        public override string ToString()
        {
            string texto = Nombre;
            if (EsDeTipo)
                texto += " (tipo)";
            if (!String.IsNullOrEmpty(Unidad))
                texto += " [" + Unidad + "]";
            else if (!EsNumerico)
                texto += " [texto]";
            return texto;
        }
    }

    /// <summary>Elemento de la categoría con los valores de sus parámetros.</summary>
    internal sealed class ElementoConValores
    {
        internal int Id { get; set; }
        internal string Nombre { get; set; }

        /// <summary>Valores numéricos en unidades del proyecto, por ParametroFiltrable.Clave.</summary>
        internal Dictionary<string, double> Valores { get; set; }

        /// <summary>Valores no numéricos tal como los muestra Revit, por ParametroFiltrable.Clave.</summary>
        internal Dictionary<string, string> Textos { get; set; }
    }

    /// <summary>Lo que el panel necesita saber de una categoría para filtrar.</summary>
    internal sealed class DatosCategoria
    {
        internal IList<ParametroFiltrable> Parametros { get; set; }
        internal IList<ElementoConValores> Elementos { get; set; }
    }

    /// <summary>Resultado de una selección, para mostrarlo en el panel.</summary>
    internal sealed class ResultadoSeleccion
    {
        internal bool Cancelada { get; set; }
        internal IList<ElementoSeleccionado> Elementos { get; set; }
    }

    /// <summary>Fila de la lista "Elementos seleccionados" del panel 2.</summary>
    public sealed class ElementoSeleccionado
    {
        public string Nombre { get; set; }
        public int Id { get; set; }
    }

    internal enum OperadorTexto
    {
        Contiene,
        EsIgualA,
        EmpiezaCon,
        TerminaCon,
        NoContiene,
        EsDistintoDe
    }

    /// <summary>
    /// Condición que debe cumplir un elemento: rango mínimo/máximo para parámetros
    /// numéricos, o una comparación de texto (sin distinguir mayúsculas) para los no numéricos.
    /// </summary>
    internal sealed class CriterioFiltro
    {
        internal ParametroFiltrable Parametro { get; set; }
        internal double Minimo { get; set; }
        internal double Maximo { get; set; }
        internal OperadorTexto Operador { get; set; }
        internal string Texto { get; set; }

        internal bool CumpleNumero(double valor)
        {
            return valor >= Minimo && valor <= Maximo;
        }

        internal bool CumpleTexto(string valor)
        {
            string v = (valor ?? "").Trim();
            string t = (Texto ?? "").Trim();
            StringComparison c = StringComparison.CurrentCultureIgnoreCase;

            switch (Operador)
            {
                case OperadorTexto.Contiene: return v.IndexOf(t, c) >= 0;
                case OperadorTexto.EsIgualA: return String.Equals(v, t, c);
                case OperadorTexto.EmpiezaCon: return v.StartsWith(t, c);
                case OperadorTexto.TerminaCon: return v.EndsWith(t, c);
                case OperadorTexto.NoContiene: return v.IndexOf(t, c) < 0;
                case OperadorTexto.EsDistintoDe: return !String.Equals(v, t, c);
                default: return false;
            }
        }
    }

    /// <summary>
    /// Herramienta de selección avanzada: elige elementos de una categoría según el valor
    /// de un parámetro. Adaptada del Windows Forms "Formulario_EntregaCSharpIntroduccion".
    /// Todo se ejecuta en contexto de la API (desde RequestHandler); los valores numéricos
    /// se comparan en las unidades del proyecto (mm, m², m³, etc. según el documento).
    /// </summary>
    internal static class SeleccionAvanzada
    {
        /// <summary>
        /// Categorías de modelo con instancias, ordenadas alfabéticamente.
        /// Se filtran según Category.IsCuttable: cortables, no cortables o ambas.
        /// </summary>
        internal static IList<CategoriaSeleccionable> ObtenerCategorias(
            Document document, bool incluirCortables, bool incluirNoCortables)
        {
            Dictionary<int, CategoriaSeleccionable> porId = new Dictionary<int, CategoriaSeleccionable>();

            foreach (Element element in new FilteredElementCollector(document).WhereElementIsNotElementType())
            {
                Category category = element.Category;
                if (category == null || category.CategoryType != CategoryType.Model)
                    continue;
                if (category.IsCuttable ? !incluirCortables : !incluirNoCortables)
                    continue;

                CategoriaSeleccionable categoria;
                if (!porId.TryGetValue(category.Id.IntegerValue, out categoria))
                {
                    categoria = new CategoriaSeleccionable { Id = category.Id.IntegerValue, Nombre = category.Name };
                    porId.Add(categoria.Id, categoria);
                }
                categoria.CantidadElementos++;
            }

            return porId.Values
                .OrderBy(c => c.Nombre, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Lee los parámetros (de ejemplar y de tipo) de todos los elementos de la categoría,
        /// numéricos y no numéricos, con sus valores. El panel filtra después qué mostrar.
        /// </summary>
        internal static DatosCategoria ObtenerDatosCategoria(Document document, int categoriaId)
        {
            Dictionary<string, ParametroFiltrable> parametros = new Dictionary<string, ParametroFiltrable>();
            Dictionary<int, ElementoConValores> valoresPorTipo = new Dictionary<int, ElementoConValores>();
            List<ElementoConValores> elementos = new List<ElementoConValores>();

            foreach (Element element in ElementosDeCategoria(document, null, categoriaId))
            {
                ElementoConValores datos = new ElementoConValores
                {
                    Id = element.Id.IntegerValue,
                    Nombre = NombreVisible(element),
                    Valores = new Dictionary<string, double>(),
                    Textos = new Dictionary<string, string>()
                };
                LeerParametros(document, element, false, parametros, datos);

                ElementId tipoId = element.GetTypeId();
                if (tipoId != null && tipoId != ElementId.InvalidElementId)
                {
                    ElementoConValores datosTipo;
                    if (!valoresPorTipo.TryGetValue(tipoId.IntegerValue, out datosTipo))
                    {
                        datosTipo = new ElementoConValores
                        {
                            Valores = new Dictionary<string, double>(),
                            Textos = new Dictionary<string, string>()
                        };
                        Element tipo = document.GetElement(tipoId);
                        if (tipo != null)
                            LeerParametros(document, tipo, true, parametros, datosTipo);
                        valoresPorTipo.Add(tipoId.IntegerValue, datosTipo);
                    }

                    foreach (KeyValuePair<string, double> par in datosTipo.Valores)
                        datos.Valores[par.Key] = par.Value;
                    foreach (KeyValuePair<string, string> par in datosTipo.Textos)
                        datos.Textos[par.Key] = par.Value;
                }

                elementos.Add(datos);
            }

            return new DatosCategoria
            {
                Parametros = parametros.Values
                    .OrderBy(p => p.EsDeTipo)
                    .ThenBy(p => p.Nombre, StringComparer.CurrentCultureIgnoreCase)
                    .ToList(),
                Elementos = elementos.OrderBy(e => e.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList()
            };
        }

        /// <summary>
        /// Permite elegir en pantalla (ventana o clic) y solo acepta los elementos que cumplen
        /// el filtro. Lo elegido queda seleccionado en Revit para usar las herramientas nativas.
        /// </summary>
        internal static ResultadoSeleccion SeleccionarEnPantalla(
            UIApplication uiApplication, int categoriaId, CriterioFiltro criterio)
        {
            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            Document document = uiDocument.Document;
            FiltroCriterio filtro = new FiltroCriterio(document, categoriaId, criterio);

            IList<Reference> referencias;
            try
            {
                referencias = uiDocument.Selection.PickObjects(
                    ObjectType.Element,
                    filtro,
                    "Elegí elementos (solo se aceptan los que cumplen el filtro). Terminá con Finalizar o Esc para cancelar.");
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return new ResultadoSeleccion { Cancelada = true, Elementos = new List<ElementoSeleccionado>() };
            }

            List<ElementId> ids = referencias.Select(r => r.ElementId).Distinct().ToList();
            return AplicarSeleccion(uiDocument, ids);
        }

        /// <summary>Selecciona de una vez todos los elementos de la vista activa que cumplen el filtro.</summary>
        internal static ResultadoSeleccion SeleccionarTodosEnVista(
            UIApplication uiApplication, int categoriaId, CriterioFiltro criterio)
        {
            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            Document document = uiDocument.Document;

            List<ElementId> ids = new List<ElementId>();
            foreach (Element element in ElementosDeCategoria(document, document.ActiveView, categoriaId))
            {
                if (Cumple(document, element, criterio))
                    ids.Add(element.Id);
            }

            return AplicarSeleccion(uiDocument, ids);
        }

        private static ResultadoSeleccion AplicarSeleccion(UIDocument uiDocument, IList<ElementId> ids)
        {
            uiDocument.Selection.SetElementIds(ids);

            Document document = uiDocument.Document;
            List<ElementoSeleccionado> nombres = ids
                .Select(id => document.GetElement(id))
                .Where(e => e != null)
                .Select(e => new ElementoSeleccionado { Nombre = NombreVisible(e), Id = e.Id.IntegerValue })
                .ToList();

            return new ResultadoSeleccion { Cancelada = false, Elementos = nombres };
        }

        private static IEnumerable<Element> ElementosDeCategoria(Document document, View vista, int categoriaId)
        {
            FilteredElementCollector collector = vista == null
                ? new FilteredElementCollector(document)
                : new FilteredElementCollector(document, vista.Id);

            return collector
                .OfCategoryId(new ElementId(categoriaId))
                .WhereElementIsNotElementType();
        }

        private static bool Cumple(Document document, Element element, CriterioFiltro criterio)
        {
            if (element == null || element.Category == null || criterio == null || criterio.Parametro == null)
                return false;

            ParametroFiltrable parametro = criterio.Parametro;
            Element origen = element;
            if (parametro.EsDeTipo)
            {
                ElementId tipoId = element.GetTypeId();
                origen = tipoId == null || tipoId == ElementId.InvalidElementId ? null : document.GetElement(tipoId);
                if (origen == null)
                    return false;
            }

            Parameter p = origen.LookupParameter(parametro.Nombre);
            if (p == null)
                return false;

            double valor;
            string unidad;
            if (parametro.EsNumerico)
                return TryLeerNumero(document, p, out valor, out unidad) && criterio.CumpleNumero(valor);

            string texto;
            return TryLeerTexto(p, out texto) && criterio.CumpleTexto(texto);
        }

        private static void LeerParametros(
            Document document,
            Element element,
            bool esDeTipo,
            Dictionary<string, ParametroFiltrable> parametros,
            ElementoConValores datos)
        {
            foreach (Parameter p in element.Parameters)
            {
                if (p == null || p.Definition == null)
                    continue;

                ParametroFiltrable parametro = new ParametroFiltrable
                {
                    Nombre = p.Definition.Name,
                    EsDeTipo = esDeTipo
                };

                double valor;
                string unidad;
                string texto;
                if (TryLeerNumero(document, p, out valor, out unidad))
                {
                    parametro.EsNumerico = true;
                    parametro.Unidad = unidad;
                    // Si hay dos parámetros con el mismo nombre se usa el primero,
                    // igual que LookupParameter al momento de seleccionar.
                    if (!datos.Valores.ContainsKey(parametro.Clave))
                        datos.Valores.Add(parametro.Clave, valor);
                }
                else if (TryLeerTexto(p, out texto))
                {
                    parametro.EsNumerico = false;
                    parametro.Unidad = "";
                    if (!datos.Textos.ContainsKey(parametro.Clave))
                        datos.Textos.Add(parametro.Clave, texto);
                }
                else
                {
                    continue;
                }

                if (!parametros.ContainsKey(parametro.Clave))
                    parametros.Add(parametro.Clave, parametro);
            }
        }

        /// <summary>
        /// Lee un parámetro numérico: Double (convertido a las unidades del proyecto)
        /// o Integer que no sea Sí/No.
        /// </summary>
        private static bool TryLeerNumero(Document document, Parameter parametro, out double valor, out string unidad)
        {
            valor = 0;
            unidad = "";

            if (parametro == null || !parametro.HasValue)
                return false;

            if (parametro.StorageType == StorageType.Integer)
            {
                if (EsSiNo(parametro))
                    return false;
                valor = parametro.AsInteger();
                return true;
            }

            if (parametro.StorageType != StorageType.Double)
                return false;

            // Longitudes en mm, áreas en m², volúmenes en m³ (ver UnidadesAddin).
            UnidadesAddin.TryConvertir(document, parametro, out valor, out unidad);
            return true;
        }

        /// <summary>Lee un parámetro no numérico (texto, Sí/No o referencia a elemento) como texto.</summary>
        private static bool TryLeerTexto(Parameter parametro, out string texto)
        {
            texto = null;
            if (parametro == null)
                return false;

            switch (parametro.StorageType)
            {
                case StorageType.String:
                    texto = parametro.AsString();
                    break;
                case StorageType.ElementId:
                    // AsValueString devuelve el nombre del elemento referido (nivel, fase, material...).
                    texto = parametro.AsValueString();
                    break;
                case StorageType.Integer:
                    if (!EsSiNo(parametro))
                        return false;
                    texto = parametro.AsValueString();
                    break;
                default:
                    return false;
            }

            texto = texto ?? "";
            return true;
        }

        private static bool EsSiNo(Parameter parametro)
        {
            try
            {
                ForgeTypeId spec = parametro.Definition.GetDataType();
                return spec != null && spec.Equals(SpecTypeId.Boolean.YesNo);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string NombreVisible(Element element)
        {
            string nombre = element.Name;
            return String.IsNullOrWhiteSpace(nombre) ? "(sin nombre)" : nombre;
        }

        /// <summary>Filtro de PickObjects: misma categoría y que cumpla el criterio.</summary>
        private sealed class FiltroCriterio : ISelectionFilter
        {
            private readonly Document _document;
            private readonly int _categoriaId;
            private readonly CriterioFiltro _criterio;

            internal FiltroCriterio(Document document, int categoriaId, CriterioFiltro criterio)
            {
                _document = document;
                _categoriaId = categoriaId;
                _criterio = criterio;
            }

            public bool AllowElement(Element elem)
            {
                return elem != null
                    && elem.Category != null
                    && elem.Category.Id.IntegerValue == _categoriaId
                    && Cumple(_document, elem, _criterio);
            }

            public bool AllowReference(Reference reference, XYZ position)
            {
                return false;
            }
        }
    }
}
