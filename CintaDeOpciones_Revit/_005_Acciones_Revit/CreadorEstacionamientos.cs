using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Dónde va la calle troncal que une las calles de las filas.</summary>
    internal enum LadoCalleTroncal
    {
        AlFinal,
        AlInicio,
        Ninguna
    }

    /// <summary>Medidas (en mm) y opciones elegidas en el WPF 1.</summary>
    internal sealed class ConfiguracionEstacionamiento
    {
        internal double AnchoCajonMm { get; set; }
        internal double LargoCajonMm { get; set; }
        internal double AnchoCalleMm { get; set; }
        internal double AnchoTroncalMm { get; set; }
        /// <summary>False: filas paralelas al lado más largo. True: perpendiculares.</summary>
        internal bool FilasPerpendiculares { get; set; }
        internal LadoCalleTroncal Troncal { get; set; }
    }

    /// <summary>Nivel que se muestra en el combobox del WPF 1.</summary>
    internal sealed class OpcionNivelEstacionamiento
    {
        internal string UniqueId { get; set; }
        internal string Nombre { get; set; }

        public override string ToString()
        {
            return Nombre;
        }
    }

    /// <summary>
    /// Subdivide un contorno cerrado (líneas de detalle o de modelo) en cajones de
    /// estacionamiento y calles, como en el croquis de Rodrigo:
    /// fila, calle, fila, fila, calle, fila, fila, calle... y una calle troncal a lo largo
    /// de un extremo de las filas. Dibuja regiones rellenas en la vista activa:
    /// cajones en azul y circulación en rojo.
    /// La geometría se calcula en un sistema local (u = a lo largo de las filas,
    /// v = a través de las filas) alineado con el lado más largo del contorno.
    /// </summary>
    internal static class CreadorEstacionamientos
    {
        private const string Titulo = "Estacionamientos";
        private const string NombreTipoCajon = "Estacionamiento - Cajón";
        private const string NombreTipoCirculacion = "Estacionamiento - Circulación";
        private const string NombreTipoSobrante = "Estacionamiento - Espacio libre";
        private const double Tolerancia = 1e-6;

        /// <summary>Crea los estacionamientos como regiones rellenas en la vista activa.</summary>
        internal static void Ejecutar(UIApplication uiApplication, ConfiguracionEstacionamiento config)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            View vista = document.ActiveView;

            if (!(vista is ViewPlan) && !(vista is ViewDrafting))
            {
                TaskDialog.Show(Titulo, "Abrí una vista de planta (o de dibujo) antes de crear los estacionamientos: se dibujan como regiones rellenas en la vista activa.");
                return;
            }

            double cota;
            Distribucion distribucion = ObtenerDistribucion(uiApplication, config, out cota);
            if (distribucion == null)
                return;

            int cajonesCreados = 0, circulacionCreada = 0, sobranteCreado = 0, fallidos = 0;
            using (Transaction transaccion = new Transaction(document, "Crear estacionamientos (regiones)"))
            {
                transaccion.Start();

                ElementId tipoCajon = ObtenerTipoRegion(document, NombreTipoCajon, new Color(46, 117, 182));
                ElementId tipoCirculacion = ObtenerTipoRegion(document, NombreTipoCirculacion, new Color(237, 28, 36));
                ElementId tipoSobrante = ObtenerTipoRegion(document, NombreTipoSobrante, new Color(112, 173, 71));

                foreach (IList<XYZ> forma in distribucion.Sobrantes)
                {
                    if (CrearRegion(document, vista, tipoSobrante, forma, cota))
                        sobranteCreado++;
                    else
                        fallidos++;
                }

                // Primero la circulación y después los cajones, para que los cajones queden delante.
                foreach (IList<XYZ> forma in distribucion.Circulacion)
                {
                    if (CrearRegion(document, vista, tipoCirculacion, forma, cota))
                        circulacionCreada++;
                    else
                        fallidos++;
                }
                foreach (IList<XYZ> forma in distribucion.Cajones)
                {
                    if (CrearRegion(document, vista, tipoCajon, forma, cota))
                        cajonesCreados++;
                    else
                        fallidos++;
                }

                transaccion.Commit();
            }

            MostrarResumen(cajonesCreados, circulacionCreada, sobranteCreado, fallidos, null);
        }

        /// <summary>
        /// Crea los estacionamientos como suelos en el nivel elegido: un suelo por cajón y uno
        /// por tramo de circulación. Los tipos se buscan por nombre; si no existen se crean
        /// duplicando un tipo de suelo del proyecto, y si ya existen se usan y se avisa.
        /// </summary>
        internal static void EjecutarConSuelos(
            UIApplication uiApplication,
            ConfiguracionEstacionamiento config,
            string nombreTipoCajon,
            string nombreTipoCirculacion,
            string nombreTipoSobrante,
            string nivelUniqueId)
        {
            Document document = uiApplication.ActiveUIDocument.Document;

            Level nivel = String.IsNullOrEmpty(nivelUniqueId) ? null : document.GetElement(nivelUniqueId) as Level;
            if (nivel == null)
            {
                TaskDialog.Show(Titulo, "Elegí un nivel en la lista (si está vacía, apretá \"Actualizar niveles\").");
                return;
            }

            double cotaLineas;
            Distribucion distribucion = ObtenerDistribucion(uiApplication, config, out cotaLineas);
            if (distribucion == null)
                return;

            int cajonesCreados = 0, circulacionCreada = 0, sobranteCreado = 0, fallidos = 0;
            List<string> avisos = new List<string>();
            using (Transaction transaccion = new Transaction(document, "Crear estacionamientos (suelos)"))
            {
                // Los avisos de Revit por cada suelo (por ejemplo, suelos que se tocan) no interrumpen.
                FailureHandlingOptions opciones = transaccion.GetFailureHandlingOptions();
                opciones.SetFailuresPreprocessor(new OmitirAdvertencias());
                transaccion.SetFailureHandlingOptions(opciones);
                transaccion.Start();

                bool cajonExistia, circulacionExistia, sobranteExistia;
                ElementId tipoCajon = ObtenerTipoSuelo(document, nombreTipoCajon, out cajonExistia);
                ElementId tipoCirculacion = ObtenerTipoSuelo(document, nombreTipoCirculacion, out circulacionExistia);
                ElementId tipoSobrante = ObtenerTipoSuelo(document, nombreTipoSobrante, out sobranteExistia);
                if (cajonExistia)
                    avisos.Add("Ya existía un tipo de suelo llamado \"" + nombreTipoCajon + "\": se usó ese tipo para los cajones.");
                if (circulacionExistia)
                    avisos.Add("Ya existía un tipo de suelo llamado \"" + nombreTipoCirculacion + "\": se usó ese tipo para la circulación.");
                if (sobranteExistia)
                    avisos.Add("Ya existía un tipo de suelo llamado \"" + nombreTipoSobrante + "\": se usó ese tipo para el espacio libre.");

                foreach (IList<XYZ> forma in distribucion.Sobrantes)
                {
                    if (CrearSuelo(document, tipoSobrante, nivel, forma))
                        sobranteCreado++;
                    else
                        fallidos++;
                }

                foreach (IList<XYZ> forma in distribucion.Circulacion)
                {
                    if (CrearSuelo(document, tipoCirculacion, nivel, forma))
                        circulacionCreada++;
                    else
                        fallidos++;
                }
                foreach (IList<XYZ> forma in distribucion.Cajones)
                {
                    if (CrearSuelo(document, tipoCajon, nivel, forma))
                        cajonesCreados++;
                    else
                        fallidos++;
                }

                transaccion.Commit();
            }

            MostrarResumen(cajonesCreados, circulacionCreada, sobranteCreado, fallidos, avisos);
        }

        /// <summary>Niveles del proyecto ordenados por altura, para el combobox del WPF 1.</summary>
        internal static List<OpcionNivelEstacionamiento> ListarNiveles(Document document)
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .Select(l => new OpcionNivelEstacionamiento
                {
                    UniqueId = l.UniqueId,
                    Nombre = l.Name + "  ("
                        + UnitUtils.ConvertFromInternalUnits(l.Elevation, UnitTypeId.Millimeters).ToString("0", System.Globalization.CultureInfo.CurrentCulture)
                        + " mm)"
                })
                .ToList();
        }

        /// <summary>
        /// Pide (o toma de la selección) el contorno y calcula cajones y calles.
        /// Devuelve null si se canceló o si no hay nada que crear (ya se avisó al usuario).
        /// </summary>
        private static Distribucion ObtenerDistribucion(UIApplication uiApplication, ConfiguracionEstacionamiento config, out double cota)
        {
            cota = 0;
            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            Document document = uiDocument.Document;

            LineaContornoSelectionFilter filtro = new LineaContornoSelectionFilter();
            List<Curve> curvas = uiDocument.Selection.GetElementIds()
                .Select(id => document.GetElement(id))
                .Where(e => e != null && filtro.AllowElement(e))
                .Select(e => ((CurveElement)e).GeometryCurve)
                .ToList();

            if (curvas.Count == 0)
            {
                try
                {
                    IList<Reference> referencias = uiDocument.Selection.PickObjects(
                        ObjectType.Element, filtro,
                        "Seleccioná las líneas que forman el contorno del estacionamiento y pulsá Finalizar.");
                    curvas = referencias
                        .Select(r => document.GetElement(r.ElementId))
                        .Where(e => e != null && filtro.AllowElement(e))
                        .Select(e => ((CurveElement)e).GeometryCurve)
                        .ToList();
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return null;
                }
            }

            IList<BordeContorno> contorno;
            try
            {
                contorno = GeometriaContorno.CrearContornoCerrado(curvas);
            }
            catch (InvalidOperationException ex)
            {
                TaskDialog.Show(Titulo, ex.Message);
                return null;
            }

            cota = curvas[0].GetEndPoint(0).Z;
            List<XYZ> poligono = contorno.SelectMany(b => b.PuntosTeselados()).ToList();

            Distribucion distribucion = Calcular(contorno, poligono, config);
            if (distribucion.Cajones.Count == 0)
            {
                TaskDialog.Show(Titulo, "No entra ningún cajón con esas medidas dentro del contorno. Probá con otra orientación o con medidas más chicas.");
                return null;
            }
            return distribucion;
        }

        private static void MostrarResumen(int cajones, int circulacion, int sobrante, int fallidos, IList<string> avisos)
        {
            string resumen = "Se crearon " + cajones + " cajones, " + circulacion + " tramos de circulación y "
                + sobrante + " zonas de espacio libre.";
            if (fallidos > 0)
                resumen += Environment.NewLine + fallidos + " formas no se pudieron crear (quedaron anotadas en el registro de errores).";
            if (avisos != null && avisos.Count > 0)
                resumen += Environment.NewLine + Environment.NewLine + String.Join(Environment.NewLine, avisos);
            resumen += Environment.NewLine + Environment.NewLine + "Se puede deshacer con Ctrl+Z.";
            TaskDialog.Show(Titulo, resumen);
        }

        // ----- Cálculo -----

        private sealed class Distribucion
        {
            internal readonly List<IList<XYZ>> Cajones = new List<IList<XYZ>>();
            internal readonly List<IList<XYZ>> Circulacion = new List<IList<XYZ>>();
            /// <summary>Lo que queda del contorno: huecos de las filas y la franja final sin cajones.</summary>
            internal readonly List<IList<XYZ>> Sobrantes = new List<IList<XYZ>>();
        }

        /// <summary>Punto en el sistema local (u, v).</summary>
        private struct P2
        {
            internal double U;
            internal double V;
            internal P2(double u, double v) { U = u; V = v; }
        }

        private static Distribucion Calcular(IList<BordeContorno> contorno, List<XYZ> poligono, ConfiguracionEstacionamiento config)
        {
            double ancho = Mm(config.AnchoCajonMm);
            double largo = Mm(config.LargoCajonMm);
            double calle = Mm(config.AnchoCalleMm);
            double troncal = config.Troncal == LadoCalleTroncal.Ninguna ? 0.0 : Mm(config.AnchoTroncalMm);

            // Ejes locales: u a lo largo de las filas, v a través de ellas.
            BordeContorno masLargo = contorno.Where(b => !b.EsArco).OrderByDescending(b => b.Largo).FirstOrDefault()
                ?? contorno.OrderByDescending(b => b.Largo).First();
            XYZ d = new XYZ(masLargo.Fin.X - masLargo.Inicio.X, masLargo.Fin.Y - masLargo.Inicio.Y, 0).Normalize();
            XYZ ejeU = config.FilasPerpendiculares ? new XYZ(-d.Y, d.X, 0) : d;
            XYZ ejeV = new XYZ(-ejeU.Y, ejeU.X, 0);
            XYZ origen = new XYZ(poligono[0].X, poligono[0].Y, 0);

            List<P2> local = poligono.Select(p => new P2(
                (p.X - origen.X) * ejeU.X + (p.Y - origen.Y) * ejeU.Y,
                (p.X - origen.X) * ejeV.X + (p.Y - origen.Y) * ejeV.Y)).ToList();

            double uMin = local.Min(p => p.U), uMax = local.Max(p => p.U);
            double vMin = local.Min(p => p.V), vMax = local.Max(p => p.V);

            // Franja de la calle troncal y franja disponible para las filas.
            double filasU0 = uMin, filasU1 = uMax;
            if (config.Troncal == LadoCalleTroncal.AlFinal)
                filasU1 = uMax - troncal;
            else if (config.Troncal == LadoCalleTroncal.AlInicio)
                filasU0 = uMin + troncal;

            Distribucion resultado = new Distribucion();
            Func<P2, XYZ> aGlobal = p => new XYZ(
                origen.X + p.U * ejeU.X + p.V * ejeV.X,
                origen.Y + p.U * ejeU.Y + p.V * ejeV.Y,
                0);

            // Bandas desde el borde superior: fila, calle, fila, fila, calle, fila, fila...
            // Cada fila queda pegada a una calle. La segunda fila de un par solo se pone
            // si después entra otra calle que le dé acceso.
            List<double[]> filas = new List<double[]>();
            List<double[]> calles = new List<double[]>();
            double cursor = vMax;
            if (cursor - largo >= vMin - Tolerancia)
            {
                filas.Add(new[] { cursor - largo, cursor });
                cursor -= largo;
                // La fila de arriba de todo y la segunda fila de cada par necesitan una calle debajo.
                bool filaSinCalle = true;
                while (cursor - calle >= vMin - Tolerancia)
                {
                    // Una calle que no da acceso a ninguna fila nueva no se dibuja: ese espacio queda libre.
                    if (!filaSinCalle && cursor - calle - largo < vMin - Tolerancia)
                        break;
                    calles.Add(new[] { cursor - calle, cursor });
                    cursor -= calle;
                    filaSinCalle = false;
                    if (cursor - largo < vMin - Tolerancia)
                        break;
                    filas.Add(new[] { cursor - largo, cursor });
                    cursor -= largo;
                    if (cursor - largo - calle >= vMin - Tolerancia)
                    {
                        filas.Add(new[] { cursor - largo, cursor });
                        cursor -= largo;
                        filaSinCalle = true;
                    }
                }
            }

            // Cajones: rectángulos ancho x largo que quedan enteros dentro del contorno.
            // Los tramos de la fila sin cajón (seguidos se juntan) pasan a espacio libre.
            foreach (double[] fila in filas)
            {
                double inicioHueco = double.NaN;
                double u = filasU0;
                for (; u + ancho <= filasU1 + Tolerancia; u += ancho)
                {
                    List<P2> cajon = Rectangulo(u, u + ancho, fila[0], fila[1]);
                    if (RectanguloDentro(cajon, local))
                    {
                        resultado.Cajones.Add(cajon.Select(aGlobal).ToList());
                        if (!double.IsNaN(inicioHueco))
                        {
                            AgregarRecorte(resultado.Sobrantes, local, Rectangulo(inicioHueco, u, fila[0], fila[1]), aGlobal);
                            inicioHueco = double.NaN;
                        }
                    }
                    else if (double.IsNaN(inicioHueco))
                    {
                        inicioHueco = u;
                    }
                }

                // Resto de la fila hasta la calle troncal (o hasta el borde).
                double desde = double.IsNaN(inicioHueco) ? u : inicioHueco;
                if (filasU1 - desde > Tolerancia)
                    AgregarRecorte(resultado.Sobrantes, local, Rectangulo(desde, filasU1, fila[0], fila[1]), aGlobal);
            }

            // Franja final donde ya no entra otra calle con su fila.
            if (cursor - vMin > Tolerancia)
                AgregarRecorte(resultado.Sobrantes, local, Rectangulo(filasU0, filasU1, vMin, cursor), aGlobal);

            // Circulación: calles entre filas y calle troncal, recortadas al contorno.
            foreach (double[] franja in calles)
                AgregarRecorte(resultado.Circulacion, local, Rectangulo(filasU0, filasU1, franja[0], franja[1]), aGlobal);
            if (config.Troncal == LadoCalleTroncal.AlFinal)
                AgregarRecorte(resultado.Circulacion, local, Rectangulo(filasU1, uMax, vMin, vMax), aGlobal);
            else if (config.Troncal == LadoCalleTroncal.AlInicio)
                AgregarRecorte(resultado.Circulacion, local, Rectangulo(uMin, filasU0, vMin, vMax), aGlobal);

            return resultado;
        }

        private static List<P2> Rectangulo(double u0, double u1, double v0, double v1)
        {
            return new List<P2> { new P2(u0, v0), new P2(u1, v0), new P2(u1, v1), new P2(u0, v1) };
        }

        private static void AgregarRecorte(List<IList<XYZ>> destino, List<P2> poligono, List<P2> rectangulo, Func<P2, XYZ> aGlobal)
        {
            List<P2> recorte = Limpiar(RecortarConRectangulo(poligono, rectangulo));
            if (recorte.Count >= 3 && Math.Abs(Area(recorte)) > Tolerancia)
                destino.Add(recorte.Select(aGlobal).ToList());
        }

        /// <summary>El rectángulo está dentro si su centro y sus esquinas están dentro y ningún lado del contorno lo atraviesa.</summary>
        private static bool RectanguloDentro(List<P2> rect, List<P2> poligono)
        {
            P2 centro = new P2((rect[0].U + rect[2].U) / 2, (rect[0].V + rect[2].V) / 2);
            if (!PuntoDentro(centro, poligono))
                return false;

            const double margen = 1e-4;
            foreach (P2 esquina in rect)
            {
                // Se acerca un poco al centro para aceptar esquinas apoyadas en el borde.
                P2 interior = new P2(esquina.U + (centro.U - esquina.U) * margen, esquina.V + (centro.V - esquina.V) * margen);
                if (!PuntoDentro(interior, poligono))
                    return false;
            }

            for (int i = 0; i < poligono.Count; i++)
            {
                P2 a = poligono[i], b = poligono[(i + 1) % poligono.Count];
                // Un vértice del contorno dentro del cajón indica un entrante.
                if (a.U > rect[0].U + Tolerancia && a.U < rect[2].U - Tolerancia && a.V > rect[0].V + Tolerancia && a.V < rect[2].V - Tolerancia)
                    return false;
                for (int j = 0; j < 4; j++)
                {
                    if (SeCruzan(a, b, rect[j], rect[(j + 1) % 4]))
                        return false;
                }
            }
            return true;
        }

        private static bool PuntoDentro(P2 p, List<P2> poligono)
        {
            bool dentro = false;
            for (int i = 0, j = poligono.Count - 1; i < poligono.Count; j = i++)
            {
                P2 a = poligono[i], b = poligono[j];
                if ((a.V > p.V) != (b.V > p.V)
                    && p.U < (b.U - a.U) * (p.V - a.V) / (b.V - a.V) + a.U)
                    dentro = !dentro;
            }
            return dentro;
        }

        /// <summary>Cruce propio entre dos segmentos (no cuenta tocarse en un extremo ni superponerse).</summary>
        private static bool SeCruzan(P2 a, P2 b, P2 c, P2 d)
        {
            double d1 = Cruz(c, d, a), d2 = Cruz(c, d, b), d3 = Cruz(a, b, c), d4 = Cruz(a, b, d);
            return ((d1 > Tolerancia && d2 < -Tolerancia) || (d1 < -Tolerancia && d2 > Tolerancia))
                && ((d3 > Tolerancia && d4 < -Tolerancia) || (d3 < -Tolerancia && d4 > Tolerancia));
        }

        private static double Cruz(P2 o, P2 a, P2 b)
        {
            return (a.U - o.U) * (b.V - o.V) - (a.V - o.V) * (b.U - o.U);
        }

        /// <summary>Sutherland-Hodgman: parte del contorno que cae dentro del rectángulo (u0,v0)-(u1,v1).</summary>
        private static List<P2> RecortarConRectangulo(List<P2> poligono, List<P2> rect)
        {
            double u0 = rect[0].U, u1 = rect[2].U, v0 = rect[0].V, v1 = rect[2].V;
            List<P2> salida = new List<P2>(poligono);
            salida = Recortar(salida, p => p.U >= u0 - Tolerancia, (a, b) => CorteU(a, b, u0));
            salida = Recortar(salida, p => p.U <= u1 + Tolerancia, (a, b) => CorteU(a, b, u1));
            salida = Recortar(salida, p => p.V >= v0 - Tolerancia, (a, b) => CorteV(a, b, v0));
            salida = Recortar(salida, p => p.V <= v1 + Tolerancia, (a, b) => CorteV(a, b, v1));
            return salida;
        }

        private static List<P2> Recortar(List<P2> entrada, Func<P2, bool> dentro, Func<P2, P2, P2> corte)
        {
            List<P2> salida = new List<P2>();
            if (entrada.Count == 0)
                return salida;
            P2 anterior = entrada[entrada.Count - 1];
            foreach (P2 actual in entrada)
            {
                bool actualDentro = dentro(actual), anteriorDentro = dentro(anterior);
                if (actualDentro)
                {
                    if (!anteriorDentro)
                        salida.Add(corte(anterior, actual));
                    salida.Add(actual);
                }
                else if (anteriorDentro)
                {
                    salida.Add(corte(anterior, actual));
                }
                anterior = actual;
            }
            return salida;
        }

        private static P2 CorteU(P2 a, P2 b, double u)
        {
            double t = (u - a.U) / (b.U - a.U);
            return new P2(u, a.V + t * (b.V - a.V));
        }

        private static P2 CorteV(P2 a, P2 b, double v)
        {
            double t = (v - a.V) / (b.V - a.V);
            return new P2(a.U + t * (b.U - a.U), v);
        }

        /// <summary>Quita puntos repetidos y puntos alineados (Revit no acepta tramos de largo cero).</summary>
        private static List<P2> Limpiar(List<P2> puntos)
        {
            const double minimo = 0.005; // pies, ~1,5 mm
            List<P2> sinRepetidos = new List<P2>();
            foreach (P2 p in puntos)
            {
                if (sinRepetidos.Count == 0 || Distancia(sinRepetidos[sinRepetidos.Count - 1], p) > minimo)
                    sinRepetidos.Add(p);
            }
            if (sinRepetidos.Count > 1 && Distancia(sinRepetidos[0], sinRepetidos[sinRepetidos.Count - 1]) <= minimo)
                sinRepetidos.RemoveAt(sinRepetidos.Count - 1);

            bool cambio = true;
            while (cambio && sinRepetidos.Count >= 3)
            {
                cambio = false;
                for (int i = 0; i < sinRepetidos.Count; i++)
                {
                    P2 a = sinRepetidos[(i + sinRepetidos.Count - 1) % sinRepetidos.Count];
                    P2 b = sinRepetidos[i];
                    P2 c = sinRepetidos[(i + 1) % sinRepetidos.Count];
                    if (Math.Abs(Cruz(a, b, c)) < 1e-6)
                    {
                        sinRepetidos.RemoveAt(i);
                        cambio = true;
                        break;
                    }
                }
            }
            return sinRepetidos;
        }

        private static double Distancia(P2 a, P2 b)
        {
            return Math.Sqrt((a.U - b.U) * (a.U - b.U) + (a.V - b.V) * (a.V - b.V));
        }

        private static double Area(List<P2> p)
        {
            double area = 0;
            for (int i = 0; i < p.Count; i++)
            {
                P2 a = p[i], b = p[(i + 1) % p.Count];
                area += a.U * b.V - b.U * a.V;
            }
            return area / 2;
        }

        private static double Mm(double milimetros)
        {
            return UnitUtils.ConvertToInternalUnits(milimetros, UnitTypeId.Millimeters);
        }

        // ----- Revit -----

        private static bool CrearRegion(Document document, View vista, ElementId tipo, IList<XYZ> forma, double cota)
        {
            try
            {
                CurveLoop lazo = new CurveLoop();
                for (int i = 0; i < forma.Count; i++)
                {
                    XYZ a = new XYZ(forma[i].X, forma[i].Y, cota);
                    XYZ b = new XYZ(forma[(i + 1) % forma.Count].X, forma[(i + 1) % forma.Count].Y, cota);
                    lazo.Append(Line.CreateBound(a, b));
                }
                FilledRegion.Create(document, tipo, vista.Id, new List<CurveLoop> { lazo });
                return true;
            }
            catch (Exception ex)
            {
                RegistroErrores.Registrar("Estacionamientos: dibujar una región de " + forma.Count + " lados", ex);
                return false;
            }
        }

        private static bool CrearSuelo(Document document, ElementId tipo, Level nivel, IList<XYZ> forma)
        {
            try
            {
                CurveLoop lazo = new CurveLoop();
                for (int i = 0; i < forma.Count; i++)
                {
                    XYZ a = new XYZ(forma[i].X, forma[i].Y, nivel.Elevation);
                    XYZ b = new XYZ(forma[(i + 1) % forma.Count].X, forma[(i + 1) % forma.Count].Y, nivel.Elevation);
                    lazo.Append(Line.CreateBound(a, b));
                }
                Floor.Create(document, new List<CurveLoop> { lazo }, tipo, nivel.Id);
                return true;
            }
            catch (Exception ex)
            {
                RegistroErrores.Registrar("Estacionamientos: crear un suelo de " + forma.Count + " lados", ex);
                return false;
            }
        }

        /// <summary>
        /// Busca el tipo de suelo por nombre. Si no existe, lo crea duplicando un tipo de suelo
        /// común (no losa de cimentación) del proyecto. existia = true si ya estaba.
        /// </summary>
        private static ElementId ObtenerTipoSuelo(Document document, string nombre, out bool existia)
        {
            List<FloorType> tipos = new FilteredElementCollector(document)
                .OfClass(typeof(FloorType))
                .Cast<FloorType>()
                .ToList();

            FloorType existente = tipos.FirstOrDefault(t => String.Equals(t.Name, nombre, StringComparison.CurrentCultureIgnoreCase));
            existia = existente != null;
            if (existente != null)
                return existente.Id;

            FloorType basico = tipos.FirstOrDefault(t => !t.IsFoundationSlab) ?? tipos.FirstOrDefault();
            if (basico == null)
                throw new InvalidOperationException("El proyecto no tiene ningún tipo de suelo para copiar.");
            return basico.Duplicate(nombre).Id;
        }

        /// <summary>Descarta las advertencias (no los errores) de la transacción.</summary>
        private sealed class OmitirAdvertencias : IFailuresPreprocessor
        {
            public FailureProcessingResult PreprocessFailures(FailuresAccessor accesor)
            {
                foreach (FailureMessageAccessor falla in accesor.GetFailureMessages())
                {
                    if (falla.GetSeverity() == FailureSeverity.Warning)
                        accesor.DeleteWarning(falla);
                }
                return FailureProcessingResult.Continue;
            }
        }

        /// <summary>Busca el tipo de región rellena por nombre o lo crea (relleno sólido del color pedido).</summary>
        private static ElementId ObtenerTipoRegion(Document document, string nombre, Color color)
        {
            List<FilledRegionType> tipos = new FilteredElementCollector(document)
                .OfClass(typeof(FilledRegionType))
                .Cast<FilledRegionType>()
                .ToList();

            FilledRegionType existente = tipos.FirstOrDefault(t => t.Name == nombre);
            if (existente != null)
                return existente.Id;

            FilledRegionType basico = tipos.FirstOrDefault();
            if (basico == null)
                throw new InvalidOperationException("El proyecto no tiene ningún tipo de región rellena para copiar.");

            FilledRegionType nuevo = (FilledRegionType)basico.Duplicate(nombre);

            // El relleno sólido se busca por su propiedad y no por nombre (cambia con el idioma de Revit).
            FillPatternElement solido = new FilteredElementCollector(document)
                .OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .FirstOrDefault(f => f.GetFillPattern().IsSolidFill);
            if (solido != null)
                nuevo.ForegroundPatternId = solido.Id;
            nuevo.ForegroundPatternColor = color;
            nuevo.IsMasking = false;
            return nuevo.Id;
        }
    }
}
