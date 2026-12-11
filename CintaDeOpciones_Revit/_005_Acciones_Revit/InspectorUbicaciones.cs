using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Fila de la tabla de ubicación: un punto (X, Y, Z) o un valor suelto.</summary>
    public sealed class FilaUbicacion
    {
        public string Concepto { get; set; }
        public string X { get; set; }
        public string Y { get; set; }
        public string Z { get; set; }
        public string Valor { get; set; }
    }

    /// <summary>
    /// Solo lectura: describe dónde está un objeto (punto de inserción, eje, extremos,
    /// conectores, caja de límites, vértices...). Las longitudes se convierten a las unidades
    /// de longitud del proyecto y los ángulos a grados. Las coordenadas son respecto
    /// del origen interno del modelo. Debe llamarse en contexto de la API.
    /// </summary>
    internal static class InspectorUbicaciones
    {
        private const int MaximoVertices = 100;

        internal static List<FilaUbicacion> Leer(object objeto, Document document, out string unidad)
        {
            Formato f = new Formato(document);
            unidad = f.EtiquetaLongitud;
            List<FilaUbicacion> filas = new List<FilaUbicacion>();
            if (objeto == null)
                return filas;

            try
            {
                Element element = objeto as Element;
                if (element != null)
                    LeerElemento(element, f, filas);
                else
                    LeerObjetoGeometrico(objeto, "", f, filas);
            }
            catch (Exception ex)
            {
                filas.Add(f.Texto("Error", ex.Message));
            }

            return filas;
        }

        // ----- Elementos -----

        private static void LeerElemento(Element element, Formato f, List<FilaUbicacion> filas)
        {
            // Niveles y rejillas tienen su propia geometría de referencia.
            Level nivel = element as Level;
            if (nivel != null)
            {
                filas.Add(f.Numero("Elevación", nivel.Elevation));
                filas.Add(f.Numero("Elevación de proyecto", nivel.ProjectElevation));
            }

            Grid rejilla = element as Grid;
            if (rejilla != null)
                LeerCurva(rejilla.Curve, "Eje de rejilla", f, filas);

            ReferencePlane plano = element as ReferencePlane;
            if (plano != null)
            {
                filas.Add(f.Punto("Extremo burbuja", plano.BubbleEnd));
                filas.Add(f.Punto("Extremo libre", plano.FreeEnd));
                filas.Add(f.Direccion("Normal", plano.Normal));
            }

            LeerLocation(element, f, filas);

            FamilyInstance instancia = element as FamilyInstance;
            if (instancia != null)
                LeerInstancia(instancia, f, filas);

            // Conectores: tuberías, conductos, bandejas y familias MEP (accesorios, equipos).
            ConnectorManager conectores = null;
            MEPCurve curvaMep = element as MEPCurve;
            if (curvaMep != null)
                conectores = curvaMep.ConnectorManager;
            else if (instancia != null && instancia.MEPModel != null)
                conectores = instancia.MEPModel.ConnectorManager;
            if (conectores != null)
                LeerConectores(conectores, f, filas);

            BoundingBoxXYZ caja = element.get_BoundingBox(null);
            if (caja != null)
                LeerCaja(caja, "Caja de límites", f, filas);

            LeerVertices(element, f, filas);
        }

        private static void LeerLocation(Element element, Formato f, List<FilaUbicacion> filas)
        {
            Location ubicacion = element.Location;

            LocationPoint punto = ubicacion as LocationPoint;
            if (punto != null)
            {
                filas.Add(f.Punto("Punto de ubicación", punto.Point));
                try
                {
                    filas.Add(f.Angulo("Rotación", punto.Rotation));
                }
                catch (Exception)
                {
                    // Algunos elementos con punto no admiten rotación.
                }
            }

            LocationCurve curva = ubicacion as LocationCurve;
            if (curva != null)
                LeerCurva(curva.Curve, "Eje", f, filas);
        }

        private static void LeerInstancia(FamilyInstance instancia, Formato f, List<FilaUbicacion> filas)
        {
            Document document = instancia.Document;

            // Columnas verticales: base y tope a partir de niveles y desfases.
            bool esColumna = instancia.StructuralType == StructuralType.Column
                || (instancia.Category != null
                    && (instancia.Category.Id.IntegerValue == (int)BuiltInCategory.OST_Columns
                        || instancia.Category.Id.IntegerValue == (int)BuiltInCategory.OST_StructuralColumns));
            LocationPoint punto = instancia.Location as LocationPoint;
            if (esColumna && punto != null)
            {
                double? zBase = CotaDesdeNivel(document, instancia, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM);
                double? zTope = CotaDesdeNivel(document, instancia, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM);
                if (zBase.HasValue)
                    filas.Add(f.Punto("Eje de columna: base", new XYZ(punto.Point.X, punto.Point.Y, zBase.Value)));
                if (zTope.HasValue)
                    filas.Add(f.Punto("Eje de columna: tope", new XYZ(punto.Point.X, punto.Point.Y, zTope.Value)));
                if (zBase.HasValue && zTope.HasValue)
                    filas.Add(f.Numero("Altura de columna", zTope.Value - zBase.Value));
            }

            // Vigas: desfases de elevación de cada extremo respecto del nivel de referencia.
            if (instancia.StructuralType == StructuralType.Beam)
            {
                AgregarParametroLongitud(instancia, BuiltInParameter.STRUCTURAL_BEAM_END0_ELEVATION, "Desfase elevación inicio", f, filas);
                AgregarParametroLongitud(instancia, BuiltInParameter.STRUCTURAL_BEAM_END1_ELEVATION, "Desfase elevación fin", f, filas);
                Parameter justZ = instancia.get_Parameter(BuiltInParameter.Z_JUSTIFICATION);
                if (justZ != null && justZ.HasValue)
                    filas.Add(f.Texto("Justificación Z", justZ.AsValueString()));
            }

            // Sistema de coordenadas de la familia colocada.
            Transform transformacion = instancia.GetTransform();
            filas.Add(f.Punto("Origen de la familia", transformacion.Origin));
            filas.Add(f.Direccion("Eje X de la familia", transformacion.BasisX));
            filas.Add(f.Direccion("Eje Y de la familia", transformacion.BasisY));
            filas.Add(f.Direccion("Eje Z de la familia", transformacion.BasisZ));
            filas.Add(f.Direccion("Orientación (mano)", instancia.HandOrientation));
            filas.Add(f.Direccion("Orientación (frente)", instancia.FacingOrientation));
            if (instancia.Mirrored)
                filas.Add(f.Texto("Reflejada", "Sí"));

            Element anfitrion = instancia.Host;
            if (anfitrion != null)
                filas.Add(f.Texto("Anfitrión", anfitrion.Name + "  [" + anfitrion.Id.IntegerValue + "]"));
        }

        private static double? CotaDesdeNivel(Document document, Element element, BuiltInParameter parametroNivel, BuiltInParameter parametroDesfase)
        {
            Parameter pNivel = element.get_Parameter(parametroNivel);
            if (pNivel == null || !pNivel.HasValue)
                return null;

            Level nivel = document.GetElement(pNivel.AsElementId()) as Level;
            if (nivel == null)
                return null;

            Parameter pDesfase = element.get_Parameter(parametroDesfase);
            double desfase = pDesfase != null && pDesfase.HasValue ? pDesfase.AsDouble() : 0;
            return nivel.Elevation + desfase;
        }

        private static void AgregarParametroLongitud(Element element, BuiltInParameter id, string concepto, Formato f, List<FilaUbicacion> filas)
        {
            Parameter p = element.get_Parameter(id);
            if (p != null && p.HasValue && p.StorageType == StorageType.Double)
                filas.Add(f.Numero(concepto, p.AsDouble()));
        }

        private static void LeerConectores(ConnectorManager manager, Formato f, List<FilaUbicacion> filas)
        {
            int i = 1;
            foreach (Connector conector in manager.Connectors)
            {
                string nombre = "Conector " + i;
                try
                {
                    filas.Add(f.Punto(nombre + ": origen", conector.Origin));
                    filas.Add(f.Direccion(nombre + ": dirección", conector.CoordinateSystem.BasisZ));
                    if (conector.Shape == ConnectorProfileType.Round)
                        filas.Add(f.Numero(nombre + ": diámetro", conector.Radius * 2));
                    else if (conector.Shape == ConnectorProfileType.Rectangular || conector.Shape == ConnectorProfileType.Oval)
                        filas.Add(f.Texto(nombre + ": tamaño", f.Longitud(conector.Width) + " x " + f.Longitud(conector.Height) + " " + f.EtiquetaLongitud));
                    filas.Add(f.Texto(nombre + ": conectado", conector.IsConnected ? "Sí" : "No"));
                }
                catch (Exception ex)
                {
                    filas.Add(f.Texto(nombre, "Error: " + ex.Message));
                }
                i++;
            }
        }

        /// <summary>Vértices únicos de la geometría del elemento (hasta MaximoVertices).</summary>
        private static void LeerVertices(Element element, Formato f, List<FilaUbicacion> filas)
        {
            GeometryElement geometria;
            try
            {
                geometria = element.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine });
            }
            catch (Exception)
            {
                return;
            }
            if (geometria == null)
                return;

            List<XYZ> vertices = new List<XYZ>();
            HashSet<string> vistos = new HashSet<string>();
            int total = 0;
            JuntarVertices(geometria, vertices, vistos, ref total);
            if (total == 0)
                return;

            for (int i = 0; i < vertices.Count; i++)
                filas.Add(f.Punto("Vértice " + (i + 1), vertices[i]));
            if (total > vertices.Count)
                filas.Add(f.Texto("Vértices", "Se muestran " + vertices.Count + " de " + total + "."));
        }

        private static void JuntarVertices(GeometryElement geometria, List<XYZ> vertices, HashSet<string> vistos, ref int total)
        {
            foreach (GeometryObject objeto in geometria)
            {
                GeometryInstance instancia = objeto as GeometryInstance;
                if (instancia != null)
                {
                    // Geometría de la familia ya ubicada en coordenadas del modelo.
                    JuntarVertices(instancia.GetInstanceGeometry(), vertices, vistos, ref total);
                    continue;
                }

                Solid solido = objeto as Solid;
                if (solido != null && solido.Edges.Size > 0)
                {
                    foreach (Edge arista in solido.Edges)
                    {
                        Curve curva = arista.AsCurve();
                        AgregarVertice(curva.GetEndPoint(0), vertices, vistos, ref total);
                        AgregarVertice(curva.GetEndPoint(1), vertices, vistos, ref total);
                    }
                    continue;
                }

                Curve linea = objeto as Curve;
                if (linea != null && linea.IsBound)
                {
                    AgregarVertice(linea.GetEndPoint(0), vertices, vistos, ref total);
                    AgregarVertice(linea.GetEndPoint(1), vertices, vistos, ref total);
                }
            }
        }

        private static void AgregarVertice(XYZ p, List<XYZ> vertices, HashSet<string> vistos, ref int total)
        {
            // Se agrupan puntos que coinciden a menos de ~0,03 mm.
            string clave = Math.Round(p.X, 4) + "|" + Math.Round(p.Y, 4) + "|" + Math.Round(p.Z, 4);
            if (!vistos.Add(clave))
                return;
            total++;
            if (vertices.Count < MaximoVertices)
                vertices.Add(p);
        }

        // ----- Objetos geométricos sueltos (al navegar a una propiedad) -----

        private static void LeerObjetoGeometrico(object objeto, string prefijo, Formato f, List<FilaUbicacion> filas)
        {
            XYZ punto = objeto as XYZ;
            if (punto != null)
            {
                filas.Add(f.Punto(prefijo + "Punto", punto));
                return;
            }

            Curve curva = objeto as Curve;
            if (curva != null)
            {
                LeerCurva(curva, prefijo + "Curva", f, filas);
                return;
            }

            LocationPoint lp = objeto as LocationPoint;
            if (lp != null)
            {
                filas.Add(f.Punto("Punto de ubicación", lp.Point));
                return;
            }

            LocationCurve lc = objeto as LocationCurve;
            if (lc != null)
            {
                LeerCurva(lc.Curve, "Eje", f, filas);
                return;
            }

            Transform t = objeto as Transform;
            if (t != null)
            {
                filas.Add(f.Punto("Origen", t.Origin));
                filas.Add(f.Direccion("Eje X", t.BasisX));
                filas.Add(f.Direccion("Eje Y", t.BasisY));
                filas.Add(f.Direccion("Eje Z", t.BasisZ));
                return;
            }

            BoundingBoxXYZ caja = objeto as BoundingBoxXYZ;
            if (caja != null)
            {
                LeerCaja(caja, "Caja", f, filas);
                return;
            }

            Connector conector = objeto as Connector;
            if (conector != null)
            {
                filas.Add(f.Punto("Origen", conector.Origin));
                filas.Add(f.Direccion("Dirección", conector.CoordinateSystem.BasisZ));
            }
        }

        private static void LeerCurva(Curve curva, string nombre, Formato f, List<FilaUbicacion> filas)
        {
            if (curva == null)
                return;

            if (!curva.IsBound)
            {
                filas.Add(f.Texto(nombre, "Curva no acotada (" + curva.GetType().Name + ")"));
                return;
            }

            XYZ inicio = curva.GetEndPoint(0);
            XYZ fin = curva.GetEndPoint(1);
            filas.Add(f.Punto(nombre + ": inicio", inicio));
            filas.Add(f.Punto(nombre + ": fin", fin));
            filas.Add(f.Punto(nombre + ": punto medio", curva.Evaluate(0.5, true)));
            filas.Add(f.Numero(nombre + ": longitud", curva.Length));

            Line linea = curva as Line;
            if (linea != null)
            {
                filas.Add(f.Direccion(nombre + ": dirección", linea.Direction));
                // Pendiente respecto del plano horizontal (útil para tuberías y vigas inclinadas).
                double horizontal = Math.Sqrt(Math.Pow(fin.X - inicio.X, 2) + Math.Pow(fin.Y - inicio.Y, 2));
                filas.Add(f.Angulo(nombre + ": inclinación", Math.Atan2(fin.Z - inicio.Z, horizontal)));
                filas.Add(f.Numero(nombre + ": diferencia de cota (fin - inicio)", fin.Z - inicio.Z));
            }

            Arc arco = curva as Arc;
            if (arco != null)
            {
                filas.Add(f.Punto(nombre + ": centro", arco.Center));
                filas.Add(f.Numero(nombre + ": radio", arco.Radius));
                filas.Add(f.Direccion(nombre + ": normal", arco.Normal));
            }

            if (linea == null && arco == null)
                filas.Add(f.Texto(nombre + ": tipo", curva.GetType().Name));
        }

        private static void LeerCaja(BoundingBoxXYZ caja, string nombre, Formato f, List<FilaUbicacion> filas)
        {
            // Min y Max están en las coordenadas de la caja; Transform las lleva al modelo.
            XYZ min = caja.Transform.OfPoint(caja.Min);
            XYZ max = caja.Transform.OfPoint(caja.Max);
            filas.Add(f.Punto(nombre + ": mínimo", min));
            filas.Add(f.Punto(nombre + ": máximo", max));
            filas.Add(f.Punto(nombre + ": centro", (min + max) / 2));
            filas.Add(f.Punto(nombre + ": tamaño", caja.Max - caja.Min));
        }

        /// <summary>Convierte valores internos (pies, radianes) a texto: longitudes en mm, ángulos en grados.</summary>
        private sealed class Formato
        {
            private readonly ForgeTypeId _unidadLongitud;
            internal string EtiquetaLongitud { get; private set; }

            internal Formato(Document document)
            {
                // Todo el complemento trabaja en mm, sin importar las unidades del proyecto.
                _unidadLongitud = UnitTypeId.Millimeters;
                EtiquetaLongitud = "mm";
            }

            internal string Longitud(double pies)
            {
                return UnitUtils.ConvertFromInternalUnits(pies, _unidadLongitud).ToString("0.###", CultureInfo.CurrentCulture);
            }

            internal FilaUbicacion Punto(string concepto, XYZ p)
            {
                return new FilaUbicacion { Concepto = concepto, X = Longitud(p.X), Y = Longitud(p.Y), Z = Longitud(p.Z), Valor = "" };
            }

            /// <summary>Vector unitario: sin unidades, con más decimales.</summary>
            internal FilaUbicacion Direccion(string concepto, XYZ v)
            {
                Func<double, string> t = d => d.ToString("0.#####", CultureInfo.CurrentCulture);
                return new FilaUbicacion { Concepto = concepto, X = t(v.X), Y = t(v.Y), Z = t(v.Z), Valor = "(vector)" };
            }

            internal FilaUbicacion Numero(string concepto, double pies)
            {
                return Texto(concepto, Longitud(pies) + " " + EtiquetaLongitud);
            }

            internal FilaUbicacion Angulo(string concepto, double radianes)
            {
                return Texto(concepto, (radianes * 180.0 / Math.PI).ToString("0.###", CultureInfo.CurrentCulture) + "°");
            }

            internal FilaUbicacion Texto(string concepto, string valor)
            {
                return new FilaUbicacion { Concepto = concepto, X = "", Y = "", Z = "", Valor = valor ?? "" };
            }
        }
    }
}
