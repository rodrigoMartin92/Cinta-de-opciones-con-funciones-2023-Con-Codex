using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Tramo recto horizontal entre dos puntos de planta (Z = 0).</summary>
    internal sealed class TramoPlanta
    {
        internal XYZ Inicio { get; private set; }
        internal XYZ Fin { get; private set; }

        internal TramoPlanta(XYZ inicio, XYZ fin)
        {
            Inicio = inicio;
            Fin = fin;
        }
    }

    /// <summary>
    /// Resultado del cálculo en planta: dónde van las columnas y por dónde
    /// pasan las vigas. Todos los puntos tienen Z = 0; la cota la pone cada nivel.
    /// </summary>
    internal sealed class PlantaEstructural
    {
        internal IList<XYZ> Columnas { get; private set; }
        internal IList<TramoPlanta> Vigas { get; private set; }

        internal PlantaEstructural(IList<XYZ> columnas, IList<TramoPlanta> vigas)
        {
            Columnas = columnas;
            Vigas = vigas;
        }
    }

    /// <summary>
    /// Geometría en planta del sistema estructural. No crea elementos de Revit:
    /// solo calcula puntos y tramos, así la lógica se puede revisar por separado.
    /// </summary>
    internal static class GeometriaContorno
    {
        // Distancia máxima entre extremos de líneas para considerarlos unidos (~3 mm).
        private const double ToleranciaUnionLineas = 0.01;
        // Distancia para decidir que un punto está sobre el contorno (~1,5 mm).
        private const double ToleranciaBorde = 0.005;
        private const double ToleranciaNumerica = 1e-9;
        // Dos columnas más cercanas que esto se fusionan en una sola.
        private const double DistanciaFusionColumnasMm = 50.0;

        private static double DistanciaFusionColumnas
        {
            get { return UnitUtils.ConvertToInternalUnits(DistanciaFusionColumnasMm, UnitTypeId.Millimeters); }
        }

        /// <summary>
        /// Comportamiento original: una columna en cada cruce y vigas entre
        /// cruces vecinos de cada eje.
        /// </summary>
        internal static PlantaEstructural CrearPlantaRectangular(
            IList<double> posicionesVerticales,
            IList<double> posicionesHorizontales)
        {
            List<XYZ> columnas = new List<XYZ>();
            foreach (double x in posicionesVerticales)
                foreach (double y in posicionesHorizontales)
                    columnas.Add(new XYZ(x, y, 0.0));

            List<TramoPlanta> vigas = new List<TramoPlanta>();
            foreach (double y in posicionesHorizontales)
            {
                for (int index = 0; index < posicionesVerticales.Count - 1; index++)
                {
                    vigas.Add(new TramoPlanta(
                        new XYZ(posicionesVerticales[index], y, 0.0),
                        new XYZ(posicionesVerticales[index + 1], y, 0.0)));
                }
            }

            foreach (double x in posicionesVerticales)
            {
                for (int index = 0; index < posicionesHorizontales.Count - 1; index++)
                {
                    vigas.Add(new TramoPlanta(
                        new XYZ(x, posicionesHorizontales[index], 0.0),
                        new XYZ(x, posicionesHorizontales[index + 1], 0.0)));
                }
            }

            return new PlantaEstructural(columnas, vigas);
        }

        /// <summary>
        /// Ordena las líneas dibujadas en un polígono cerrado. Devuelve los
        /// vértices en sentido antihorario, sin vértices intermedios colineales.
        /// Lanza InvalidOperationException con un mensaje pensado para el usuario.
        /// </summary>
        internal static IList<XYZ> CrearContornoCerrado(IList<Line> lineas)
        {
            if (lineas == null || lineas.Count < 3)
                throw new InvalidOperationException("El contorno necesita al menos tres líneas rectas.");

            List<XYZ[]> segmentos = lineas
                .Select(linea => new[] { Aplanar(linea.GetEndPoint(0)), Aplanar(linea.GetEndPoint(1)) })
                .ToList();

            bool[] usados = new bool[segmentos.Count];
            usados[0] = true;
            List<XYZ> vertices = new List<XYZ> { segmentos[0][0] };
            XYZ actual = segmentos[0][1];

            for (int paso = 1; paso < segmentos.Count; paso++)
            {
                if (actual.DistanceTo(vertices[0]) < ToleranciaUnionLineas)
                {
                    throw new InvalidOperationException(
                        "Las líneas forman una figura cerrada pero sobran líneas. Selecciona solo las del contorno exterior.");
                }

                int encontrado = -1;
                bool invertido = false;
                for (int index = 0; index < segmentos.Count; index++)
                {
                    if (usados[index])
                        continue;

                    bool tocaInicio = segmentos[index][0].DistanceTo(actual) < ToleranciaUnionLineas;
                    bool tocaFin = segmentos[index][1].DistanceTo(actual) < ToleranciaUnionLineas;
                    if (!tocaInicio && !tocaFin)
                        continue;

                    if (encontrado != -1)
                    {
                        throw new InvalidOperationException(
                            "Más de dos líneas se tocan en el punto " + FormatearPunto(actual)
                            + ". El contorno debe ser una sola figura cerrada, sin ramas.");
                    }

                    encontrado = index;
                    invertido = !tocaInicio;
                }

                if (encontrado == -1)
                {
                    throw new InvalidOperationException(
                        "Las líneas no forman una figura cerrada: hay un extremo suelto cerca de "
                        + FormatearPunto(actual) + ".");
                }

                vertices.Add(actual);
                usados[encontrado] = true;
                actual = invertido ? segmentos[encontrado][0] : segmentos[encontrado][1];
            }

            if (actual.DistanceTo(vertices[0]) >= ToleranciaUnionLineas)
            {
                throw new InvalidOperationException(
                    "Las líneas no forman una figura cerrada: el último extremo no vuelve al punto inicial "
                    + FormatearPunto(vertices[0]) + ".");
            }

            QuitarVerticesSobrantes(vertices);
            if (vertices.Count < 3)
                throw new InvalidOperationException("El contorno no encierra ninguna superficie.");

            ValidarSinAutointersecciones(vertices);
            double area = AreaConSigno(vertices);
            if (Math.Abs(area) < 1.0)
                throw new InvalidOperationException("El contorno encierra una superficie demasiado pequeña.");
            if (area < 0.0)
                vertices.Reverse();

            return vertices;
        }

        /// <summary>
        /// Calcula columnas y vigas a partir del contorno y de las rejillas:
        /// columnas en los vértices, en los cruces de rejilla con el contorno y en
        /// los cruces de rejillas que quedan dentro; vigas por los ejes de rejilla
        /// recortadas al contorno y vigas sobre el propio contorno.
        /// </summary>
        internal static PlantaEstructural CrearPlantaConContorno(
            IList<XYZ> contorno,
            IList<double> posicionesVerticales,
            IList<double> posicionesHorizontales)
        {
            double fusion = DistanciaFusionColumnas;
            int lados = contorno.Count;

            // El orden importa: si dos candidatos se fusionan, se conserva el
            // primero. Los vértices van primero para no deformar el contorno.
            List<XYZ> candidatos = new List<XYZ>(contorno);
            for (int lado = 0; lado < lados; lado++)
            {
                XYZ a = contorno[lado];
                XYZ b = contorno[(lado + 1) % lados];

                if (Math.Abs(b.X - a.X) > ToleranciaNumerica)
                {
                    foreach (double x in posicionesVerticales)
                    {
                        double t = (x - a.X) / (b.X - a.X);
                        if (t >= -ToleranciaNumerica && t <= 1.0 + ToleranciaNumerica)
                            candidatos.Add(new XYZ(x, a.Y + t * (b.Y - a.Y), 0.0));
                    }
                }

                if (Math.Abs(b.Y - a.Y) > ToleranciaNumerica)
                {
                    foreach (double y in posicionesHorizontales)
                    {
                        double t = (y - a.Y) / (b.Y - a.Y);
                        if (t >= -ToleranciaNumerica && t <= 1.0 + ToleranciaNumerica)
                            candidatos.Add(new XYZ(a.X + t * (b.X - a.X), y, 0.0));
                    }
                }
            }

            foreach (double x in posicionesVerticales)
            {
                foreach (double y in posicionesHorizontales)
                {
                    XYZ punto = new XYZ(x, y, 0.0);
                    if (EstaSobreBorde(contorno, punto, ToleranciaBorde) || EstaDentro(contorno, punto))
                        candidatos.Add(punto);
                }
            }

            List<XYZ> columnas = new List<XYZ>();
            foreach (XYZ candidato in candidatos)
            {
                if (!columnas.Any(columna => columna.DistanceTo(candidato) < fusion))
                    columnas.Add(candidato);
            }

            List<TramoPlanta> vigas = new List<TramoPlanta>();
            HashSet<long> tramosCreados = new HashSet<long>();

            // Vigas por los ejes verticales: solo los tramos interiores. Los que
            // caen sobre el contorno se cubren con las vigas de borde.
            foreach (double x in posicionesVerticales)
            {
                List<int> enEje = Enumerable.Range(0, columnas.Count)
                    .Where(index => Math.Abs(columnas[index].X - x) < fusion)
                    .OrderBy(index => columnas[index].Y)
                    .ToList();
                AgregarTramosInteriores(contorno, columnas, enEje, vigas, tramosCreados);
            }

            foreach (double y in posicionesHorizontales)
            {
                List<int> enEje = Enumerable.Range(0, columnas.Count)
                    .Where(index => Math.Abs(columnas[index].Y - y) < fusion)
                    .OrderBy(index => columnas[index].X)
                    .ToList();
                AgregarTramosInteriores(contorno, columnas, enEje, vigas, tramosCreados);
            }

            // Vigas de borde: unen las columnas que quedan sobre cada lado.
            for (int lado = 0; lado < lados; lado++)
            {
                XYZ a = contorno[lado];
                XYZ b = contorno[(lado + 1) % lados];
                XYZ direccion = (b - a).Normalize();
                List<int> enLado = Enumerable.Range(0, columnas.Count)
                    .Where(index => DistanciaASegmento(columnas[index], a, b) < fusion)
                    .OrderBy(index => (columnas[index] - a).DotProduct(direccion))
                    .ToList();

                for (int index = 0; index < enLado.Count - 1; index++)
                    AgregarTramo(columnas, enLado[index], enLado[index + 1], vigas, tramosCreados);
            }

            return new PlantaEstructural(columnas, vigas);
        }

        /// <summary>Perfil del suelo con la forma del contorno, a la cota indicada.</summary>
        internal static IList<CurveLoop> CrearPerfilSuelo(IList<XYZ> contorno, double cota)
        {
            CurveLoop borde = new CurveLoop();
            foreach (Line linea in CrearLineasContorno(contorno, cota))
                borde.Append(linea);
            return new List<CurveLoop> { borde };
        }

        /// <summary>Un tramo recto por cada lado del contorno, a la cota indicada.</summary>
        internal static IList<Line> CrearLineasContorno(IList<XYZ> contorno, double cota)
        {
            List<Line> lineas = new List<Line>();
            for (int lado = 0; lado < contorno.Count; lado++)
            {
                XYZ a = contorno[lado];
                XYZ b = contorno[(lado + 1) % contorno.Count];
                lineas.Add(Line.CreateBound(new XYZ(a.X, a.Y, cota), new XYZ(b.X, b.Y, cota)));
            }
            return lineas;
        }

        private static void AgregarTramosInteriores(
            IList<XYZ> contorno,
            IList<XYZ> columnas,
            IList<int> ordenadas,
            IList<TramoPlanta> vigas,
            HashSet<long> tramosCreados)
        {
            for (int index = 0; index < ordenadas.Count - 1; index++)
            {
                XYZ inicio = columnas[ordenadas[index]];
                XYZ fin = columnas[ordenadas[index + 1]];
                XYZ medio = (inicio + fin) * 0.5;
                if (EstaDentro(contorno, medio) && !EstaSobreBorde(contorno, medio, ToleranciaBorde))
                    AgregarTramo(columnas, ordenadas[index], ordenadas[index + 1], vigas, tramosCreados);
            }
        }

        private static void AgregarTramo(
            IList<XYZ> columnas,
            int indiceA,
            int indiceB,
            IList<TramoPlanta> vigas,
            HashSet<long> tramosCreados)
        {
            if (indiceA == indiceB)
                return;

            long clave = (long)Math.Min(indiceA, indiceB) * 1000000L + Math.Max(indiceA, indiceB);
            if (!tramosCreados.Add(clave))
                return;

            if (columnas[indiceA].DistanceTo(columnas[indiceB]) < DistanciaFusionColumnas)
                return;

            vigas.Add(new TramoPlanta(columnas[indiceA], columnas[indiceB]));
        }

        /// <summary>Elimina puntos repetidos y vértices en medio de un tramo recto.</summary>
        private static void QuitarVerticesSobrantes(List<XYZ> vertices)
        {
            bool cambio = true;
            while (cambio && vertices.Count >= 3)
            {
                cambio = false;
                for (int index = 0; index < vertices.Count; index++)
                {
                    XYZ anterior = vertices[(index - 1 + vertices.Count) % vertices.Count];
                    XYZ punto = vertices[index];
                    XYZ siguiente = vertices[(index + 1) % vertices.Count];

                    bool repetido = punto.DistanceTo(siguiente) < ToleranciaUnionLineas;
                    XYZ entrada = punto - anterior;
                    XYZ salida = siguiente - punto;
                    double cruz = entrada.X * salida.Y - entrada.Y * salida.X;
                    bool colineal = !repetido
                        && Math.Abs(cruz) < 1e-6 * entrada.GetLength() * salida.GetLength()
                        && entrada.DotProduct(salida) > 0.0;

                    if (repetido || colineal)
                    {
                        vertices.RemoveAt(index);
                        cambio = true;
                        break;
                    }
                }
            }
        }

        /// <summary>Fórmula del área de Gauss: positiva si el recorrido es antihorario.</summary>
        private static double AreaConSigno(IList<XYZ> vertices)
        {
            double doble = 0.0;
            for (int i = 0; i < vertices.Count; i++)
            {
                XYZ a = vertices[i];
                XYZ b = vertices[(i + 1) % vertices.Count];
                doble += a.X * b.Y - b.X * a.Y;
            }
            return doble * 0.5;
        }

        private static void ValidarSinAutointersecciones(IList<XYZ> vertices)
        {
            int lados = vertices.Count;
            for (int i = 0; i < lados; i++)
            {
                XYZ a1 = vertices[i];
                XYZ a2 = vertices[(i + 1) % lados];
                for (int j = i + 1; j < lados; j++)
                {
                    // Los lados consecutivos comparten un vértice; eso es correcto.
                    if (j == i + 1 || (i == 0 && j == lados - 1))
                        continue;

                    XYZ b1 = vertices[j];
                    XYZ b2 = vertices[(j + 1) % lados];
                    if (SegmentosSeCortan(a1, a2, b1, b2))
                    {
                        throw new InvalidOperationException(
                            "El contorno se cruza consigo mismo cerca de " + FormatearPunto(a1)
                            + ". Dibuja una figura cerrada simple.");
                    }
                }
            }
        }

        private static bool SegmentosSeCortan(XYZ p1, XYZ p2, XYZ q1, XYZ q2)
        {
            double d1 = Orientacion(q1, q2, p1);
            double d2 = Orientacion(q1, q2, p2);
            double d3 = Orientacion(p1, p2, q1);
            double d4 = Orientacion(p1, p2, q2);

            if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0))
                && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0)))
                return true;

            // Casos que se tocan o se superponen.
            return DistanciaASegmento(p1, q1, q2) < ToleranciaBorde
                || DistanciaASegmento(p2, q1, q2) < ToleranciaBorde
                || DistanciaASegmento(q1, p1, p2) < ToleranciaBorde
                || DistanciaASegmento(q2, p1, p2) < ToleranciaBorde;
        }

        private static double Orientacion(XYZ a, XYZ b, XYZ c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        /// <summary>Prueba del rayo horizontal: cuenta cuántos lados cruza.</summary>
        private static bool EstaDentro(IList<XYZ> contorno, XYZ punto)
        {
            bool dentro = false;
            for (int i = 0, j = contorno.Count - 1; i < contorno.Count; j = i++)
            {
                XYZ a = contorno[i];
                XYZ b = contorno[j];
                if ((a.Y > punto.Y) != (b.Y > punto.Y)
                    && punto.X < (b.X - a.X) * (punto.Y - a.Y) / (b.Y - a.Y) + a.X)
                {
                    dentro = !dentro;
                }
            }
            return dentro;
        }

        private static bool EstaSobreBorde(IList<XYZ> contorno, XYZ punto, double tolerancia)
        {
            for (int lado = 0; lado < contorno.Count; lado++)
            {
                if (DistanciaASegmento(punto, contorno[lado], contorno[(lado + 1) % contorno.Count]) < tolerancia)
                    return true;
            }
            return false;
        }

        private static double DistanciaASegmento(XYZ punto, XYZ a, XYZ b)
        {
            XYZ ab = b - a;
            double largo2 = ab.DotProduct(ab);
            if (largo2 < ToleranciaNumerica)
                return punto.DistanceTo(a);

            double t = Math.Max(0.0, Math.Min(1.0, (punto - a).DotProduct(ab) / largo2));
            return punto.DistanceTo(a + ab * t);
        }

        private static XYZ Aplanar(XYZ punto)
        {
            return new XYZ(punto.X, punto.Y, 0.0);
        }

        private static string FormatearPunto(XYZ punto)
        {
            return String.Format(
                CultureInfo.CurrentCulture,
                "(X = {0:0} mm, Y = {1:0} mm)",
                UnitUtils.ConvertFromInternalUnits(punto.X, UnitTypeId.Millimeters),
                UnitUtils.ConvertFromInternalUnits(punto.Y, UnitTypeId.Millimeters));
        }
    }

    /// <summary>Filtro de selección: solo líneas rectas de modelo o de detalle.</summary>
    internal sealed class LineaContornoSelectionFilter : ISelectionFilter
    {
        public bool AllowElement(Element element)
        {
            CurveElement curveElement = element as CurveElement;
            return curveElement != null
                && (curveElement is ModelCurve || curveElement is DetailCurve)
                && curveElement.GeometryCurve is Line;
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return false;
        }
    }
}
