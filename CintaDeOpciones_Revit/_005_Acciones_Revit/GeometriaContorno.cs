using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Tramo horizontal entre dos puntos de planta (Z = 0). Si Medio no es
    /// null, el tramo es un arco que pasa por ese punto; si no, es recto.
    /// </summary>
    internal sealed class TramoPlanta
    {
        internal XYZ Inicio { get; private set; }
        internal XYZ Fin { get; private set; }
        internal XYZ Medio { get; private set; }

        internal TramoPlanta(XYZ inicio, XYZ fin)
            : this(inicio, fin, null)
        {
        }

        internal TramoPlanta(XYZ inicio, XYZ fin, XYZ medio)
        {
            Inicio = inicio;
            Fin = fin;
            Medio = medio;
        }

        /// <summary>Crea la curva de Revit (recta o arco) a la cota indicada.</summary>
        internal Curve CrearCurva(double cota)
        {
            XYZ inicio = new XYZ(Inicio.X, Inicio.Y, cota);
            XYZ fin = new XYZ(Fin.X, Fin.Y, cota);
            if (Medio == null)
                return Line.CreateBound(inicio, fin);
            return Arc.Create(inicio, fin, new XYZ(Medio.X, Medio.Y, cota));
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
    /// Un lado del contorno en planta: recto o arco de circunferencia.
    /// Los arcos se describen por centro, radio, ángulo inicial y barrido con
    /// signo (positivo = antihorario), para poder calcular cruces exactos.
    /// </summary>
    internal sealed class BordeContorno
    {
        private const double PasoAngularTeselado = Math.PI / 36.0; // 5 grados

        internal XYZ Inicio { get; private set; }
        internal XYZ Fin { get; private set; }
        internal bool EsArco { get; private set; }
        internal XYZ Centro { get; private set; }
        internal double Radio { get; private set; }
        internal double AnguloInicio { get; private set; }
        internal double Barrido { get; private set; }

        private BordeContorno()
        {
        }

        internal static BordeContorno CrearRecto(XYZ inicio, XYZ fin)
        {
            return new BordeContorno { Inicio = inicio, Fin = fin };
        }

        /// <summary>
        /// Arco que pasa por tres puntos. Si los puntos están alineados,
        /// devuelve un borde recto.
        /// </summary>
        internal static BordeContorno CrearArco(XYZ inicio, XYZ medio, XYZ fin)
        {
            double ax = inicio.X, ay = inicio.Y;
            double bx = medio.X, by = medio.Y;
            double cx = fin.X, cy = fin.Y;
            double d = 2.0 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
            double escala = Math.Max(inicio.DistanceTo(fin), 1e-9);
            if (Math.Abs(d) < 1e-9 * escala * escala)
                return CrearRecto(inicio, fin);

            double a2 = ax * ax + ay * ay;
            double b2 = bx * bx + by * by;
            double c2 = cx * cx + cy * cy;
            XYZ centro = new XYZ(
                (a2 * (by - cy) + b2 * (cy - ay) + c2 * (ay - by)) / d,
                (a2 * (cx - bx) + b2 * (ax - cx) + c2 * (bx - ax)) / d,
                0.0);

            double anguloInicio = Angulo(centro, inicio);
            double haciaFin = Normalizar(Angulo(centro, fin) - anguloInicio);
            double haciaMedio = Normalizar(Angulo(centro, medio) - anguloInicio);
            double barrido = haciaMedio < haciaFin ? haciaFin : -(2.0 * Math.PI - haciaFin);

            return new BordeContorno
            {
                Inicio = inicio,
                Fin = fin,
                EsArco = true,
                Centro = centro,
                Radio = centro.DistanceTo(inicio),
                AnguloInicio = anguloInicio,
                Barrido = barrido
            };
        }

        /// <summary>Longitud del borde: recta o desarrollo del arco.</summary>
        internal double Largo
        {
            get { return EsArco ? Math.Abs(Barrido) * Radio : Inicio.DistanceTo(Fin); }
        }

        internal BordeContorno Invertir()
        {
            if (!EsArco)
                return CrearRecto(Fin, Inicio);
            return CrearArco(Fin, PuntoEn(0.5), Inicio);
        }

        /// <summary>Punto del borde para un parámetro entre 0 (inicio) y 1 (fin).</summary>
        internal XYZ PuntoEn(double t)
        {
            if (!EsArco)
                return Inicio + (Fin - Inicio) * t;

            double angulo = AnguloInicio + Barrido * t;
            return new XYZ(
                Centro.X + Radio * Math.Cos(angulo),
                Centro.Y + Radio * Math.Sin(angulo),
                0.0);
        }

        /// <summary>
        /// Parámetro (0 a 1) del punto del borde más cercano a un punto dado.
        /// </summary>
        internal double ParametroDe(XYZ punto)
        {
            if (!EsArco)
            {
                XYZ ab = Fin - Inicio;
                double largo2 = ab.DotProduct(ab);
                if (largo2 < 1e-12)
                    return 0.0;
                return Math.Max(0.0, Math.Min(1.0, (punto - Inicio).DotProduct(ab) / largo2));
            }

            double desplazamiento = Angulo(Centro, punto) - AnguloInicio;
            double t = Barrido > 0
                ? Normalizar(desplazamiento) / Barrido
                : Normalizar(-desplazamiento) / -Barrido;
            if (t <= 1.0)
                return t;

            // Fuera del arco: se queda con el extremo más cercano.
            return punto.DistanceTo(Inicio) <= punto.DistanceTo(Fin) ? 0.0 : 1.0;
        }

        internal double DistanciaA(XYZ punto)
        {
            return punto.DistanceTo(PuntoEn(ParametroDe(punto)));
        }

        /// <summary>Parámetros donde una recta x = constante o y = constante corta el borde.</summary>
        internal IEnumerable<double> CortesConEje(double valor, bool ejeVertical)
        {
            const double tolerancia = 1e-9;
            if (!EsArco)
            {
                double inicio = ejeVertical ? Inicio.X : Inicio.Y;
                double fin = ejeVertical ? Fin.X : Fin.Y;
                if (Math.Abs(fin - inicio) <= tolerancia)
                    yield break;

                double t = (valor - inicio) / (fin - inicio);
                if (t >= -tolerancia && t <= 1.0 + tolerancia)
                    yield return Math.Max(0.0, Math.Min(1.0, t));
                yield break;
            }

            double distanciaAlCentro = valor - (ejeVertical ? Centro.X : Centro.Y);
            if (Math.Abs(distanciaAlCentro) > Radio)
                yield break;

            double otro = Math.Sqrt(Math.Max(0.0, Radio * Radio - distanciaAlCentro * distanciaAlCentro));
            foreach (double signo in new[] { 1.0, -1.0 })
            {
                XYZ punto = ejeVertical
                    ? new XYZ(valor, Centro.Y + signo * otro, 0.0)
                    : new XYZ(Centro.X + signo * otro, valor, 0.0);
                double t = ParametroDe(punto);
                if (PuntoEn(t).DistanceTo(punto) < 1e-6)
                    yield return t;
            }
        }

        /// <summary>Puntos para aproximar el borde con tramos rectos (sin el punto final).</summary>
        internal IEnumerable<XYZ> PuntosTeselados()
        {
            if (!EsArco)
            {
                yield return Inicio;
                yield break;
            }

            int divisiones = Math.Max(4, (int)Math.Ceiling(Math.Abs(Barrido) / PasoAngularTeselado));
            for (int index = 0; index < divisiones; index++)
                yield return PuntoEn((double)index / divisiones);
        }

        private static double Angulo(XYZ centro, XYZ punto)
        {
            return Math.Atan2(punto.Y - centro.Y, punto.X - centro.X);
        }

        /// <summary>Lleva un ángulo al rango [0, 2π).</summary>
        private static double Normalizar(double angulo)
        {
            double vuelta = 2.0 * Math.PI;
            angulo %= vuelta;
            return angulo < 0 ? angulo + vuelta : angulo;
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
        /// Ordena las líneas y arcos dibujados en una figura cerrada. Devuelve
        /// los bordes en sentido antihorario, uniendo rectas consecutivas alineadas.
        /// Lanza InvalidOperationException con un mensaje pensado para el usuario.
        /// </summary>
        internal static IList<BordeContorno> CrearContornoCerrado(IList<Curve> curvas)
        {
            if (curvas == null || curvas.Count == 0)
                throw new InvalidOperationException("No se seleccionaron líneas para el contorno.");

            List<BordeContorno> piezas = curvas.Select(CrearBorde).ToList();
            if (piezas.Count < 2 || (piezas.Count == 2 && piezas.All(pieza => !pieza.EsArco)))
                throw new InvalidOperationException("El contorno necesita al menos tres líneas, o arcos que cierren una figura.");

            bool[] usadas = new bool[piezas.Count];
            usadas[0] = true;
            List<BordeContorno> bordes = new List<BordeContorno> { piezas[0] };
            XYZ inicioFigura = piezas[0].Inicio;
            XYZ actual = piezas[0].Fin;

            for (int paso = 1; paso < piezas.Count; paso++)
            {
                if (actual.DistanceTo(inicioFigura) < ToleranciaUnionLineas)
                {
                    throw new InvalidOperationException(
                        "Las líneas forman una figura cerrada pero sobran líneas. Selecciona solo las del contorno exterior.");
                }

                int encontrada = -1;
                bool invertida = false;
                for (int index = 0; index < piezas.Count; index++)
                {
                    if (usadas[index])
                        continue;

                    bool tocaInicio = piezas[index].Inicio.DistanceTo(actual) < ToleranciaUnionLineas;
                    bool tocaFin = piezas[index].Fin.DistanceTo(actual) < ToleranciaUnionLineas;
                    if (!tocaInicio && !tocaFin)
                        continue;

                    if (encontrada != -1)
                    {
                        throw new InvalidOperationException(
                            "Más de dos líneas se tocan en el punto " + FormatearPunto(actual)
                            + ". El contorno debe ser una sola figura cerrada, sin ramas.");
                    }

                    encontrada = index;
                    invertida = !tocaInicio;
                }

                if (encontrada == -1)
                {
                    throw new InvalidOperationException(
                        "Las líneas no forman una figura cerrada: hay un extremo suelto cerca de "
                        + FormatearPunto(actual) + ".");
                }

                usadas[encontrada] = true;
                BordeContorno siguiente = invertida ? piezas[encontrada].Invertir() : piezas[encontrada];
                bordes.Add(siguiente);
                actual = siguiente.Fin;
            }

            if (actual.DistanceTo(inicioFigura) >= ToleranciaUnionLineas)
            {
                throw new InvalidOperationException(
                    "Las líneas no forman una figura cerrada: el último extremo no vuelve al punto inicial "
                    + FormatearPunto(inicioFigura) + ".");
            }

            bordes = UnirExtremos(bordes);
            bordes = UnirRectasAlineadas(bordes);
            if (bordes.Count < 2)
                throw new InvalidOperationException("El contorno no encierra ninguna superficie.");

            List<XYZ> poligono = Teselar(bordes);
            ValidarSinAutointersecciones(poligono);

            double area = AreaConSigno(poligono);
            if (Math.Abs(area) < 1.0)
                throw new InvalidOperationException("El contorno encierra una superficie demasiado pequeña.");
            if (area < 0.0)
            {
                bordes.Reverse();
                bordes = bordes.Select(borde => borde.Invertir()).ToList();
            }

            return bordes;
        }

        /// <summary>
        /// Calcula columnas y vigas a partir del contorno y de las rejillas:
        /// columnas en los vértices, en los cruces de rejilla con el contorno y en
        /// los cruces de rejillas que quedan dentro; vigas por los ejes de rejilla
        /// recortadas al contorno y vigas sobre el propio contorno (curvas en los arcos).
        /// </summary>
        internal static PlantaEstructural CrearPlantaConContorno(
            IList<BordeContorno> contorno,
            IList<double> posicionesVerticales,
            IList<double> posicionesHorizontales)
        {
            double fusion = DistanciaFusionColumnas;
            List<XYZ> poligono = Teselar(contorno);

            // El orden importa: si dos candidatos se fusionan, se conserva el
            // primero. Los vértices van primero para no deformar el contorno.
            List<XYZ> candidatos = contorno.Select(borde => borde.Inicio).ToList();
            foreach (BordeContorno borde in contorno)
            {
                foreach (double x in posicionesVerticales)
                    foreach (double t in borde.CortesConEje(x, true))
                        candidatos.Add(borde.PuntoEn(t));

                foreach (double y in posicionesHorizontales)
                    foreach (double t in borde.CortesConEje(y, false))
                        candidatos.Add(borde.PuntoEn(t));
            }

            foreach (double x in posicionesVerticales)
            {
                foreach (double y in posicionesHorizontales)
                {
                    XYZ punto = new XYZ(x, y, 0.0);
                    if (EstaSobreBorde(contorno, punto, ToleranciaBorde) || EstaDentro(poligono, punto))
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

            // Vigas por los ejes: solo los tramos interiores. Los que caen
            // sobre el contorno se cubren con las vigas de borde.
            foreach (double x in posicionesVerticales)
            {
                List<int> enEje = Enumerable.Range(0, columnas.Count)
                    .Where(index => Math.Abs(columnas[index].X - x) < fusion)
                    .OrderBy(index => columnas[index].Y)
                    .ToList();
                AgregarTramosInteriores(contorno, poligono, columnas, enEje, vigas, tramosCreados);
            }

            foreach (double y in posicionesHorizontales)
            {
                List<int> enEje = Enumerable.Range(0, columnas.Count)
                    .Where(index => Math.Abs(columnas[index].Y - y) < fusion)
                    .OrderBy(index => columnas[index].X)
                    .ToList();
                AgregarTramosInteriores(contorno, poligono, columnas, enEje, vigas, tramosCreados);
            }

            // Vigas de borde: unen las columnas que quedan sobre cada lado y
            // siguen su forma, recta o curva.
            foreach (BordeContorno borde in contorno)
            {
                List<int> enBorde = Enumerable.Range(0, columnas.Count)
                    .Where(index => borde.DistanciaA(columnas[index]) < fusion)
                    .OrderBy(index => borde.ParametroDe(columnas[index]))
                    .ToList();

                for (int index = 0; index < enBorde.Count - 1; index++)
                {
                    XYZ medio = null;
                    if (borde.EsArco)
                    {
                        double t = (borde.ParametroDe(columnas[enBorde[index]])
                            + borde.ParametroDe(columnas[enBorde[index + 1]])) * 0.5;
                        medio = borde.PuntoEn(t);
                    }
                    AgregarTramo(columnas, enBorde[index], enBorde[index + 1], medio, vigas, tramosCreados);
                }
            }

            return new PlantaEstructural(columnas, vigas);
        }

        /// <summary>Perfil del suelo con la forma del contorno, a la cota indicada.</summary>
        internal static IList<CurveLoop> CrearPerfilSuelo(IList<BordeContorno> contorno, double cota)
        {
            CurveLoop perfil = new CurveLoop();
            foreach (Curve curva in CrearCurvasContorno(contorno, cota))
                perfil.Append(curva);
            return new List<CurveLoop> { perfil };
        }

        /// <summary>Una curva (recta o arco) por cada lado del contorno, a la cota indicada.</summary>
        internal static IList<Curve> CrearCurvasContorno(IList<BordeContorno> contorno, double cota)
        {
            return contorno
                .Select(borde => new TramoPlanta(
                    borde.Inicio, borde.Fin, borde.EsArco ? borde.PuntoEn(0.5) : null).CrearCurva(cota))
                .ToList();
        }

        /// <summary>
        /// Curvas para los muros del contorno. Con largoMaximoTramo mayor que
        /// cero, cada arco se reemplaza por tramos rectos de ese largo como
        /// máximo, con los extremos sobre el arco. Sirve para que un muro
        /// cortina sin rejilla aparente la curva con paños planos.
        /// </summary>
        internal static IList<Curve> CrearCurvasMuros(
            IList<BordeContorno> contorno,
            double cota,
            double largoMaximoTramo)
        {
            List<Curve> curvas = new List<Curve>();
            foreach (BordeContorno borde in contorno)
            {
                if (!borde.EsArco || largoMaximoTramo <= 0.0)
                {
                    curvas.Add(new TramoPlanta(
                        borde.Inicio, borde.Fin, borde.EsArco ? borde.PuntoEn(0.5) : null).CrearCurva(cota));
                    continue;
                }

                int tramos = Math.Max(1, (int)Math.Ceiling(borde.Largo / largoMaximoTramo));
                for (int index = 0; index < tramos; index++)
                {
                    XYZ inicio = borde.PuntoEn((double)index / tramos);
                    XYZ fin = borde.PuntoEn((double)(index + 1) / tramos);
                    curvas.Add(new TramoPlanta(inicio, fin).CrearCurva(cota));
                }
            }
            return curvas;
        }

        private static BordeContorno CrearBorde(Curve curva)
        {
            XYZ inicio = Aplanar(curva.GetEndPoint(0));
            XYZ fin = Aplanar(curva.GetEndPoint(1));
            if (curva is Line)
                return BordeContorno.CrearRecto(inicio, fin);
            if (curva is Arc && curva.IsBound)
                return BordeContorno.CrearArco(inicio, Aplanar(curva.Evaluate(0.5, true)), fin);

            throw new InvalidOperationException(
                "El contorno solo admite líneas rectas y arcos. Hay una curva de otro tipo cerca de "
                + FormatearPunto(inicio) + ".");
        }

        /// <summary>
        /// Hace que el fin de cada borde coincida exactamente con el inicio del
        /// siguiente, para que Revit acepte el perfil cerrado del suelo.
        /// </summary>
        private static List<BordeContorno> UnirExtremos(List<BordeContorno> bordes)
        {
            List<BordeContorno> unidos = new List<BordeContorno>();
            for (int index = 0; index < bordes.Count; index++)
            {
                BordeContorno borde = bordes[index];
                XYZ fin = bordes[(index + 1) % bordes.Count].Inicio;
                unidos.Add(borde.EsArco
                    ? BordeContorno.CrearArco(borde.Inicio, borde.PuntoEn(0.5), fin)
                    : BordeContorno.CrearRecto(borde.Inicio, fin));
            }
            return unidos;
        }

        /// <summary>Une rectas consecutivas alineadas para no crear esquinas falsas.</summary>
        private static List<BordeContorno> UnirRectasAlineadas(List<BordeContorno> bordes)
        {
            List<BordeContorno> resultado = new List<BordeContorno>(bordes);
            bool cambio = true;
            while (cambio && resultado.Count > 2)
            {
                cambio = false;
                for (int index = 0; index < resultado.Count; index++)
                {
                    BordeContorno actual = resultado[index];
                    int indiceSiguiente = (index + 1) % resultado.Count;
                    BordeContorno siguiente = resultado[indiceSiguiente];
                    if (actual.EsArco || siguiente.EsArco)
                        continue;

                    XYZ entrada = actual.Fin - actual.Inicio;
                    XYZ salida = siguiente.Fin - siguiente.Inicio;
                    double cruz = entrada.X * salida.Y - entrada.Y * salida.X;
                    if (Math.Abs(cruz) < 1e-6 * entrada.GetLength() * salida.GetLength()
                        && entrada.DotProduct(salida) > 0.0)
                    {
                        resultado[index] = BordeContorno.CrearRecto(actual.Inicio, siguiente.Fin);
                        resultado.RemoveAt(indiceSiguiente);
                        cambio = true;
                        break;
                    }
                }
            }
            return resultado;
        }

        private static List<XYZ> Teselar(IEnumerable<BordeContorno> bordes)
        {
            return bordes.SelectMany(borde => borde.PuntosTeselados()).ToList();
        }

        private static void AgregarTramosInteriores(
            IList<BordeContorno> contorno,
            IList<XYZ> poligono,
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
                if (EstaDentro(poligono, medio) && !EstaSobreBorde(contorno, medio, ToleranciaBorde))
                    AgregarTramo(columnas, ordenadas[index], ordenadas[index + 1], null, vigas, tramosCreados);
            }
        }

        private static void AgregarTramo(
            IList<XYZ> columnas,
            int indiceA,
            int indiceB,
            XYZ medio,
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

            vigas.Add(new TramoPlanta(columnas[indiceA], columnas[indiceB], medio));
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
                    // Los tramos consecutivos comparten un punto; eso es correcto.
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

        /// <summary>
        /// Prueba del rayo horizontal sobre el contorno aproximado con tramos
        /// rectos. Los puntos pegados al borde se resuelven antes con la distancia exacta.
        /// </summary>
        private static bool EstaDentro(IList<XYZ> poligono, XYZ punto)
        {
            bool dentro = false;
            for (int i = 0, j = poligono.Count - 1; i < poligono.Count; j = i++)
            {
                XYZ a = poligono[i];
                XYZ b = poligono[j];
                if ((a.Y > punto.Y) != (b.Y > punto.Y)
                    && punto.X < (b.X - a.X) * (punto.Y - a.Y) / (b.Y - a.Y) + a.X)
                {
                    dentro = !dentro;
                }
            }
            return dentro;
        }

        private static bool EstaSobreBorde(IList<BordeContorno> contorno, XYZ punto, double tolerancia)
        {
            return contorno.Any(borde => borde.DistanciaA(punto) < tolerancia);
        }

        private static double DistanciaASegmento(XYZ punto, XYZ a, XYZ b)
        {
            XYZ ab = b - a;
            double largo2 = ab.DotProduct(ab);
            if (largo2 < 1e-12)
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

    /// <summary>Filtro de selección: líneas rectas o arcos de modelo o de detalle.</summary>
    internal sealed class LineaContornoSelectionFilter : ISelectionFilter
    {
        public bool AllowElement(Element element)
        {
            CurveElement curveElement = element as CurveElement;
            if (curveElement == null || !(curveElement is ModelCurve || curveElement is DetailCurve))
                return false;

            Curve curve = curveElement.GeometryCurve;
            return curve is Line || (curve is Arc && curve.IsBound);
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return false;
        }
    }
}
