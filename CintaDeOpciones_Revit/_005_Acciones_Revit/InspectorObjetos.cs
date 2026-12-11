using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Fila de la tabla de parámetros del inspector.</summary>
    public sealed class FilaParametroInspector
    {
        public string Nombre { get; set; }
        public string Valor { get; set; }
        public string Almacenamiento { get; set; }
        public string Origen { get; set; }

        /// <summary>Objeto al que se navega con doble clic (el Parameter). Solo se usa en contexto de Revit.</summary>
        public object Destino { get; set; }
    }

    /// <summary>Fila de la tabla de propiedades y métodos del inspector.</summary>
    public sealed class FilaPropiedadInspector
    {
        public string Nombre { get; set; }
        public string Valor { get; set; }
        public string Tipo { get; set; }

        /// <summary>"→" cuando la fila se puede abrir con doble clic.</summary>
        public string Flecha { get { return Destino != null ? "→" : ""; } }

        /// <summary>Objeto al que se navega con doble clic. Solo se usa en contexto de Revit.</summary>
        public object Destino { get; set; }
    }

    /// <summary>Foto de un objeto inspeccionado: todo ya convertido a texto para la UI.</summary>
    public sealed class ResultadoInspeccion
    {
        public string Titulo { get; set; }
        public string Subtitulo { get; set; }
        public List<FilaParametroInspector> Parametros { get; set; }
        public List<FilaPropiedadInspector> Propiedades { get; set; }

        /// <summary>Ubicación y geometría (solo lectura), longitudes en mm.</summary>
        public List<FilaUbicacion> Ubicacion { get; set; }
        public string UnidadUbicacion { get; set; }
    }

    /// <summary>
    /// Inspector de objetos de la API, inspirado en la idea de RevitLookup pero escrito
    /// desde cero y más simple. Lee por reflexión las propiedades públicas y los métodos
    /// Get...() sin parámetros, los parámetros de los elementos y los ítems de las colecciones.
    /// Debe llamarse siempre en contexto de la API (desde RequestHandler).
    /// </summary>
    internal static class InspectorObjetos
    {
        // Límite de ítems que se listan de una colección, para no trabar Revit.
        private const int MaximoItemsColeccion = 500;

        // Métodos que no aportan nada o que pueden tener efectos no deseados.
        private static readonly HashSet<string> MetodosExcluidos = new HashSet<string>
        {
            "GetHashCode", "GetType", "GetEnumerator", "GetObjectData", "GetLifetimeService"
        };

        internal static ResultadoInspeccion Inspeccionar(UIApplication uiApplication, object objeto)
        {
            Document document = uiApplication.ActiveUIDocument != null ? uiApplication.ActiveUIDocument.Document : null;

            ResultadoInspeccion resultado = new ResultadoInspeccion
            {
                Titulo = Describir(objeto, document),
                Subtitulo = objeto == null ? "" : objeto.GetType().FullName,
                Parametros = new List<FilaParametroInspector>(),
                Propiedades = new List<FilaPropiedadInspector>(),
                Ubicacion = new List<FilaUbicacion>(),
                UnidadUbicacion = ""
            };

            if (objeto == null)
                return resultado;

            Element elementoUbicacion = objeto as Element;
            string unidad;
            resultado.Ubicacion = InspectorUbicaciones.Leer(
                objeto, elementoUbicacion != null ? elementoUbicacion.Document : document, out unidad);
            resultado.UnidadUbicacion = unidad;

            Element element = objeto as Element;
            if (element != null)
                resultado.Parametros = LeerParametros(element);

            // Las colecciones muestran primero sus ítems ([0], [1]...) y después sus propiedades.
            IEnumerable coleccion = objeto as IEnumerable;
            if (coleccion != null && !(objeto is string))
                resultado.Propiedades.AddRange(LeerItems(coleccion, document));

            resultado.Propiedades.AddRange(LeerPropiedadesYMetodos(objeto, document));
            return resultado;
        }

        /// <summary>Texto corto que identifica a un objeto (título, valor de una celda, etc.).</summary>
        internal static string Describir(object objeto, Document document)
        {
            if (objeto == null)
                return "<null>";

            try
            {
                Element element = objeto as Element;
                if (element != null)
                {
                    string nombre = String.IsNullOrEmpty(element.Name) ? "(sin nombre)" : element.Name;
                    return element.GetType().Name + ": " + nombre + "  [" + element.Id.IntegerValue + "]";
                }

                ElementId id = objeto as ElementId;
                if (id != null)
                {
                    if (id == ElementId.InvalidElementId)
                        return "-1 (inválido)";
                    Element referido = document != null ? document.GetElement(id) : null;
                    return referido == null
                        ? id.IntegerValue.ToString(CultureInfo.InvariantCulture)
                        : id.IntegerValue + " → " + (String.IsNullOrEmpty(referido.Name) ? referido.GetType().Name : referido.Name);
                }

                Parameter parametro = objeto as Parameter;
                if (parametro != null)
                    return "Parámetro: " + (parametro.Definition != null ? parametro.Definition.Name : "?");

                Category categoria = objeto as Category;
                if (categoria != null)
                    return "Categoría: " + categoria.Name;

                Document doc = objeto as Document;
                if (doc != null)
                    return "Documento: " + doc.Title;

                XYZ punto = objeto as XYZ;
                if (punto != null)
                    return String.Format(CultureInfo.InvariantCulture, "({0:0.####}, {1:0.####}, {2:0.####})", punto.X, punto.Y, punto.Z);

                if (objeto is string)
                    return "\"" + objeto + "\"";

                if (objeto is double)
                    return ((double)objeto).ToString("0.######", CultureInfo.InvariantCulture);

                ICollection coleccion = objeto as ICollection;
                if (coleccion != null)
                    return objeto.GetType().Name + " (" + coleccion.Count + " ítems)";

                return objeto.ToString();
            }
            catch (Exception ex)
            {
                return "Error: " + MensajeDe(ex);
            }
        }

        private static List<FilaParametroInspector> LeerParametros(Element element)
        {
            List<FilaParametroInspector> filas = new List<FilaParametroInspector>();
            AgregarParametros(element, "Ejemplar", filas);

            ElementId tipoId = element.GetTypeId();
            Element tipo = tipoId != null && tipoId != ElementId.InvalidElementId
                ? element.Document.GetElement(tipoId)
                : null;
            if (tipo != null)
                AgregarParametros(tipo, "Tipo", filas);

            return filas
                .OrderBy(f => f.Origen == "Tipo")
                .ThenBy(f => f.Nombre, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private static void AgregarParametros(Element element, string origen, List<FilaParametroInspector> filas)
        {
            foreach (Parameter p in element.Parameters)
            {
                if (p == null)
                    continue;

                filas.Add(new FilaParametroInspector
                {
                    Nombre = p.Definition != null ? p.Definition.Name : "?",
                    Valor = ValorDeParametro(p),
                    Almacenamiento = p.StorageType.ToString(),
                    Origen = origen,
                    Destino = p
                });
            }
        }

        private static string ValorDeParametro(Parameter p)
        {
            try
            {
                if (!p.HasValue)
                    return "<sin valor>";

                // Longitudes en mm, áreas en m², volúmenes en m³ (ver UnidadesAddin).
                if (p.StorageType == StorageType.Double)
                {
                    double convertido;
                    string simbolo;
                    if (UnidadesAddin.TryConvertir(p.Element.Document, p, out convertido, out simbolo))
                        return convertido.ToString("0.###", CultureInfo.CurrentCulture) + " " + simbolo;
                }

                string texto = p.AsValueString();
                if (!String.IsNullOrEmpty(texto) && p.StorageType != StorageType.String)
                    return texto;

                switch (p.StorageType)
                {
                    case StorageType.String:
                        return p.AsString() ?? "";
                    case StorageType.Integer:
                        return p.AsInteger().ToString(CultureInfo.InvariantCulture);
                    case StorageType.Double:
                        return p.AsDouble().ToString("0.######", CultureInfo.InvariantCulture) + " (interno)";
                    case StorageType.ElementId:
                        return p.AsElementId().IntegerValue.ToString(CultureInfo.InvariantCulture);
                    default:
                        return texto ?? "";
                }
            }
            catch (Exception ex)
            {
                return "Error: " + MensajeDe(ex);
            }
        }

        private static IEnumerable<FilaPropiedadInspector> LeerItems(IEnumerable coleccion, Document document)
        {
            List<FilaPropiedadInspector> filas = new List<FilaPropiedadInspector>();
            int indice = 0;

            try
            {
                foreach (object item in coleccion)
                {
                    if (indice >= MaximoItemsColeccion)
                    {
                        filas.Add(new FilaPropiedadInspector
                        {
                            Nombre = "...",
                            Valor = "Se muestran solo los primeros " + MaximoItemsColeccion + " ítems.",
                            Tipo = ""
                        });
                        break;
                    }

                    filas.Add(CrearFila("[" + indice + "]", item, item != null ? item.GetType() : typeof(object), document));
                    indice++;
                }
            }
            catch (Exception ex)
            {
                filas.Add(new FilaPropiedadInspector { Nombre = "[error]", Valor = MensajeDe(ex), Tipo = "" });
            }

            return filas;
        }

        private static IEnumerable<FilaPropiedadInspector> LeerPropiedadesYMetodos(object objeto, Document document)
        {
            Type tipo = objeto.GetType();
            List<FilaPropiedadInspector> filas = new List<FilaPropiedadInspector>();

            foreach (PropertyInfo propiedad in tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                // Se saltean los indexadores (por ejemplo Element.Geometry[Options]).
                if (!propiedad.CanRead || propiedad.GetIndexParameters().Length > 0)
                    continue;

                filas.Add(LeerMiembro(propiedad.Name, propiedad.PropertyType, () => propiedad.GetValue(objeto, null), document));
            }

            foreach (MethodInfo metodo in tipo.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (metodo.IsSpecialName
                    || metodo.IsGenericMethodDefinition
                    || metodo.ReturnType == typeof(void)
                    || metodo.GetParameters().Length > 0
                    || !metodo.Name.StartsWith("Get", StringComparison.Ordinal)
                    || MetodosExcluidos.Contains(metodo.Name))
                    continue;

                filas.Add(LeerMiembro(metodo.Name + "()", metodo.ReturnType, () => metodo.Invoke(objeto, null), document));
            }

            return filas.OrderBy(f => f.Nombre, StringComparer.CurrentCultureIgnoreCase);
        }

        private static FilaPropiedadInspector LeerMiembro(string nombre, Type tipoDeclarado, Func<object> leer, Document document)
        {
            object valor;
            try
            {
                valor = leer();
            }
            catch (Exception ex)
            {
                return new FilaPropiedadInspector
                {
                    Nombre = nombre,
                    Valor = "Error: " + MensajeDe(ex),
                    Tipo = NombreDeTipo(tipoDeclarado)
                };
            }

            return CrearFila(nombre, valor, tipoDeclarado, document);
        }

        private static FilaPropiedadInspector CrearFila(string nombre, object valor, Type tipoDeclarado, Document document)
        {
            Type tipoReal = valor != null ? valor.GetType() : tipoDeclarado;
            return new FilaPropiedadInspector
            {
                Nombre = nombre,
                Valor = Describir(valor, document),
                Tipo = NombreDeTipo(tipoReal),
                Destino = DestinoDe(valor, document)
            };
        }

        /// <summary>Devuelve el objeto al que se puede navegar, o null si el valor es simple.</summary>
        private static object DestinoDe(object valor, Document document)
        {
            if (valor == null)
                return null;

            ElementId id = valor as ElementId;
            if (id != null)
            {
                // Un ElementId válido lleva directo al elemento referido.
                if (id == ElementId.InvalidElementId || document == null)
                    return null;
                return document.GetElement(id);
            }

            Type tipo = valor.GetType();
            if (tipo.IsPrimitive || tipo.IsEnum || valor is string || valor is decimal
                || valor is DateTime || valor is Guid || valor is Type)
                return null;

            return valor;
        }

        private static string NombreDeTipo(Type tipo)
        {
            if (tipo == null)
                return "";
            if (!tipo.IsGenericType)
                return tipo.Name;

            string nombre = tipo.Name;
            int marca = nombre.IndexOf('`');
            if (marca > 0)
                nombre = nombre.Substring(0, marca);
            return nombre + "<" + String.Join(", ", tipo.GetGenericArguments().Select(t => NombreDeTipo(t))) + ">";
        }

        private static string MensajeDe(Exception ex)
        {
            TargetInvocationException tie = ex as TargetInvocationException;
            Exception real = tie != null && tie.InnerException != null ? tie.InnerException : ex;
            return real.GetType().Name + ": " + real.Message;
        }
    }
}
