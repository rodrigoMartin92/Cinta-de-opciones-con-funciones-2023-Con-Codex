using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Un elemento de una lista desplegable (tipo de barra, tipo de gancho).</summary>
    internal sealed class OpcionArmadura
    {
        internal string UniqueId { get; set; }
        internal string Nombre { get; set; }
        public override string ToString() { return Nombre; }
    }

    /// <summary>Listas que el WPF 6 necesita para crear estribos.</summary>
    internal sealed class ListasArmaduras
    {
        internal List<OpcionArmadura> TiposBarra = new List<OpcionArmadura>();
        internal List<OpcionArmadura> TiposGancho = new List<OpcionArmadura>();
        internal int IndiceGanchoSugerido;
        internal string Error;
    }

    /// <summary>Datos que el usuario carga para crear estribos (longitudes en mm).</summary>
    internal sealed class ConfiguracionEstribos
    {
        internal string TipoBarraUniqueId;
        internal string TipoGanchoUniqueId;   // null = sin gancho
        internal double DistanciaCaraEjeMm;   // cara exterior del anfitrión -> eje de la barra
        internal double SeparacionMm;
        internal double ArranqueInferiorMm;   // cara inferior -> primer estribo
        internal double ArranqueSuperiorMm;   // último estribo -> cara superior
        internal bool InvertirGanchos;
    }

    /// <summary>
    /// Barra seleccionada y sus distancias (eje de la barra -> cara del anfitrión), en mm,
    /// medidas en los ejes locales del anfitrión. Orden: −X, +X, −Y, +Y, abajo, arriba.
    /// </summary>
    internal sealed class EstadoBarra
    {
        internal string Descripcion = "";
        internal string RebarUniqueId;
        internal double[] DistanciasMm;
        internal string Ejes = "";
    }

    /// <summary>
    /// Herramientas del WPF 6: crear estribos en columnas rectangulares a una distancia
    /// exacta de la cara al eje de la barra, y medir/reacomodar barras existentes.
    /// Todo se calcula en los ejes locales del anfitrión, así que sirve con columnas rotadas.
    /// Debe llamarse en contexto de la API (desde RequestHandler).
    /// </summary>
    internal static class ArmadurasPrecisas
    {
        private const string Titulo = "Armaduras";
        private const double ToleranciaMm = 0.5;

        internal static readonly string[] NombresCaras =
        {
            "cara −X", "cara +X", "cara −Y", "cara +Y", "cara inferior", "cara superior"
        };

        // ----------------------------------------------------------------- Listas

        internal static ListasArmaduras LeerListas(UIApplication uiApplication)
        {
            ListasArmaduras listas = new ListasArmaduras();
            Document doc = uiApplication.ActiveUIDocument.Document;

            listas.TiposBarra = new FilteredElementCollector(doc)
                .OfClass(typeof(RebarBarType))
                .Cast<RebarBarType>()
                .Select(t => new OpcionArmadura
                {
                    UniqueId = t.UniqueId,
                    Nombre = t.Name + " (Ø " + Num(Mm(DiametroBarra(t))) + " mm)"
                })
                .OrderBy(o => o.Nombre, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            listas.TiposGancho.Add(new OpcionArmadura { UniqueId = null, Nombre = "Sin gancho" });
            listas.TiposGancho.AddRange(new FilteredElementCollector(doc)
                .OfClass(typeof(RebarHookType))
                .Cast<RebarHookType>()
                .Select(t => new OpcionArmadura { UniqueId = t.UniqueId, Nombre = t.Name })
                .OrderBy(o => o.Nombre, StringComparer.CurrentCultureIgnoreCase));

            // Sugerencia: el gancho de estribo de 135° si el proyecto lo tiene.
            listas.IndiceGanchoSugerido = 0;
            for (int i = 1; i < listas.TiposGancho.Count; i++)
            {
                string nombre = listas.TiposGancho[i].Nombre.ToLowerInvariant();
                if (nombre.Contains("135") && (nombre.Contains("estribo") || nombre.Contains("stirrup") || nombre.Contains("tie")))
                {
                    listas.IndiceGanchoSugerido = i;
                    break;
                }
            }

            if (listas.TiposBarra.Count == 0)
                listas.Error = "El proyecto no tiene tipos de barra. Cargalos desde una plantilla estructural.";
            return listas;
        }

        // ----------------------------------------------------------------- Estribos

        /// <summary>Crea estribos en cada columna rectangular seleccionada.</summary>
        internal static string CrearEstribosEnColumnas(UIApplication uiApplication, ConfiguracionEstribos cfg)
        {
            UIDocument uidoc = uiApplication.ActiveUIDocument;
            Document doc = uidoc.Document;

            RebarBarType tipoBarra = doc.GetElement(cfg.TipoBarraUniqueId ?? "") as RebarBarType;
            if (tipoBarra == null)
                return "Elegí un tipo de barra.";
            RebarHookType tipoGancho = String.IsNullOrEmpty(cfg.TipoGanchoUniqueId)
                ? null
                : doc.GetElement(cfg.TipoGanchoUniqueId) as RebarHookType;

            List<FamilyInstance> columnas = uidoc.Selection.GetElementIds()
                .Select(id => doc.GetElement(id))
                .OfType<FamilyInstance>()
                .Where(e => e.Category != null && e.Category.Id.Equals(new ElementId(BuiltInCategory.OST_StructuralColumns)))
                .ToList();
            if (columnas.Count == 0)
                return "Seleccioná una o más columnas estructurales en Revit.";

            double diametro = DiametroBarra(tipoBarra);
            double distancia = Pies(cfg.DistanciaCaraEjeMm);
            double separacion = Pies(cfg.SeparacionMm);
            double arranqueInf = Pies(cfg.ArranqueInferiorMm);
            double arranqueSup = Pies(cfg.ArranqueSuperiorMm);

            if (distancia <= diametro / 2.0)
                return "La distancia cara–eje (" + Num(cfg.DistanciaCaraEjeMm) + " mm) tiene que ser mayor que el radio de la barra ("
                    + Num(Mm(diametro) / 2.0) + " mm); si no, la barra queda fuera de la columna.";

            // Lado izquierdo de un contorno antihorario (mirando desde +Z) = interior del estribo.
            RebarHookOrientation orientacion = cfg.InvertirGanchos ? RebarHookOrientation.Right : RebarHookOrientation.Left;

            List<string> problemas = new List<string>();
            int creados = 0;
            int barras = 0;

            using (Transaction t = new Transaction(doc, "Crear estribos en columnas"))
            {
                t.Start();
                foreach (FamilyInstance columna in columnas)
                {
                    string nombre = Nombre(columna);
                    try
                    {
                        string motivo;
                        if (!EsAnfitrionValido(columna, out motivo))
                        {
                            problemas.Add(nombre + ": " + motivo);
                            continue;
                        }

                        Transform marco = columna.GetTransform();
                        if (!marco.BasisZ.Normalize().IsAlmostEqualTo(XYZ.BasisZ))
                        {
                            problemas.Add(nombre + ": la columna está inclinada; la v1 solo arma columnas verticales.");
                            continue;
                        }

                        CajaLocal caja = CajaEnMarco(columna, marco);
                        if (caja == null)
                        {
                            problemas.Add(nombre + ": no se pudo leer su geometría.");
                            continue;
                        }
                        if (caja.Volumen < 0.9 * caja.VolumenCaja)
                        {
                            problemas.Add(nombre + ": la sección no es rectangular (circular u otra forma); la v1 solo arma secciones rectangulares.");
                            continue;
                        }

                        double ancho = caja.Max.X - caja.Min.X;
                        double prof = caja.Max.Y - caja.Min.Y;
                        double alto = caja.Max.Z - caja.Min.Z;
                        if (ancho - 2 * distancia < 2 * diametro || prof - 2 * distancia < 2 * diametro)
                        {
                            problemas.Add(nombre + ": con " + Num(cfg.DistanciaCaraEjeMm) + " mm a cada cara el estribo no entra en una sección de "
                                + Num(Mm(ancho)) + " × " + Num(Mm(prof)) + " mm.");
                            continue;
                        }

                        double largoReparto = alto - arranqueInf - arranqueSup;
                        if (largoReparto < 0)
                        {
                            problemas.Add(nombre + ": los arranques suman más que la altura de la columna (" + Num(Mm(alto)) + " mm).");
                            continue;
                        }

                        double z = caja.Min.Z + arranqueInf;
                        XYZ p0 = marco.OfPoint(new XYZ(caja.Min.X + distancia, caja.Min.Y + distancia, z));
                        XYZ p1 = marco.OfPoint(new XYZ(caja.Max.X - distancia, caja.Min.Y + distancia, z));
                        XYZ p2 = marco.OfPoint(new XYZ(caja.Max.X - distancia, caja.Max.Y - distancia, z));
                        XYZ p3 = marco.OfPoint(new XYZ(caja.Min.X + distancia, caja.Max.Y - distancia, z));
                        List<Curve> curvas = new List<Curve>
                        {
                            Line.CreateBound(p0, p1),
                            Line.CreateBound(p1, p2),
                            Line.CreateBound(p2, p3),
                            Line.CreateBound(p3, p0)
                        };

                        Rebar estribo = Rebar.CreateFromCurves(
                            doc, RebarStyle.StirrupTie, tipoBarra, tipoGancho, tipoGancho,
                            columna, marco.BasisZ, curvas, orientacion, orientacion, true, true);
                        if (estribo == null)
                        {
                            problemas.Add(nombre + ": Revit no pudo crear el estribo con esas curvas.");
                            continue;
                        }

                        RebarShapeDrivenAccessor acceso = estribo.GetShapeDrivenAccessor();
                        if (largoReparto >= separacion && separacion > 0)
                            acceso.SetLayoutAsMaximumSpacing(separacion, largoReparto, true, true, true);
                        else
                            acceso.SetLayoutAsSingle();

                        creados++;
                        barras += estribo.NumberOfBarPositions;
                    }
                    catch (Exception ex)
                    {
                        RegistroErrores.Registrar("WPF 6: crear estribos en " + nombre, ex);
                        problemas.Add(nombre + ": " + ex.Message);
                    }
                }

                if (creados > 0)
                    t.Commit();
                else
                    t.RollBack();
            }

            AvisosRevit.Mostrar(Titulo, "Algunas columnas no se armaron", problemas);
            return creados == 0
                ? "No se creó ningún estribo."
                : "Se armaron " + creados + " columna(s), " + barras + " estribo(s) en total, a "
                    + Num(cfg.DistanciaCaraEjeMm) + " mm de la cara al eje." + (problemas.Count > 0 ? " Ver el aviso." : "");
        }

        // ----------------------------------------------------------------- Medir / reacomodar

        /// <summary>Lee la barra seleccionada y sus distancias a las caras del anfitrión.</summary>
        internal static EstadoBarra LeerBarraSeleccionada(UIApplication uiApplication)
        {
            EstadoBarra estado = new EstadoBarra();
            UIDocument uidoc = uiApplication.ActiveUIDocument;
            if (uidoc == null)
            {
                estado.Descripcion = "Abrí un documento.";
                return estado;
            }
            Document doc = uidoc.Document;

            List<Rebar> barras = uidoc.Selection.GetElementIds()
                .Select(id => doc.GetElement(id))
                .OfType<Rebar>()
                .ToList();
            if (barras.Count != 1)
            {
                estado.Descripcion = barras.Count == 0
                    ? "Seleccioná una barra (o un conjunto de barras) en Revit."
                    : "Seleccioná una sola barra; hay " + barras.Count + ".";
                return estado;
            }

            Rebar barra = barras[0];
            string motivo;
            Element anfitrion;
            Transform marco;
            CajaLocal cajaAnfitrion;
            CajaLocal cajaBarra;
            if (!Medir(barra, out anfitrion, out marco, out cajaAnfitrion, out cajaBarra, out motivo))
            {
                estado.Descripcion = Nombre(barra) + ": " + motivo;
                return estado;
            }

            estado.RebarUniqueId = barra.UniqueId;
            estado.DistanciasMm = Distancias(cajaAnfitrion, cajaBarra);
            estado.Descripcion = Nombre(barra) + " (" + barra.NumberOfBarPositions + " barra(s)) en " + Nombre(anfitrion) + ".";
            estado.Ejes = anfitrion is Wall
                ? "Ejes locales del muro: X a lo largo del muro, Y hacia su cara exterior."
                : (anfitrion is FamilyInstance
                    ? "Ejes locales de la familia (los de la columna o viga, aunque esté rotada)."
                    : "Ejes del proyecto (X, Y, Z).");
            return estado;
        }

        /// <summary>
        /// Mueve la barra para que quede a las distancias pedidas (null = no cambia).
        /// Orden de los valores: −X, +X, −Y, +Y, abajo, arriba (mm, eje de la barra -> cara).
        /// </summary>
        internal static string Reacomodar(UIApplication uiApplication, string rebarUniqueId, double?[] objetivoMm)
        {
            Document doc = uiApplication.ActiveUIDocument.Document;
            Rebar barra = doc.GetElement(rebarUniqueId ?? "") as Rebar;
            if (barra == null)
                return "Seleccioná una barra en Revit.";

            Element anfitrion;
            Transform marco;
            CajaLocal cajaAnfitrion;
            CajaLocal cajaBarra;
            string motivo;
            if (!Medir(barra, out anfitrion, out marco, out cajaAnfitrion, out cajaBarra, out motivo))
                return Nombre(barra) + ": " + motivo;

            double[] actual = Distancias(cajaAnfitrion, cajaBarra);
            double[] deltaLocalMm = new double[3];
            List<string> problemas = new List<string>();

            for (int eje = 0; eje < 3; eje++)
            {
                double? menos = Cambio(objetivoMm[2 * eje], actual[2 * eje]);
                double? mas = Cambio(objetivoMm[2 * eje + 1], actual[2 * eje + 1]);
                if (menos == null && mas == null)
                    continue;

                // Alejarse de la cara − es moverse en +; acercarse a la cara + también.
                double? desdeMenos = menos.HasValue ? menos.Value - actual[2 * eje] : (double?)null;
                double? desdeMas = mas.HasValue ? actual[2 * eje + 1] - mas.Value : (double?)null;

                if (desdeMenos.HasValue && desdeMas.HasValue && Math.Abs(desdeMenos.Value - desdeMas.Value) > ToleranciaMm)
                {
                    problemas.Add("Eje " + "XYZ"[eje] + ": con las dos distancias que pediste la barra tendría que cambiar de tamaño ("
                        + Num(Math.Abs(desdeMenos.Value - desdeMas.Value)) + " mm). En esta versión solo se mueve; dejá vacía una de las dos.");
                    continue;
                }
                deltaLocalMm[eje] = desdeMenos ?? desdeMas.Value;
            }

            if (problemas.Count > 0)
            {
                AvisosRevit.Mostrar(Titulo, "No se movió la barra", problemas);
                return "No se movió la barra. Ver el aviso.";
            }
            if (deltaLocalMm.All(d => Math.Abs(d) < 0.001))
                return "La barra ya está a esas distancias.";

            XYZ deltaLocal = new XYZ(Pies(deltaLocalMm[0]), Pies(deltaLocalMm[1]), Pies(deltaLocalMm[2]));
            XYZ deltaMundo = marco.OfVector(deltaLocal);

            using (Transaction t = new Transaction(doc, "Reacomodar armadura"))
            {
                t.Start();
                ElementTransformUtils.MoveElement(doc, barra.Id, deltaMundo);
                t.Commit();
            }

            // Verificación: las restricciones de recubrimiento de Revit pueden devolver la barra.
            CajaLocal cajaNueva = CajaBarra(barra, marco);
            if (cajaNueva != null)
            {
                double[] nuevas = Distancias(cajaAnfitrion, cajaNueva);
                for (int i = 0; i < 6; i++)
                {
                    if (objetivoMm[i].HasValue && Math.Abs(nuevas[i] - objetivoMm[i].Value) > ToleranciaMm)
                        problemas.Add(NombresCaras[i] + ": pediste " + Num(objetivoMm[i].Value) + " mm y quedó en " + Num(nuevas[i])
                            + " mm. Puede ser una restricción de recubrimiento de Revit que la retiene.");
                }
            }
            AvisosRevit.Mostrar(Titulo, "La barra no quedó exactamente donde pediste", problemas);

            return "Barra movida " + Num(deltaLocalMm[0]) + " / " + Num(deltaLocalMm[1]) + " / " + Num(deltaLocalMm[2])
                + " mm (X / Y / Z locales)." + (problemas.Count > 0 ? " Ver el aviso." : "");
        }

        // ----------------------------------------------------------------- Geometría

        /// <summary>Caja (mín/máx) en un sistema local, y el volumen sólido real.</summary>
        private sealed class CajaLocal
        {
            internal XYZ Min;
            internal XYZ Max;
            internal double Volumen;
            internal double VolumenCaja
            {
                get { return (Max.X - Min.X) * (Max.Y - Min.Y) * (Max.Z - Min.Z); }
            }
        }

        private static bool Medir(Rebar barra, out Element anfitrion, out Transform marco,
            out CajaLocal cajaAnfitrion, out CajaLocal cajaBarra, out string motivo)
        {
            Document doc = barra.Document;
            anfitrion = doc.GetElement(barra.GetHostId());
            marco = null;
            cajaAnfitrion = null;
            cajaBarra = null;
            motivo = null;

            if (anfitrion == null)
            {
                motivo = "la barra no tiene anfitrión.";
                return false;
            }

            marco = MarcoDe(anfitrion);
            cajaAnfitrion = CajaEnMarco(anfitrion, marco);
            if (cajaAnfitrion == null)
            {
                motivo = "no se pudo leer la geometría de " + Nombre(anfitrion) + ".";
                return false;
            }
            cajaBarra = CajaBarra(barra, marco);
            if (cajaBarra == null)
            {
                motivo = "no se pudo leer el eje de la barra.";
                return false;
            }
            return true;
        }

        /// <summary>Sistema de ejes en el que se miden las distancias.</summary>
        private static Transform MarcoDe(Element anfitrion)
        {
            FamilyInstance instancia = anfitrion as FamilyInstance;
            if (instancia != null)
                return instancia.GetTransform();

            Wall muro = anfitrion as Wall;
            if (muro != null)
            {
                LocationCurve ubicacion = muro.Location as LocationCurve;
                Line linea = ubicacion != null ? ubicacion.Curve as Line : null;
                if (linea != null)
                {
                    XYZ x = linea.Direction.Normalize();
                    XYZ z = XYZ.BasisZ;
                    XYZ y = z.CrossProduct(x).Normalize();
                    // Que +Y apunte hacia la cara exterior del muro; se invierten X e Y
                    // juntos para que Z siga hacia arriba.
                    if (y.DotProduct(muro.Orientation) < 0)
                    {
                        y = y.Negate();
                        x = x.Negate();
                    }
                    Transform t = Transform.Identity;
                    t.Origin = linea.GetEndPoint(0);
                    t.BasisX = x;
                    t.BasisY = y;
                    t.BasisZ = x.CrossProduct(y).Normalize();
                    return t;
                }
            }
            return Transform.Identity;
        }

        /// <summary>Caja de los sólidos del elemento, medida en el sistema dado.</summary>
        private static CajaLocal CajaEnMarco(Element elemento, Transform marco)
        {
            Options opciones = new Options
            {
                DetailLevel = ViewDetailLevel.Fine,
                ComputeReferences = false,
                IncludeNonVisibleObjects = false
            };
            GeometryElement geometria = elemento.get_Geometry(opciones);
            if (geometria == null)
                return null;

            Transform inversa = marco.Inverse;
            Acumulador acc = new Acumulador();
            double volumen = 0;
            RecorrerSolidos(geometria, solido =>
            {
                volumen += solido.Volume;
                foreach (Edge borde in solido.Edges)
                    foreach (XYZ p in borde.Tessellate())
                        acc.Agregar(inversa.OfPoint(p));
            });

            if (!acc.TieneDatos)
                return null;
            return new CajaLocal { Min = acc.Min, Max = acc.Max, Volumen = volumen };
        }

        private static void RecorrerSolidos(GeometryElement geometria, Action<Solid> accion)
        {
            foreach (GeometryObject objeto in geometria)
            {
                Solid solido = objeto as Solid;
                if (solido != null && solido.Volume > 1e-9)
                {
                    accion(solido);
                    continue;
                }
                GeometryInstance instancia = objeto as GeometryInstance;
                if (instancia != null)
                    RecorrerSolidos(instancia.GetInstanceGeometry(), accion);
            }
        }

        /// <summary>Caja del eje de todas las barras del conjunto (sin ganchos ni radios de doblado).</summary>
        private static CajaLocal CajaBarra(Rebar barra, Transform marco)
        {
            Transform inversa = marco.Inverse;
            Acumulador acc = new Acumulador();
            for (int i = 0; i < barra.NumberOfBarPositions; i++)
            {
                if (!barra.DoesBarExistAtPosition(i))
                    continue;
                IList<Curve> curvas = barra.GetTransformedCenterlineCurves(
                    false, true, true, MultiplanarOption.IncludeAllMultiplanarCurves, i);
                foreach (Curve curva in curvas)
                    foreach (XYZ p in curva.Tessellate())
                        acc.Agregar(inversa.OfPoint(p));
            }
            return acc.TieneDatos ? new CajaLocal { Min = acc.Min, Max = acc.Max } : null;
        }

        /// <summary>Distancias en mm: −X, +X, −Y, +Y, abajo, arriba.</summary>
        private static double[] Distancias(CajaLocal anfitrion, CajaLocal barra)
        {
            return new[]
            {
                Mm(barra.Min.X - anfitrion.Min.X),
                Mm(anfitrion.Max.X - barra.Max.X),
                Mm(barra.Min.Y - anfitrion.Min.Y),
                Mm(anfitrion.Max.Y - barra.Max.Y),
                Mm(barra.Min.Z - anfitrion.Min.Z),
                Mm(anfitrion.Max.Z - barra.Max.Z)
            };
        }

        private sealed class Acumulador
        {
            private double _minX = double.MaxValue, _minY = double.MaxValue, _minZ = double.MaxValue;
            private double _maxX = double.MinValue, _maxY = double.MinValue, _maxZ = double.MinValue;
            internal bool TieneDatos;

            internal void Agregar(XYZ p)
            {
                TieneDatos = true;
                _minX = Math.Min(_minX, p.X); _minY = Math.Min(_minY, p.Y); _minZ = Math.Min(_minZ, p.Z);
                _maxX = Math.Max(_maxX, p.X); _maxY = Math.Max(_maxY, p.Y); _maxZ = Math.Max(_maxZ, p.Z);
            }

            internal XYZ Min { get { return new XYZ(_minX, _minY, _minZ); } }
            internal XYZ Max { get { return new XYZ(_maxX, _maxY, _maxZ); } }
        }

        // ----------------------------------------------------------------- Utilidades

        private static bool EsAnfitrionValido(Element elemento, out string motivo)
        {
            motivo = null;
            RebarHostData datos = RebarHostData.GetRebarHostData(elemento);
            if (datos == null || !datos.IsValidHost())
            {
                motivo = "Revit no la acepta como anfitrión de armaduras (revisá que tenga material de hormigón y sea estructural).";
                return false;
            }
            return true;
        }

        /// <summary>Diámetro nominal de la barra (unidades internas).</summary>
        private static double DiametroBarra(RebarBarType tipo)
        {
            Parameter p = tipo.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER);
            return p != null ? p.AsDouble() : 0;
        }

        /// <summary>null si el campo está vacío o coincide con el valor actual.</summary>
        private static double? Cambio(double? objetivo, double actual)
        {
            if (!objetivo.HasValue || Math.Abs(objetivo.Value - actual) < 0.01)
                return null;
            return objetivo;
        }

        private static string Nombre(Element e)
        {
            return (e.Name ?? "") + " [" + e.Id.ToString() + "]";
        }

        private static double Mm(double pies) { return UnitUtils.ConvertFromInternalUnits(pies, UnitTypeId.Millimeters); }
        private static double Pies(double mm) { return UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters); }

        internal static string Num(double valor)
        {
            return valor.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
