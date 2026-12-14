using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    // =====================================================================
    // Diseño automático de una vivienda rectangular de mampostería encadenada
    // (INPRES-CIRSOC 103, zona sísmica 4, San Juan).
    //
    // Este archivo NO usa la API de Revit: arma la planta en mm y la verifica.
    // CreadorVivienda.cs toma este resultado y crea los elementos en Revit.
    //
    // Valores normativos: salen del borrador "Reglamento INPRES-CIRSOC 103
    // Parte III - Construcciones sismorresistentes de mampostería" (INTI, en
    // trámite). Los marcados [SUPUESTO] no se encontraron en ese texto y hay
    // que confirmarlos.
    // =====================================================================

    internal enum TipoAbertura
    {
        Puerta,
        Ventana
    }

    /// <summary>Datos que el usuario escribe en el WPF 3. Todas las longitudes en mm.</summary>
    /// <summary>Forma de organizar los ambientes.</summary>
    internal enum DistribucionVivienda
    {
        /// <summary>Prototipos IPV San Juan: social abierto adelante, hall corto atrás con dormitorios y baño.</summary>
        CompactaIPV,
        /// <summary>Zona social a la izquierda y pasillo central con dormitorios y baños a ambos lados.</summary>
        PasilloCentral
    }

    internal sealed class ParametrosVivienda
    {
        // Programa
        public int Dormitorios = 2;
        public int Banos = 1;
        public bool CocinaSeparada = true;
        public DistribucionVivienda Distribucion = DistribucionVivienda.CompactaIPV;
        public double SuperficieM2 = 55;      // a ejes de muros (prototipos IPV: 47 a 52 m² útiles)
        public double RelacionLados = 1.3;    // largo / ancho
        public double AnchoPasilloMm = 1100;  // a ejes de muros

        // Geometría
        public double AlturaMm = 2800;        // nivel base -> nivel de techo (cara superior de la VE)
        public double EspesorMuroMm = 200;
        public double OrigenXMm = 0;
        public double OrigenYMm = 0;

        // Aberturas
        public double PuertaExteriorAnchoMm = 900;
        public double PuertaInteriorAnchoMm = 800;
        public double PuertaAltoMm = 2050;
        public double VentanaAnchoMm = 1500;
        public double VentanaAltoMm = 1100;
        public double VentanaAntepechoMm = 1000;
        public double VentanaBanoAnchoMm = 600;
        public double VentanaBanoAltoMm = 600;
        public double VentanaBanoAntepechoMm = 1500;
        public bool VigaBajoAntepecho = true;      // antepecho de hormigón bajo cada ventana
        public double AltoAntepechoMm = 60;        // perfil chato, aprox. 4 a 8 cm
        public bool SinDintel = true;              // hueco hasta la VE, arriba relleno liviano (chapa)

        // Medidas mínimas LIBRES de los ambientes (entre caras de muro), pedido de Rodrigo.
        public double MinLibreDormitorioMm = 2500;
        public double MinLibreBanoMm = 1250;
        public double MinLibreCocinaMm = 1500;
        public double MinLibreEstarMm = 3000;
        public bool PermitirFormaL = true;         // compacta: franjas de frente y fondo de distinto largo
        public double SeparacionMinCEMm = 700;     // paño mínimo entre caras de CE; si no, se corren las aberturas

        // Encadenados
        public double LadoColumnaMm = 200;
        public double AltoVEMm = 200;
        public double AltoVAMm = 250;
        public double AltoVDMm = 200;

        // Valores normativos (editables en el WPF para poder confirmarlos)
        public double SeparacionMaxColumnasMm = 5000; // Tabla 4.1, zonas 3-4, muro t >= 180 mm
        public double AreaMaxPanoM2 = 20;             // Tabla 4.1, zonas 3-4
        public double LargoMinMuroMm = 1500;          // art. 3.4.3 (dos apoyos, encadenada)
        public double DensidadMinPct = 2.0;           // [SUPUESTO]
        public double RelacionMaxLados = 3.0;         // [SUPUESTO] regularidad en planta
        public double EsbeltezMax = 15;               // art. 8.3(b) Ho/t
    }

    internal sealed class PuntoPlano
    {
        public double X;
        public double Y;

        public PuntoPlano(double x, double y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>Recta de muro sobre un eje (paralela a X o a Y).</summary>
    internal sealed class LineaMuro
    {
        public string Nombre;
        public bool EnX;          // true: muro paralelo a X (resiste sismo en X)
        public double Fijo;       // coordenada constante (Y si EnX, X si no)
        public double Desde;      // coordenada variable inicial
        public double Hasta;
        public bool Exterior;
        public readonly List<Abertura> Aberturas = new List<Abertura>();
        public readonly List<double> Columnas = new List<double>(); // posiciones a lo largo del eje, ordenadas

        public double Largo { get { return Hasta - Desde; } }

        public PuntoPlano Punto(double a)
        {
            return EnX ? new PuntoPlano(a, Fijo) : new PuntoPlano(Fijo, a);
        }

        public bool Contiene(PuntoPlano p, double tolerancia)
        {
            double fijo = EnX ? p.Y : p.X;
            double a = EnX ? p.X : p.Y;
            return Math.Abs(fijo - Fijo) <= tolerancia && a >= Desde - tolerancia && a <= Hasta + tolerancia;
        }
    }

    internal sealed class Abertura
    {
        public TipoAbertura Tipo;
        public string Nombre;
        public LineaMuro Muro;
        public double Desde;      // borde a lo largo del eje del muro
        public double Hasta;
        public double Antepecho;  // 0 en puertas
        public double Alto;
        public bool EsBano;
        public bool EsVano;       // paso sin puerta (por ejemplo, al pasillo)
        public bool Exterior;
        public double TramoDesde; // límites dentro de los que se puede correr (ejes del ambiente)
        public double TramoHasta;

        public double Ancho { get { return Hasta - Desde; } }
        public double Centro { get { return (Desde + Hasta) / 2.0; } }
        public double Cabeza { get { return Antepecho + Alto; } }
    }

    internal sealed class Ambiente
    {
        public string Nombre;
        public double X0, Y0, X1, Y1; // ejes de muros

        public double AnchoMm { get { return X1 - X0; } }
        public double ProfundidadMm { get { return Y1 - Y0; } }
        public double AreaM2 { get { return AnchoMm * ProfundidadMm / 1e6; } }
    }

    /// <summary>Dintel (VD) o viga bajo antepecho, entre dos columnas del mismo muro.</summary>
    internal sealed class VigaAbertura
    {
        public string Tipo;       // "VD" o "Antepecho"
        public double AltoMm;     // alto de la sección
        public LineaMuro Muro;
        public double Desde;
        public double Hasta;
        public double CotaSuperiorMm; // sobre el nivel base
        public Abertura Abertura;
    }

    /// <summary>
    /// Trozo de muro de mampostería que realmente se construye: entre caras de CE,
    /// entre la cara superior de la VA y la inferior de la VE (o de un dintel/antepecho).
    /// Cotas en mm sobre el nivel base.
    /// </summary>
    internal sealed class TramoMuro
    {
        public LineaMuro Muro;
        public double Desde;
        public double Hasta;
        public double Base;
        public double Tope;
        /// <summary>Si no es null, es el hueco de esa abertura: solo se crea para alojar la puerta/ventana.</summary>
        public Abertura Portadora;
        /// <summary>Relleno liviano (chapa) entre la cabeza de la abertura y la VE, cuando no hay dintel.</summary>
        public bool Relleno;
        public double Largo { get { return Hasta - Desde; } }
    }

    /// <summary>Trozo de CE entre vigas (las vigas tienen prioridad). Cotas en mm sobre el nivel base.</summary>
    internal sealed class TramoColumna
    {
        public PuntoPlano Punto;
        public int Numero;     // número de CE (los trozos de una misma CE comparten número)
        public int Parte;      // 1, 2, 3... de abajo hacia arriba
        public int Partes;
        public double Base;
        public double Tope;
    }

    /// <summary>
    /// Tramo de VE/VA. En los nudos mandan las vigas en X (pasan de largo hasta la cara exterior
    /// de la columna); las vigas en Y se cortan en cada nudo, a cara de la viga en X.
    /// </summary>
    internal sealed class TramoViga
    {
        public LineaMuro Muro;
        public double Desde;
        public double Hasta;
    }

    /// <summary>Paño de muro entre dos columnas, sin aberturas.</summary>
    internal sealed class Pano
    {
        public LineaMuro Muro;
        public double Desde;
        public double Hasta;
        public double Largo { get { return Hasta - Desde; } }
    }

    internal sealed class PlantaVivienda
    {
        public ParametrosVivienda Parametros;
        public double Largo;   // X, a ejes
        public double Ancho;   // Y, a ejes
        public double AnchoSocial;   // X del muro entre zona social y privada
        public double PasilloY0;     // ejes de los muros del pasillo
        public double PasilloY1;
        public readonly List<LineaMuro> Muros = new List<LineaMuro>();
        public readonly List<Ambiente> Ambientes = new List<Ambiente>();
        public readonly List<Abertura> Aberturas = new List<Abertura>();
        public readonly List<PuntoPlano> Columnas = new List<PuntoPlano>();
        public readonly List<VigaAbertura> VigasAberturas = new List<VigaAbertura>();
        public readonly List<Pano> Panos = new List<Pano>();
        public readonly List<TramoMuro> Tramos = new List<TramoMuro>();
        public readonly List<TramoColumna> TramosColumna = new List<TramoColumna>();
        public readonly List<TramoViga> TramosVigaEncadenado = new List<TramoViga>();
        public readonly List<string> Avisos = new List<string>();
        public readonly List<string> Verificaciones = new List<string>();
        public readonly List<PuntoPlano> Contorno = new List<PuntoPlano>(); // a ejes, antihorario; vacío = rectángulo
        public int AberturasMovidas;
        public bool Cumple = true;
        public double DensidadXPct;
        public double DensidadYPct;
        public double SeparacionEfectivaMm;

        internal static double AreaPoligono(IList<PuntoPlano> puntos)
        {
            double suma = 0;
            for (int i = 0; i < puntos.Count; i++)
            {
                PuntoPlano a = puntos[i];
                PuntoPlano c = puntos[(i + 1) % puntos.Count];
                suma += a.X * c.Y - c.X * a.Y;
            }
            return suma / 2.0;
        }

        public double AreaEjesM2 { get { return Math.Abs(AreaPoligono(DisenoVivienda.ContornoEjes(this))) / 1e6; } }

        public double AreaPlantaM2
        {
            get
            {
                return Math.Abs(AreaPoligono(DisenoVivienda.ContornoExterior(this))) / 1e6;
            }
        }
    }

    internal static class DisenoVivienda
    {
        /// <summary>Contorno a ejes (antihorario). Si no se definió, el rectángulo Largo x Ancho.</summary>
        internal static List<PuntoPlano> ContornoEjes(PlantaVivienda planta)
        {
            if (planta.Contorno.Count >= 3)
                return planta.Contorno;
            return new List<PuntoPlano>
            {
                new PuntoPlano(0, 0), new PuntoPlano(planta.Largo, 0),
                new PuntoPlano(planta.Largo, planta.Ancho), new PuntoPlano(0, planta.Ancho)
            };
        }

        /// <summary>Contorno a cara exterior de muros (el de ejes desplazado medio espesor hacia afuera).</summary>
        internal static List<PuntoPlano> ContornoExterior(PlantaVivienda planta)
        {
            List<PuntoPlano> ejes = ContornoEjes(planta);
            double m = planta.Parametros.EspesorMuroMm / 2.0;
            int n = ejes.Count;
            List<PuntoPlano> resultado = new List<PuntoPlano>();
            for (int i = 0; i < n; i++)
            {
                PuntoPlano prev = ejes[(i + n - 1) % n];
                PuntoPlano act = ejes[i];
                PuntoPlano sig = ejes[(i + 1) % n];
                double[] n1 = NormalExterior(prev, act);
                double[] n2 = NormalExterior(act, sig);
                resultado.Add(new PuntoPlano(act.X + m * (n1[0] + n2[0]), act.Y + m * (n1[1] + n2[1])));
            }
            return resultado;
        }

        private static double[] NormalExterior(PuntoPlano a, PuntoPlano b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double l = Math.Sqrt(dx * dx + dy * dy);
            return l < 1e-9 ? new double[] { 0, 0 } : new[] { dy / l, -dx / l };
        }

        private const double PesoDormitorio = 3200;
        private const double PesoBano = 1800;
        private const double PesoSocialConCocina = 4200;  // ancho nominal de la zona social
        private const double PesoSocialIntegrado = 4000;

        /// <summary>Arma la planta completa y la verifica.</summary>
        internal static PlantaVivienda Disenar(ParametrosVivienda p)
        {
            if (p == null)
                throw new ArgumentNullException("p");
            if (p.Dormitorios < 1)
                throw new ArgumentException("La vivienda necesita al menos un dormitorio.");
            if (p.Banos < 1)
                throw new ArgumentException("La vivienda necesita al menos un baño.");
            if (p.SuperficieM2 <= 0 || p.RelacionLados < 1)
                throw new ArgumentException("La superficie debe ser positiva y la relación largo/ancho, mayor o igual que 1.");

            PlantaVivienda planta = new PlantaVivienda { Parametros = p };

            // 1. Rectángulo a ejes: largo/ancho = relación, largo*ancho = superficie.
            planta.Largo = Redondear(Math.Sqrt(p.SuperficieM2 * p.RelacionLados) * 1000.0);
            planta.Ancho = Redondear(Math.Sqrt(p.SuperficieM2 / p.RelacionLados) * 1000.0);

            // 2-4. Ambientes, muros y aberturas según la distribución elegida.
            if (p.Distribucion == DistribucionVivienda.CompactaIPV)
                ZonificarCompacta(planta);
            else
                ZonificarPasilloCentral(planta);

            // 5. Columnas de encadenado (CE).
            planta.SeparacionEfectivaMm = Math.Min(p.SeparacionMaxColumnasMm,
                Math.Min(2.0 * p.AlturaMm, p.AreaMaxPanoM2 * 1e6 / p.AlturaMm));
            AjustarAberturas(planta);
            UbicarColumnas(planta);

            // 6. Dinteles (VD) y vigas bajo antepecho.
            UbicarVigasAberturas(planta);

            // 7. Paños y verificaciones.
            CalcularPanos(planta);
            CalcularTramos(planta);
            CalcularTramosColumna(planta);
            CalcularTramosVigaEncadenado(planta);
            Verificar(planta);
            return planta;
        }

        // ----------------------------------------------------------------- Armado

        /// <summary>
        /// Distribución con pasillo central (pedido anterior de Rodrigo): zona social a la izquierda
        /// con la entrada y zona privada a la derecha, a ambos lados de un pasillo.
        /// </summary>
        private static void ZonificarPasilloCentral(PlantaVivienda planta)
        {
            ParametrosVivienda p = planta.Parametros;
            // 2. Zonificación (pedido de Rodrigo): a la izquierda la zona social (estar-comedor y
            //    cocina), con la entrada; a la derecha la zona privada (dormitorios y baños) a ambos
            //    lados de un pasillo que nace en la zona social. Así a los espacios privados solo se
            //    llega por el pasillo.
            double pasillo = p.AnchoPasilloMm;
            double filaInferior = Redondear((planta.Ancho - pasillo) / 2.0);
            planta.PasilloY0 = filaInferior;
            planta.PasilloY1 = filaInferior + pasillo;

            // Ambientes privados repartidos en dos filas (abajo y arriba del pasillo), equilibradas.
            List<KeyValuePair<string, double>> privados = new List<KeyValuePair<string, double>>();
            for (int i = 1; i <= p.Dormitorios; i++)
                privados.Add(new KeyValuePair<string, double>("Dormitorio " + i, PesoDormitorio));
            for (int i = 1; i <= p.Banos; i++)
                privados.Add(new KeyValuePair<string, double>(p.Banos == 1 ? "Baño" : "Baño " + i, PesoBano));
            List<KeyValuePair<string, double>> filaA = new List<KeyValuePair<string, double>>();
            List<KeyValuePair<string, double>> filaB = new List<KeyValuePair<string, double>>();
            foreach (KeyValuePair<string, double> amb in privados)
            {
                if (filaA.Sum(x => x.Value) <= filaB.Sum(x => x.Value))
                    filaA.Add(amb);
                else
                    filaB.Add(amb);
            }

            double nominalPrivada = Math.Max(filaA.Sum(x => x.Value), filaB.Sum(x => x.Value));
            double nominalSocial = p.CocinaSeparada ? PesoSocialConCocina : PesoSocialIntegrado;
            planta.AnchoSocial = Redondear(planta.Largo * nominalSocial / (nominalSocial + nominalPrivada));
            double xs = planta.AnchoSocial;

            // Zona social: estar-comedor adelante (hasta el borde superior del pasillo) y cocina atrás.
            double ys = planta.PasilloY1;
            if (p.CocinaSeparada)
            {
                planta.Ambientes.Add(new Ambiente { Nombre = "Estar-comedor", X0 = 0, X1 = xs, Y0 = 0, Y1 = ys });
                planta.Ambientes.Add(new Ambiente { Nombre = "Cocina", X0 = 0, X1 = xs, Y0 = ys, Y1 = planta.Ancho });
            }
            else
                planta.Ambientes.Add(new Ambiente { Nombre = "Estar-comedor-cocina", X0 = 0, X1 = xs, Y0 = 0, Y1 = planta.Ancho });
            planta.Ambientes.Add(new Ambiente { Nombre = "Pasillo", X0 = xs, X1 = planta.Largo, Y0 = planta.PasilloY0, Y1 = planta.PasilloY1 });

            double tMuro = p.EspesorMuroMm;
            List<double> cortesA = RepartirConMinimos(planta.Largo - xs, filaA.Select(x => x.Value).ToList(),
                filaA.Select(x => RedondearArriba(MinimoLibre(p, x.Key) + tMuro)).ToList()).Select(x => x + xs).ToList();
            List<double> cortesB = RepartirConMinimos(planta.Largo - xs, filaB.Select(x => x.Value).ToList(),
                filaB.Select(x => RedondearArriba(MinimoLibre(p, x.Key) + tMuro)).ToList()).Select(x => x + xs).ToList();
            List<Ambiente> inferiores = new List<Ambiente>();
            List<Ambiente> superiores = new List<Ambiente>();
            for (int i = 0; i < filaA.Count; i++)
                inferiores.Add(new Ambiente { Nombre = filaA[i].Key, X0 = cortesA[i], X1 = cortesA[i + 1], Y0 = 0, Y1 = planta.PasilloY0 });
            for (int i = 0; i < filaB.Count; i++)
                superiores.Add(new Ambiente { Nombre = filaB[i].Key, X0 = cortesB[i], X1 = cortesB[i + 1], Y0 = planta.PasilloY1, Y1 = planta.Ancho });
            planta.Ambientes.AddRange(inferiores);
            planta.Ambientes.AddRange(superiores);

            // 3. Muros sobre ejes.
            LineaMuro muroFrente = AgregarMuro(planta, "Frente", true, 0, 0, planta.Largo, true);
            LineaMuro muroFondo = AgregarMuro(planta, "Fondo", true, planta.Ancho, 0, planta.Largo, true);
            AgregarMuro(planta, "Lateral izquierdo", false, 0, 0, planta.Ancho, true);
            AgregarMuro(planta, "Lateral derecho", false, planta.Largo, 0, planta.Ancho, true);
            LineaMuro muroZonas = AgregarMuro(planta, "Muro social-privado", false, xs, 0, planta.Ancho, false);
            LineaMuro pasilloInf = AgregarMuro(planta, "Pasillo inferior", true, planta.PasilloY0, xs, planta.Largo, false);
            LineaMuro pasilloSup = AgregarMuro(planta, "Pasillo superior", true, planta.PasilloY1, xs, planta.Largo, false);
            LineaMuro muroCocina = p.CocinaSeparada
                ? AgregarMuro(planta, "Muro estar-cocina", true, ys, 0, xs, false) : null;
            for (int i = 1; i < cortesA.Count - 1; i++)
                AgregarMuro(planta, "Divisorio inferior " + i, false, cortesA[i], 0, planta.PasilloY0, false);
            for (int i = 1; i < cortesB.Count - 1; i++)
                AgregarMuro(planta, "Divisorio superior " + i, false, cortesB[i], planta.PasilloY1, planta.Ancho, false);

            // 4. Aberturas.
            double medio = p.LadoColumnaMm / 2.0;

            // Entrada por la zona social: puerta y ventana del estar sobre el frente.
            Ambiente estar = planta.Ambientes[0];
            double mitad = xs / 2.0;
            AgregarAbertura(planta, muroFrente, TipoAbertura.Puerta, "Puerta de entrada", 0, mitad,
                p.PuertaExteriorAnchoMm, 0, p.PuertaAltoMm, false, true);
            AgregarAbertura(planta, muroFrente, TipoAbertura.Ventana, "Ventana " + estar.Nombre, mitad, xs,
                p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);

            // Cocina: ventana al fondo y puerta al estar.
            if (p.CocinaSeparada)
            {
                AgregarAbertura(planta, muroFondo, TipoAbertura.Ventana, "Ventana Cocina", 0, xs,
                    p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);
                AgregarAbertura(planta, muroCocina, TipoAbertura.Puerta, "Puerta Cocina", 0, xs,
                    p.PuertaInteriorAnchoMm, 0, p.PuertaAltoMm, false, false);
            }
            else
                AgregarAbertura(planta, muroFondo, TipoAbertura.Ventana, "Ventana " + estar.Nombre + " (fondo)", 0, xs,
                    p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);

            // Paso de la zona social al pasillo: vano (sin puerta) entre las CE del pasillo.
            AgregarAberturaFija(planta, muroZonas, TipoAbertura.Puerta, "Paso al pasillo",
                planta.PasilloY0 + medio, planta.PasilloY1 - medio, planta.PasilloY0, planta.PasilloY1,
                0, p.PuertaAltoMm, false, false);
            if (planta.Aberturas.Count > 0 && planta.Aberturas[planta.Aberturas.Count - 1].Nombre == "Paso al pasillo")
                planta.Aberturas[planta.Aberturas.Count - 1].EsVano = true;

            // Privados: puerta al pasillo (pegada a su CE más cercana a la zona social) y ventana al exterior.
            foreach (Ambiente amb in inferiores.Concat(superiores))
            {
                bool abajo = amb.Y0 < 1;
                LineaMuro muroPasillo = abajo ? pasilloInf : pasilloSup;
                LineaMuro muroExterior = abajo ? muroFrente : muroFondo;
                bool esBano = amb.Nombre.StartsWith("Baño", StringComparison.Ordinal);

                double desde = amb.X0 + medio;
                AgregarAberturaFija(planta, muroPasillo, TipoAbertura.Puerta, "Puerta " + amb.Nombre,
                    desde, desde + p.PuertaInteriorAnchoMm, amb.X0, amb.X1, 0, p.PuertaAltoMm, false, false);

                if (esBano)
                    AgregarAbertura(planta, muroExterior, TipoAbertura.Ventana, "Ventana " + amb.Nombre, amb.X0, amb.X1,
                        p.VentanaBanoAnchoMm, p.VentanaBanoAntepechoMm, p.VentanaBanoAltoMm, true, true);
                else
                    AgregarAbertura(planta, muroExterior, TipoAbertura.Ventana, "Ventana " + amb.Nombre, amb.X0, amb.X1,
                        p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);
            }

            if (pasillo < 900)
                planta.Avisos.Add("El pasillo mide " + Num(pasillo) + " mm a ejes: es angosto (se sugiere 1000 a 1200 mm).");
        }

        // Medidas nominales (a ejes) de la distribución compacta, tomadas de los prototipos IPV
        // (M-21, A-17, D-17). Se escalan para acercarse a la superficie pedida.
        private const double AnchoNominalDormitorio = 3300;   // a lo largo del frente
        private const double ProfundidadNominalDormitorio = 3100;
        private const double AnchoNominalBanoEnPila = 2000;
        private const double ProfundidadNominalBano = 1900;
        private const double ProfundidadNominalSocial = 3400;
        private const double AnchoMinBanoFinal = 1600;
        private const double DiferenciaMinFormaL = 900;       // escalones más chicos se emparejan

        /// <summary>
        /// Distribución compacta, tomada de los prototipos del IPV San Juan (M-21, A-17, D-17):
        /// adelante el ambiente social con la entrada; atrás los dormitorios a ambos lados de un
        /// pasillo corto que nace en el ambiente social, y el baño al final del pasillo. Las
        /// medidas salen de los ambientes (no de un rectángulo fijo), así que la franja social y
        /// la privada pueden tener distinto largo: la huella queda en L.
        /// </summary>
        private static void ZonificarCompacta(PlantaVivienda planta)
        {
            ParametrosVivienda p = planta.Parametros;
            double t = p.EspesorMuroMm;
            double b = p.LadoColumnaMm;
            double medio = b / 2.0;

            // Privados: un baño al final del pasillo y el resto en dos pilas, a izquierda y derecha.
            string nombreBanoFinal = p.Banos == 1 ? "Baño" : "Baño 1";
            List<KeyValuePair<string, double>> resto = new List<KeyValuePair<string, double>>();
            for (int i = 1; i <= p.Dormitorios; i++)
                resto.Add(new KeyValuePair<string, double>("Dormitorio " + i, PesoDormitorio));
            for (int i = 2; i <= p.Banos; i++)
                resto.Add(new KeyValuePair<string, double>("Baño " + i, PesoBano));

            List<KeyValuePair<string, double>> izquierda;
            List<KeyValuePair<string, double>> derecha;
            RepartirEnDos(resto, out izquierda, out derecha);

            // Si en un lado hay más de un ambiente, el pasillo llega hasta el fondo y el baño
            // pasa a una de las pilas.
            bool banoAlFinal = izquierda.Count <= 1 && derecha.Count <= 1;
            if (!banoAlFinal)
            {
                List<KeyValuePair<string, double>> todos = new List<KeyValuePair<string, double>>();
                todos.AddRange(resto.Where(x => x.Key.StartsWith("Dormitorio", StringComparison.Ordinal)));
                todos.Add(new KeyValuePair<string, double>(nombreBanoFinal, PesoBano));
                todos.AddRange(resto.Where(x => x.Key.StartsWith("Baño", StringComparison.Ordinal)));
                RepartirEnDos(todos, out izquierda, out derecha);
            }

            // Medidas nominales de cada pila (ancho a lo largo del frente, profundidad sumada).
            Func<List<KeyValuePair<string, double>>, double> anchoPila = pila => pila.Count == 0 ? 0
                : pila.Any(x => x.Key.StartsWith("Dormitorio", StringComparison.Ordinal)) ? AnchoNominalDormitorio : AnchoNominalBanoEnPila;
            Func<KeyValuePair<string, double>, double> profNominal = x =>
                x.Key.StartsWith("Dormitorio", StringComparison.Ordinal) ? ProfundidadNominalDormitorio : ProfundidadNominalBano;
            double wL0 = anchoPila(izquierda);
            double wR0 = anchoPila(derecha);
            double dp0 = Math.Max(izquierda.Sum(profNominal), derecha.Sum(profNominal));
            if (banoAlFinal)
                dp0 = Math.Max(dp0, ProfundidadNominalDormitorio);

            // Ambiente social: estar-comedor (más grande con más dormitorios) y cocina.
            bool cocinaSeparada = p.CocinaSeparada;
            double areaEstar0 = (16.0 + 1.5 * p.Dormitorios) * 1e6;
            double areaCocina0 = 8.0 * 1e6;
            double areaSocial0 = cocinaSeparada ? areaEstar0 + areaCocina0 : areaEstar0 + 6.0 * 1e6;
            double ds0 = ProfundidadNominalSocial;
            double lf0 = areaSocial0 / ds0;

            // Pasillo: ancho pedido, o el de un baño si el baño va al final.
            double minBano = RedondearArriba(p.MinLibreBanoMm + t);
            double anchoHall = banoAlFinal ? RedondearArriba(Math.Max(p.AnchoPasilloMm, Math.Max(AnchoMinBanoFinal, minBano))) : Redondear(p.AnchoPasilloMm);

            // Escala para acercarse a la superficie pedida: área(s) = A2·s² + A1·s.
            double a2 = ((wL0 + wR0) * dp0 + lf0 * ds0) / 1e6;
            double a1 = anchoHall * dp0 / 1e6;
            double s = (-a1 + Math.Sqrt(a1 * a1 + 4 * a2 * p.SuperficieM2)) / (2 * a2);
            s = Math.Max(0.75, Math.Min(1.6, s));

            // Medidas finales con los mínimos libres de cada ambiente.
            double minDorm = RedondearArriba(p.MinLibreDormitorioMm + t);
            Func<List<KeyValuePair<string, double>>, double> anchoMinPila = pila => pila.Count == 0 ? 0
                : pila.Max(x => x.Key.StartsWith("Dormitorio", StringComparison.Ordinal) ? minDorm : minBano);
            double wL = izquierda.Count == 0 ? 0 : Math.Max(Redondear(wL0 * s), anchoMinPila(izquierda));
            double wR = derecha.Count == 0 ? 0 : Math.Max(Redondear(wR0 * s), anchoMinPila(derecha));
            Func<List<KeyValuePair<string, double>>, double> profMinPila = pila =>
                pila.Sum(x => x.Key.StartsWith("Dormitorio", StringComparison.Ordinal) ? minDorm : minBano);
            // Pasillo corto: tan profundo como el ancho de pasillo pedido (y al menos una puerta).
            // Las puertas de los dormitorios ocupan todo el tramo entre las dos CE del pasillo,
            // así no aparecen CE pegadas.
            double profHall = banoAlFinal ? RedondearArriba(Math.Max(p.AnchoPasilloMm, p.PuertaInteriorAnchoMm + b)) : 0;
            double profPrivada = Math.Max(Redondear(dp0 * s),
                Math.Max(Math.Max(profMinPila(izquierda), profMinPila(derecha)), banoAlFinal ? profHall + minBano : 0));
            double ds = Math.Max(Redondear(ds0 * s), RedondearArriba(Math.Max(p.MinLibreEstarMm, p.MinLibreCocinaMm) + t));

            // Largo de cada franja.
            double xh0 = wL;
            double xh1 = wL + anchoHall;
            double largoFondo = xh1 + wR;
            double anchoCocina = cocinaSeparada
                ? Math.Max(Redondear(areaCocina0 * s * s / ds), RedondearArriba(p.MinLibreCocinaMm + t)) : 0;
            double largoFrente = Redondear(lf0 * s);
            largoFrente = Math.Max(largoFrente, anchoCocina + RedondearArriba(p.MinLibreEstarMm + t));
            largoFrente = Math.Max(largoFrente, xh1); // el pasillo tiene que dar al ambiente social

            // Forma en L solo si el escalón vale la pena; si no, se emparejan las franjas.
            if (!p.PermitirFormaL || Math.Abs(largoFrente - largoFondo) < DiferenciaMinFormaL)
            {
                if (largoFrente < largoFondo)
                    largoFrente = largoFondo;
                else if (largoFrente > largoFondo)
                {
                    double extra = largoFrente - largoFondo;
                    if (wR > 0)
                    {
                        double extraIzq = Redondear(extra / 2.0);
                        wL += extraIzq;
                        wR += extra - extraIzq;
                    }
                    else
                        wL += extra;
                    xh0 = wL;
                    xh1 = wL + anchoHall;
                    largoFondo = xh1 + wR;
                }
            }

            double ys = ds;
            double ancho = ds + profPrivada;
            planta.Largo = Math.Max(largoFrente, largoFondo);
            planta.Ancho = ancho;
            planta.PasilloY0 = ys;
            double yb = banoAlFinal ? ys + profHall : ancho;
            planta.PasilloY1 = yb;

            // Cocina en un extremo de la franja social, sin tapar la salida del pasillo.
            bool cocinaIzquierda = true;
            if (cocinaSeparada)
            {
                if (anchoCocina <= xh0 + 0.5)
                    cocinaIzquierda = true;
                else if (largoFrente - anchoCocina >= xh1 - 0.5)
                    cocinaIzquierda = false;
                else
                {
                    planta.Avisos.Add("La cocina separada taparía la salida del pasillo: se integró al estar.");
                    cocinaSeparada = false;
                }
            }
            double xCocina = cocinaIzquierda ? anchoCocina : largoFrente - anchoCocina;
            double estarX0 = cocinaSeparada && cocinaIzquierda ? xCocina : 0;
            double estarX1 = cocinaSeparada && !cocinaIzquierda ? xCocina : largoFrente;
            planta.AnchoSocial = estarX1 - estarX0;

            // Contorno (a ejes, antihorario). Si las franjas tienen el mismo largo es un rectángulo.
            planta.Contorno.Clear();
            planta.Contorno.Add(new PuntoPlano(0, 0));
            planta.Contorno.Add(new PuntoPlano(largoFrente, 0));
            if (Math.Abs(largoFrente - largoFondo) > 0.5)
            {
                planta.Contorno.Add(new PuntoPlano(largoFrente, ys));
                planta.Contorno.Add(new PuntoPlano(largoFondo, ys));
            }
            planta.Contorno.Add(new PuntoPlano(largoFondo, ancho));
            planta.Contorno.Add(new PuntoPlano(0, ancho));

            // Ambientes (el primero es el estar).
            Ambiente estar = new Ambiente
            {
                Nombre = cocinaSeparada ? "Estar-comedor" : "Estar-comedor-cocina",
                X0 = estarX0, X1 = estarX1, Y0 = 0, Y1 = ys
            };
            planta.Ambientes.Add(estar);
            Ambiente cocina = null;
            if (cocinaSeparada)
            {
                cocina = cocinaIzquierda
                    ? new Ambiente { Nombre = "Cocina", X0 = 0, X1 = xCocina, Y0 = 0, Y1 = ys }
                    : new Ambiente { Nombre = "Cocina", X0 = xCocina, X1 = largoFrente, Y0 = 0, Y1 = ys };
                planta.Ambientes.Add(cocina);
            }
            planta.Ambientes.Add(new Ambiente { Nombre = "Pasillo", X0 = xh0, X1 = xh1, Y0 = ys, Y1 = yb });
            Ambiente banoFinal = null;
            if (banoAlFinal)
            {
                banoFinal = new Ambiente { Nombre = nombreBanoFinal, X0 = xh0, X1 = xh1, Y0 = yb, Y1 = ancho };
                planta.Ambientes.Add(banoFinal);
            }

            List<double> cortesIzq = RepartirConMinimos(profPrivada, izquierda.Select(x => x.Value).ToList(),
                izquierda.Select(x => x.Key.StartsWith("Dormitorio", StringComparison.Ordinal) ? minDorm : minBano).ToList()).Select(x => x + ys).ToList();
            List<double> cortesDer = RepartirConMinimos(profPrivada, derecha.Select(x => x.Value).ToList(),
                derecha.Select(x => x.Key.StartsWith("Dormitorio", StringComparison.Ordinal) ? minDorm : minBano).ToList()).Select(x => x + ys).ToList();
            List<Ambiente> pilaIzq = new List<Ambiente>();
            List<Ambiente> pilaDer = new List<Ambiente>();
            for (int i = 0; i < izquierda.Count; i++)
                pilaIzq.Add(new Ambiente { Nombre = izquierda[i].Key, X0 = 0, X1 = xh0, Y0 = cortesIzq[i], Y1 = cortesIzq[i + 1] });
            for (int i = 0; i < derecha.Count; i++)
                pilaDer.Add(new Ambiente { Nombre = derecha[i].Key, X0 = xh1, X1 = largoFondo, Y0 = cortesDer[i], Y1 = cortesDer[i + 1] });
            planta.Ambientes.AddRange(pilaIzq);
            planta.Ambientes.AddRange(pilaDer);

            // Muros sobre ejes.
            bool escalon = Math.Abs(largoFrente - largoFondo) > 0.5;
            LineaMuro muroFrente = AgregarMuro(planta, "Frente", true, 0, 0, largoFrente, true);
            LineaMuro muroFondo = AgregarMuro(planta, "Fondo", true, ancho, 0, largoFondo, true);
            LineaMuro lateralIzq = AgregarMuro(planta, "Lateral izquierdo", false, 0, 0, ancho, true);
            LineaMuro lateralDer;
            if (escalon)
            {
                AgregarMuro(planta, "Lateral derecho (frente)", false, largoFrente, 0, ys, true);
                lateralDer = AgregarMuro(planta, "Lateral derecho (fondo)", false, largoFondo, ys, ancho, true);
            }
            else
                lateralDer = AgregarMuro(planta, "Lateral derecho", false, largoFrente, 0, ancho, true);
            LineaMuro muroZonas = AgregarMuro(planta, "Muro social-privado", true, ys, 0, planta.Largo, false);
            LineaMuro hallIzq = xh0 > 0.5 ? AgregarMuro(planta, "Pasillo izquierdo", false, xh0, ys, ancho, false) : null;
            LineaMuro hallDer = xh1 < largoFondo - 0.5
                ? AgregarMuro(planta, "Pasillo derecho", false, xh1, ys, ancho, false) : null;
            LineaMuro muroHallBano = banoAlFinal
                ? AgregarMuro(planta, "Muro pasillo-baño", true, yb, xh0, xh1, false) : null;
            LineaMuro muroCocina = cocinaSeparada
                ? AgregarMuro(planta, "Muro estar-cocina", false, xCocina, 0, ys, false) : null;
            for (int i = 1; i < cortesIzq.Count - 1; i++)
                AgregarMuro(planta, "Divisorio izquierdo " + i, true, cortesIzq[i], 0, xh0, false);
            for (int i = 1; i < cortesDer.Count - 1; i++)
                AgregarMuro(planta, "Divisorio derecho " + i, true, cortesDer[i], xh1, largoFondo, false);

            // Aberturas. Entrada por el ambiente social, sobre el frente.
            double mitad = (estar.X0 + estar.X1) / 2.0;
            AgregarAbertura(planta, muroFrente, TipoAbertura.Puerta, "Puerta de entrada", estar.X0, mitad,
                p.PuertaExteriorAnchoMm, 0, p.PuertaAltoMm, false, true);
            AgregarAbertura(planta, muroFrente, TipoAbertura.Ventana, "Ventana " + estar.Nombre, mitad, estar.X1,
                p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);
            if (cocina != null)
            {
                AgregarAbertura(planta, muroFrente, TipoAbertura.Ventana, "Ventana Cocina", cocina.X0, cocina.X1,
                    p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);
                AgregarAbertura(planta, muroCocina, TipoAbertura.Puerta, "Puerta Cocina", 0, ys,
                    p.PuertaInteriorAnchoMm, 0, p.PuertaAltoMm, false, false);
            }

            // Paso del ambiente social al pasillo: vano sin puerta entre las CE del pasillo.
            AgregarAberturaFija(planta, muroZonas, TipoAbertura.Puerta, "Paso al pasillo",
                xh0 + medio, xh1 - medio, xh0, xh1, 0, p.PuertaAltoMm, false, false);
            if (planta.Aberturas.Count > 0 && planta.Aberturas[planta.Aberturas.Count - 1].Nombre == "Paso al pasillo")
                planta.Aberturas[planta.Aberturas.Count - 1].EsVano = true;

            // Baño al final del pasillo: puerta al pasillo y ventana al fondo.
            if (banoFinal != null)
            {
                AgregarAbertura(planta, muroHallBano, TipoAbertura.Puerta, "Puerta " + banoFinal.Nombre, xh0, xh1,
                    p.PuertaInteriorAnchoMm, 0, p.PuertaAltoMm, true, false);
                AgregarAbertura(planta, muroFondo, TipoAbertura.Ventana, "Ventana " + banoFinal.Nombre, xh0, xh1,
                    p.VentanaBanoAnchoMm, p.VentanaBanoAntepechoMm, p.VentanaBanoAltoMm, true, true);
            }

            // Pilas: puerta al pasillo (pegada a la CE del lado del ambiente social) y ventana al
            // fondo si el ambiente llega al fondo, o al lateral si no.
            foreach (Ambiente amb in pilaIzq.Concat(pilaDer))
            {
                bool izq = amb.X0 < 0.5;
                LineaMuro muroHall = izq ? hallIzq : hallDer;
                bool esBano = amb.Nombre.StartsWith("Baño", StringComparison.Ordinal);

                if (muroHall != null)
                {
                    double desde = amb.Y0 + medio;
                    double anchoPuerta = banoAlFinal ? profHall - b : p.PuertaInteriorAnchoMm;
                    // La puerta tiene que quedar sobre el tramo que da al pasillo (no al baño del final).
                    AgregarAberturaFija(planta, muroHall, TipoAbertura.Puerta, "Puerta " + amb.Nombre,
                        desde, desde + anchoPuerta, amb.Y0, Math.Min(amb.Y1, yb), 0, p.PuertaAltoMm, esBano, false);
                }

                LineaMuro muroVentana;
                double tramoDesde, tramoHasta;
                if (amb.Y1 >= ancho - 0.5)
                {
                    muroVentana = muroFondo;
                    tramoDesde = amb.X0;
                    tramoHasta = amb.X1;
                }
                else
                {
                    muroVentana = izq ? lateralIzq : lateralDer;
                    tramoDesde = amb.Y0;
                    tramoHasta = amb.Y1;
                }
                if (esBano)
                    AgregarAbertura(planta, muroVentana, TipoAbertura.Ventana, "Ventana " + amb.Nombre, tramoDesde, tramoHasta,
                        p.VentanaBanoAnchoMm, p.VentanaBanoAntepechoMm, p.VentanaBanoAltoMm, true, true);
                else
                    AgregarAbertura(planta, muroVentana, TipoAbertura.Ventana, "Ventana " + amb.Nombre, tramoDesde, tramoHasta,
                        p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);
            }

            if (anchoHall < 900)
                planta.Avisos.Add("El pasillo mide " + Num(anchoHall) + " mm a ejes: es angosto (se sugiere 1000 a 1200 mm).");
            if (escalon)
                planta.Avisos.Add("Huella en L: franja de frente de " + Num(largoFrente) + " mm y de fondo de "
                    + Num(largoFondo) + " mm (a ejes).");
        }

        /// <summary>
        /// Como Repartir, pero ningún tramo queda por debajo de su mínimo (si los mínimos no
        /// entran, se reparte en proporción a los mínimos y lo avisa la verificación).
        /// </summary>
        private static List<double> RepartirConMinimos(double total, IList<double> pesos, IList<double> minimos)
        {
            int n = pesos.Count;
            double[] medidas = new double[n];
            if (minimos.Sum() >= total)
            {
                double sumaMin = minimos.Sum();
                for (int i = 0; i < n; i++)
                    medidas[i] = sumaMin <= 0 ? total / n : total * minimos[i] / sumaMin;
            }
            else
            {
                bool[] fijo = new bool[n];
                for (int vuelta = 0; vuelta <= n; vuelta++)
                {
                    double libre = total - Enumerable.Range(0, n).Where(i => fijo[i]).Sum(i => minimos[i]);
                    double pesoLibre = Enumerable.Range(0, n).Where(i => !fijo[i]).Sum(i => pesos[i]);
                    bool cambio = false;
                    for (int i = 0; i < n; i++)
                    {
                        medidas[i] = fijo[i] ? minimos[i] : libre * pesos[i] / pesoLibre;
                        if (!fijo[i] && medidas[i] < minimos[i])
                        {
                            fijo[i] = true;
                            cambio = true;
                        }
                    }
                    if (!cambio)
                        break;
                }
            }

            List<double> cortes = new List<double> { 0 };
            double acumulado = 0;
            for (int i = 0; i < n - 1; i++)
            {
                acumulado += medidas[i];
                double corte = Redondear(acumulado);
                // Al redondear, que el tramo no quede por debajo de su mínimo.
                if (corte - cortes[cortes.Count - 1] < minimos[i] - 0.5 && minimos.Sum() < total)
                    corte = RedondearArriba(cortes[cortes.Count - 1] + minimos[i]);
                cortes.Add(corte);
            }
            cortes.Add(total);
            return cortes;
        }

        private static double RedondearArriba(double mm, double paso = 50)
        {
            return Math.Ceiling(mm / paso - 1e-9) * paso;
        }

        /// <summary>Lado libre mínimo (mm) según el tipo de ambiente; 0 si no tiene.</summary>
        internal static double MinimoLibre(ParametrosVivienda p, string nombre)
        {
            if (nombre.StartsWith("Dormitorio", StringComparison.Ordinal)) return p.MinLibreDormitorioMm;
            if (nombre.StartsWith("Baño", StringComparison.Ordinal)) return p.MinLibreBanoMm;
            if (nombre.StartsWith("Cocina", StringComparison.Ordinal)) return p.MinLibreCocinaMm;
            if (nombre.StartsWith("Estar", StringComparison.Ordinal)) return p.MinLibreEstarMm;
            return 0;
        }

        /// <summary>
        /// Corre puertas y ventanas a lo largo de su muro para que sus jambas usen una CE que ya
        /// existe (extremo o encuentro de muros, u otra abertura) cuando, si no, quedarían dos CE
        /// con un paño de mampostería más chico que la separación mínima. Así se ahorran columnas.
        /// </summary>
        private static void AjustarAberturas(PlantaVivienda planta)
        {
            ParametrosVivienda p = planta.Parametros;
            double b = p.LadoColumnaMm;
            double medio = b / 2.0;

            foreach (LineaMuro muro in planta.Muros)
            {
                if (muro.Aberturas.Count == 0)
                    continue;

                // CE fijas: extremos y encuentros.
                List<double> fijas = new List<double> { muro.Desde, muro.Hasta };
                foreach (LineaMuro otro in planta.Muros)
                {
                    if (ReferenceEquals(otro, muro))
                        continue;
                    foreach (PuntoPlano extremo in new[] { otro.Punto(otro.Desde), otro.Punto(otro.Hasta) })
                        if (muro.Contiene(extremo, 1.0))
                            AgregarSiLejos(fijas, muro.EnX ? extremo.X : extremo.Y, 1.0);
                }

                List<Abertura> hechas = new List<Abertura>();
                foreach (Abertura ab in muro.Aberturas.OrderBy(a => a.Desde).ToList())
                {
                    List<double> ces = new List<double>(fijas);
                    foreach (Abertura h in hechas)
                    {
                        AgregarSiLejos(ces, h.Desde - medio, 1.0);
                        AgregarSiLejos(ces, h.Hasta + medio, 1.0);
                    }

                    List<double> desplazamientos = new List<double> { 0 };
                    foreach (double c in ces)
                    {
                        desplazamientos.Add(c + medio - ab.Desde);   // jamba izquierda sobre la CE c
                        desplazamientos.Add(c - medio - ab.Hasta);   // jamba derecha sobre la CE c
                    }

                    double mejor = 0;
                    double[] mejorPuntaje = null;
                    foreach (double d in desplazamientos)
                    {
                        double desde = ab.Desde + d;
                        double hasta = ab.Hasta + d;
                        if (desde < ab.TramoDesde + medio - 0.5 || hasta > ab.TramoHasta - medio + 0.5)
                            continue;
                        // No puede tapar un encuentro de muros ni pisar otra abertura.
                        if (fijas.Any(c => c > desde - medio + 1 && c < hasta + medio - 1))
                            continue;
                        if (hechas.Any(h => desde < h.Hasta + b - 0.5 && hasta > h.Desde - b + 0.5))
                            continue;

                        int malas = 0, nuevas = 0;
                        foreach (double borde in new[] { desde - medio, hasta + medio })
                        {
                            double dist = ces.Min(c => Math.Abs(c - borde));
                            if (dist < 1.0)
                                continue;
                            nuevas++;
                            if (dist - b < p.SeparacionMinCEMm - 0.5)
                                malas++;
                        }
                        double[] puntaje = { malas, nuevas, Math.Abs(d) };
                        if (Math.Abs(d) < 0.5 && malas == 0)
                        {
                            // Donde está no deja CE demasiado juntas: no se mueve.
                            mejorPuntaje = null;
                            mejor = 0;
                            break;
                        }
                        if (mejorPuntaje == null || Compara(puntaje, mejorPuntaje) < 0)
                        {
                            mejorPuntaje = puntaje;
                            mejor = d;
                        }
                    }

                    if (Math.Abs(mejor) > 0.5)
                    {
                        ab.Desde += mejor;
                        ab.Hasta += mejor;
                        planta.AberturasMovidas++;
                    }
                    hechas.Add(ab);
                }
            }
        }

        private static int Compara(double[] a, double[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] < b[i] - 1e-6) return -1;
                if (a[i] > b[i] + 1e-6) return 1;
            }
            return 0;
        }

        /// <summary>Reparte los ambientes en dos grupos de peso parecido (el primero recibe el empate).</summary>
        private static void RepartirEnDos(List<KeyValuePair<string, double>> ambientes,
            out List<KeyValuePair<string, double>> a, out List<KeyValuePair<string, double>> b)
        {
            a = new List<KeyValuePair<string, double>>();
            b = new List<KeyValuePair<string, double>>();
            foreach (KeyValuePair<string, double> amb in ambientes)
            {
                if (a.Sum(x => x.Value) <= b.Sum(x => x.Value))
                    a.Add(amb);
                else
                    b.Add(amb);
            }
        }


        private static LineaMuro AgregarMuro(PlantaVivienda planta, string nombre, bool enX, double fijo,
            double desde, double hasta, bool exterior)
        {
            LineaMuro muro = new LineaMuro
            {
                Nombre = nombre, EnX = enX, Fijo = fijo, Desde = desde, Hasta = hasta, Exterior = exterior
            };
            planta.Muros.Add(muro);
            return muro;
        }

        /// <summary>Abertura centrada en el tramo [tramoDesde, tramoHasta] del muro.</summary>
        private static void AgregarAbertura(PlantaVivienda planta, LineaMuro muro, TipoAbertura tipo, string nombre,
            double tramoDesde, double tramoHasta, double ancho, double antepecho, double alto, bool esBano, bool exterior)
        {
            double centro = (tramoDesde + tramoHasta) / 2.0;
            AgregarAberturaFija(planta, muro, tipo, nombre, centro - ancho / 2.0, centro + ancho / 2.0,
                tramoDesde, tramoHasta, antepecho, alto, esBano, exterior);
        }

        private static void AgregarAberturaFija(PlantaVivienda planta, LineaMuro muro, TipoAbertura tipo, string nombre,
            double desde, double hasta, double tramoDesde, double tramoHasta, double antepecho, double alto,
            bool esBano, bool exterior)
        {
            double medio = planta.Parametros.LadoColumnaMm / 2.0;
            // Tiene que entrar entre las caras de las columnas de los extremos del tramo.
            if (desde < tramoDesde + medio - 0.5 || hasta > tramoHasta - medio + 0.5)
            {
                planta.Avisos.Add(nombre + ": no entra en el tramo (" + Num(tramoHasta - tramoDesde)
                    + " mm), no se colocó.");
                return;
            }

            Abertura abertura = new Abertura
            {
                Tipo = tipo, Nombre = nombre, Muro = muro, Desde = desde, Hasta = hasta,
                Antepecho = antepecho, Alto = alto, EsBano = esBano, Exterior = exterior,
                TramoDesde = tramoDesde, TramoHasta = tramoHasta
            };
            muro.Aberturas.Add(abertura);
            planta.Aberturas.Add(abertura);
        }

        /// <summary>
        /// CE en: extremos y encuentros de muros, ambos bordes de cada abertura
        /// (como en el croquis) y columnas intermedias para no superar la separación máxima.
        /// </summary>
        private static void UbicarColumnas(PlantaVivienda planta)
        {
            ParametrosVivienda p = planta.Parametros;
            double b = p.LadoColumnaMm;
            double medio = b / 2.0;

            foreach (LineaMuro muro in planta.Muros)
            {
                List<double> pos = new List<double> { muro.Desde, muro.Hasta };

                // Encuentros: extremos de otros muros que caen sobre este eje.
                foreach (LineaMuro otro in planta.Muros)
                {
                    if (ReferenceEquals(otro, muro))
                        continue;
                    foreach (PuntoPlano extremo in new[] { otro.Punto(otro.Desde), otro.Punto(otro.Hasta) })
                        if (muro.Contiene(extremo, 1.0))
                            AgregarSiLejos(pos, muro.EnX ? extremo.X : extremo.Y, 1.0);
                }

                // Bordes de aberturas (se descartan si ya hay una CE a menos de un lado de columna).
                foreach (Abertura ab in muro.Aberturas)
                {
                    AgregarSiLejos(pos, ab.Desde - medio, b - 0.5);
                    AgregarSiLejos(pos, ab.Hasta + medio, b - 0.5);
                }
                pos.Sort();

                // Intermedias en paños sin aberturas.
                List<double> finales = new List<double>(pos);
                for (int i = 0; i < pos.Count - 1; i++)
                {
                    double a = pos[i];
                    double c = pos[i + 1];
                    if (TieneAbertura(muro, a, c))
                        continue;
                    double luz = c - a;
                    if (luz <= planta.SeparacionEfectivaMm + 0.5)
                        continue;
                    int partes = (int)Math.Ceiling(luz / planta.SeparacionEfectivaMm);
                    for (int k = 1; k < partes; k++)
                        finales.Add(Redondear(a + luz * k / partes, 10));
                }
                finales.Sort();
                muro.Columnas.Clear();
                muro.Columnas.AddRange(finales);

                foreach (double a in finales)
                {
                    PuntoPlano punto = muro.Punto(a);
                    if (!planta.Columnas.Any(q => Math.Abs(q.X - punto.X) < medio && Math.Abs(q.Y - punto.Y) < medio))
                        planta.Columnas.Add(punto);
                }
            }
        }

        private static void UbicarVigasAberturas(PlantaVivienda planta)
        {
            ParametrosVivienda p = planta.Parametros;
            double limiteVE = p.AlturaMm - p.AltoVEMm;

            foreach (Abertura ab in planta.Aberturas)
            {
                LineaMuro muro = ab.Muro;
                double izq = muro.Columnas.Where(c => c <= ab.Desde + 0.5).DefaultIfEmpty(muro.Desde).Max();
                double der = muro.Columnas.Where(c => c >= ab.Hasta - 0.5).DefaultIfEmpty(muro.Hasta).Min();

                // Sin dintel, el hueco sube hasta la VE (que hace de dintel) y arriba va relleno liviano.
                double cotaVD = ab.Cabeza + p.AltoVDMm;
                if (p.SinDintel)
                {
                    // nada: lo resuelve la VE
                }
                else if (cotaVD > limiteVE + 0.5)
                    planta.Avisos.Add(ab.Nombre + ": el dintel quedaría dentro de la VE; lo resuelve la VE (no se crea VD).");
                else
                    planta.VigasAberturas.Add(new VigaAbertura
                    {
                        Tipo = "VD", AltoMm = p.AltoVDMm, Muro = muro, Desde = izq, Hasta = der, CotaSuperiorMm = cotaVD, Abertura = ab
                    });

                if (ab.Tipo == TipoAbertura.Ventana && p.VigaBajoAntepecho && ab.Antepecho > p.AltoAntepechoMm)
                    planta.VigasAberturas.Add(new VigaAbertura
                    {
                        Tipo = "Antepecho", AltoMm = p.AltoAntepechoMm, Muro = muro, Desde = izq, Hasta = der,
                        CotaSuperiorMm = ab.Antepecho, Abertura = ab
                    });
            }
        }

        private static void CalcularPanos(PlantaVivienda planta)
        {
            foreach (LineaMuro muro in planta.Muros)
                for (int i = 0; i < muro.Columnas.Count - 1; i++)
                {
                    double a = muro.Columnas[i];
                    double c = muro.Columnas[i + 1];
                    if (!TieneAbertura(muro, a, c) && c - a > 1.0)
                        planta.Panos.Add(new Pano { Muro = muro, Desde = a, Hasta = c });
                }
        }

        /// <summary>
        /// Parte cada muro en los trozos de mampostería reales: nada de muro dentro de CE,
        /// VE, VA, VD, vigas de antepecho ni huecos de aberturas.
        /// </summary>
        private static void CalcularTramos(PlantaVivienda planta)
        {
            ParametrosVivienda p = planta.Parametros;
            double medio = p.LadoColumnaMm / 2.0;
            double topeVE = p.AlturaMm - p.AltoVEMm;
            const double minimo = 10; // mm: trozos más chicos no se crean

            foreach (LineaMuro muro in planta.Muros)
                for (int i = 0; i < muro.Columnas.Count - 1; i++)
                {
                    double a = muro.Columnas[i];
                    double c = muro.Columnas[i + 1];
                    double x0 = a + medio;
                    double x1 = c - medio;
                    if (x1 - x0 < minimo)
                        continue;

                    Abertura ab = muro.Aberturas.FirstOrDefault(o => o.Desde > a - 0.5 && o.Hasta < c + 0.5);
                    if (ab == null)
                    {
                        AgregarTramo(planta, muro, x0, x1, 0, topeVE, null, minimo);
                        continue;
                    }

                    // Paño con abertura: el hueco ocupa todo el ancho entre CE (las jambas son CE).
                    bool hayVD = planta.VigasAberturas.Any(v => v.Abertura == ab && v.Tipo == "VD");
                    bool hayAntepecho = planta.VigasAberturas.Any(v => v.Abertura == ab && v.Tipo == "Antepecho");

                    if (ab.Tipo == TipoAbertura.Ventana)
                    {
                        double topeBajo = hayAntepecho ? ab.Antepecho - p.AltoAntepechoMm : ab.Antepecho;
                        AgregarTramo(planta, muro, x0, x1, 0, topeBajo, null, minimo);
                    }
                    AgregarTramo(planta, muro, x0, x1, ab.Antepecho, Math.Min(ab.Cabeza, topeVE), ab, minimo);
                    if (hayVD)
                        AgregarTramo(planta, muro, x0, x1, ab.Cabeza + p.AltoVDMm, topeVE, null, minimo);
                    else if (p.SinDintel)
                    {
                        // Hueco hasta la VE: lo que la abertura no usa arriba se cierra con chapa.
                        int antes = planta.Tramos.Count;
                        AgregarTramo(planta, muro, x0, x1, ab.Cabeza, topeVE, null, minimo);
                        if (planta.Tramos.Count > antes)
                            planta.Tramos[planta.Tramos.Count - 1].Relleno = true;
                    }
                    else
                        AgregarTramo(planta, muro, x0, x1, ab.Cabeza, topeVE, null, minimo);
                }
        }

        /// <summary>
        /// Corta cada CE donde llegan vigas: arranca sobre la VA (nivel base), termina bajo la VE
        /// y se interrumpe a la altura de cada VD o viga de antepecho que apoya en ella.
        /// </summary>
        private static void CalcularTramosColumna(PlantaVivienda planta)
        {
            ParametrosVivienda p = planta.Parametros;
            double topeVE = p.AlturaMm - p.AltoVEMm;
            const double minimo = 10;
            int numero = 1;

            foreach (PuntoPlano punto in planta.Columnas)
            {
                // Vigas de abertura que terminan en esta columna.
                List<double[]> cortes = new List<double[]>();
                foreach (VigaAbertura v in planta.VigasAberturas)
                {
                    PuntoPlano a = v.Muro.Punto(v.Desde);
                    PuntoPlano c = v.Muro.Punto(v.Hasta);
                    if (Cerca(a, punto) || Cerca(c, punto))
                        cortes.Add(new[] { v.CotaSuperiorMm - v.AltoMm, v.CotaSuperiorMm });
                }

                // Resta los cortes al intervalo [0, bajo VE].
                List<double[]> trozos = new List<double[]> { new[] { 0.0, topeVE } };
                foreach (double[] corte in cortes.OrderBy(x => x[0]))
                {
                    List<double[]> nuevos = new List<double[]>();
                    foreach (double[] t in trozos)
                    {
                        if (corte[1] <= t[0] || corte[0] >= t[1])
                        {
                            nuevos.Add(t);
                            continue;
                        }
                        if (corte[0] - t[0] >= minimo)
                            nuevos.Add(new[] { t[0], corte[0] });
                        if (t[1] - corte[1] >= minimo)
                            nuevos.Add(new[] { corte[1], t[1] });
                    }
                    trozos = nuevos;
                }

                trozos = trozos.Where(t => t[1] - t[0] >= minimo).OrderBy(t => t[0]).ToList();
                for (int i = 0; i < trozos.Count; i++)
                    planta.TramosColumna.Add(new TramoColumna
                    {
                        Punto = punto, Numero = numero, Parte = i + 1, Partes = trozos.Count,
                        Base = trozos[i][0], Tope = trozos[i][1]
                    });
                numero++;
            }
        }

        private static void CalcularTramosVigaEncadenado(PlantaVivienda planta)
        {
            double medio = planta.Parametros.LadoColumnaMm / 2.0;
            foreach (LineaMuro muro in planta.Muros)
            {
                if (muro.EnX)
                {
                    planta.TramosVigaEncadenado.Add(new TramoViga { Muro = muro, Desde = muro.Desde - medio, Hasta = muro.Hasta + medio });
                    continue;
                }

                // Nudos con muros en X (extremos de este muro y cruces/encuentros con ellos).
                List<double> nudos = new List<double>();
                foreach (LineaMuro otro in planta.Muros.Where(m => m.EnX))
                    if (muro.Contiene(new PuntoPlano(muro.Fijo, otro.Fijo), 1.0)
                        && otro.Contiene(new PuntoPlano(muro.Fijo, otro.Fijo), 1.0))
                        AgregarSiLejos(nudos, otro.Fijo, 1.0);
                AgregarSiLejos(nudos, muro.Desde, 1.0);
                AgregarSiLejos(nudos, muro.Hasta, 1.0);
                nudos.Sort();

                for (int i = 0; i < nudos.Count - 1; i++)
                {
                    double desde = nudos[i] + medio;
                    double hasta = nudos[i + 1] - medio;
                    if (hasta - desde > 10)
                        planta.TramosVigaEncadenado.Add(new TramoViga { Muro = muro, Desde = desde, Hasta = hasta });
                }
            }
        }

        private static bool Cerca(PuntoPlano a, PuntoPlano b)
        {
            return Math.Abs(a.X - b.X) < 1.0 && Math.Abs(a.Y - b.Y) < 1.0;
        }

        private static void AgregarTramo(PlantaVivienda planta, LineaMuro muro, double desde, double hasta,
            double baseMm, double topeMm, Abertura portadora, double minimo)
        {
            if (topeMm - baseMm < minimo || hasta - desde < minimo)
                return;
            planta.Tramos.Add(new TramoMuro
            {
                Muro = muro, Desde = desde, Hasta = hasta, Base = baseMm, Tope = topeMm, Portadora = portadora
            });
        }

        // ----------------------------------------------------------------- Verificación

        private static void Verificar(PlantaVivienda planta)
        {
            ParametrosVivienda p = planta.Parametros;
            double t = p.EspesorMuroMm;
            double area = planta.AreaPlantaM2;

            // Densidad de muros por dirección: paños sin aberturas, entre CE, de largo >= mínimo.
            double sumaX = planta.Panos.Where(x => x.Muro.EnX && x.Largo >= p.LargoMinMuroMm - 0.5).Sum(x => x.Largo * t) / 1e6;
            double sumaY = planta.Panos.Where(x => !x.Muro.EnX && x.Largo >= p.LargoMinMuroMm - 0.5).Sum(x => x.Largo * t) / 1e6;
            planta.DensidadXPct = 100.0 * sumaX / area;
            planta.DensidadYPct = 100.0 * sumaY / area;

            Chequear(planta, planta.DensidadXPct >= p.DensidadMinPct,
                "Densidad de muros en X: " + Num(planta.DensidadXPct, "0.00") + " % (mín. " + Num(p.DensidadMinPct, "0.00") + " %) [mínimo SUPUESTO]");
            Chequear(planta, planta.DensidadYPct >= p.DensidadMinPct,
                "Densidad de muros en Y: " + Num(planta.DensidadYPct, "0.00") + " % (mín. " + Num(p.DensidadMinPct, "0.00") + " %) [mínimo SUPUESTO]");

            double relacion = planta.Largo / planta.Ancho;
            Chequear(planta, relacion <= p.RelacionMaxLados + 1e-6,
                "Relación largo/ancho: " + Num(relacion, "0.00") + " (máx. " + Num(p.RelacionMaxLados, "0.00") + ") [SUPUESTO]");

            Chequear(planta, t >= 180 - 0.5, "Espesor de muro: " + Num(t) + " mm (mín. 180 mm, art. 3.4.2)");

            double esbeltez = (p.AlturaMm - p.AltoVEMm) / t;
            Chequear(planta, esbeltez <= p.EsbeltezMax + 1e-6,
                "Esbeltez de paño Ho/t: " + Num(esbeltez, "0.0") + " (máx. " + Num(p.EsbeltezMax, "0.0") + ", art. 8.3 b)");

            double maxPano = planta.Panos.Count == 0 ? 0 : planta.Panos.Max(x => x.Largo);
            Chequear(planta, maxPano <= p.SeparacionMaxColumnasMm + 0.5 && maxPano <= 2 * p.AlturaMm + 0.5,
                "Paño más largo entre CE: " + Num(maxPano) + " mm (máx. " + Num(planta.SeparacionEfectivaMm)
                + " mm = mín. de Tabla 4.1, 2H y área máx./H)");

            double areaPano = maxPano * p.AlturaMm / 1e6;
            Chequear(planta, areaPano <= p.AreaMaxPanoM2 + 1e-6,
                "Área de paño más grande: " + Num(areaPano, "0.00") + " m² (máx. " + Num(p.AreaMaxPanoM2, "0.0") + " m², Tabla 4.1)");

            double ladoMin = Math.Max(2.0 * t / 3.0, 150);
            Chequear(planta, p.LadoColumnaMm >= ladoMin - 0.5,
                "Lado de CE: " + Num(p.LadoColumnaMm) + " mm (mín. " + Num(ladoMin) + " mm, art. 4.5.1)");

            double altoVEMin = Math.Max(t / 2.0, 150);
            Chequear(planta, p.AltoVEMm >= altoVEMin - 0.5,
                "Alto de VE: " + Num(p.AltoVEMm) + " mm (mín. " + Num(altoVEMin) + " mm, art. 4.4.1)");

            // Medidas mínimas libres de los ambientes (lado menor, entre caras de muro).
            List<string> chicos = new List<string>();
            foreach (Ambiente amb in planta.Ambientes)
            {
                double minimo = MinimoLibre(p, amb.Nombre);
                double libre = Math.Min(amb.AnchoMm, amb.ProfundidadMm) - t;
                if (minimo > 0 && libre < minimo - 0.5)
                    chicos.Add(amb.Nombre + " " + Num(libre) + " mm (mín. " + Num(minimo) + ")");
            }
            Chequear(planta, chicos.Count == 0, chicos.Count == 0
                ? "Medidas mínimas libres de ambientes (dormitorio " + Num(p.MinLibreDormitorioMm) + ", baño " + Num(p.MinLibreBanoMm)
                  + ", cocina " + Num(p.MinLibreCocinaMm) + ", estar " + Num(p.MinLibreEstarMm) + " mm)"
                : "Ambientes por debajo del mínimo libre: " + String.Join("; ", chicos) + ". Subí la superficie o bajá dormitorios.");
            if (planta.AberturasMovidas > 0)
                planta.Verificaciones.Add("Se corrieron " + planta.AberturasMovidas + " aberturas para que usen CE existentes (paño mínimo entre CE: "
                    + Num(p.SeparacionMinCEMm) + " mm).");

            if (p.SinDintel)
                planta.Verificaciones.Add("Sin dintel: el hueco llega a la VE, que trabaja como dintel; arriba de cada abertura, relleno liviano (no es mampostería). Verificar que la VE cubra la luz de la abertura.");
            planta.Verificaciones.Add("Armadura mínima CE/VE/VD: 4 Ø8 (arts. 4.4.4 y 4.5.4); estribos Ø6 c/ ≤200 mm, "
                + "c/ ≤100 mm en 600 mm de zona crítica. Antepecho: 2 Ø8. Hormigón H-20, acero ADN 420 (no se modela todavía).");
        }

        private static void Chequear(PlantaVivienda planta, bool cumple, string texto)
        {
            planta.Verificaciones.Add((cumple ? "OK  " : "NO CUMPLE  ") + texto);
            if (!cumple)
                planta.Cumple = false;
        }

        /// <summary>Texto con medidas, ambientes, verificaciones y avisos para el WPF y el cartel.</summary>
        internal static string Resumen(PlantaVivienda planta)
        {
            List<string> lineas = new List<string>();
            lineas.Add("Planta a ejes: " + Num(planta.Largo) + " x " + Num(planta.Ancho) + " mm" + (planta.Contorno.Count > 4 ? " (en L)" : "") + "  ("
                + Num(planta.AreaEjesM2, "0.0") + " m² a ejes, "
                + Num(planta.AreaPlantaM2, "0.0") + " m² cubiertos)");
            lineas.Add("Ambientes:");
            foreach (Ambiente a in planta.Ambientes)
                lineas.Add("  • " + a.Nombre + ": " + Num(a.AnchoMm) + " x " + Num(a.ProfundidadMm) + " mm ("
                    + Num(a.AreaM2, "0.0") + " m² a ejes)");
            lineas.Add("Elementos: " + planta.Tramos.Count(x => x.Portadora == null && !x.Relleno) + " trozos de muro, "
                + planta.Tramos.Count(x => x.Relleno) + " rellenos livianos, " + planta.Columnas.Count + " CE (" + planta.TramosColumna.Count + " trozos entre vigas), "
                + planta.TramosVigaEncadenado.Count + " VE, " + planta.TramosVigaEncadenado.Count + " VA, "
                + planta.VigasAberturas.Count(v => v.Tipo == "VD") + " VD, "
                + planta.VigasAberturas.Count(v => v.Tipo == "Antepecho") + " antepechos, "
                + planta.Aberturas.Count + " aberturas.");
            lineas.Add("");
            lineas.Add(planta.Cumple ? "Verificaciones (todas cumplen):" : "Verificaciones (hay incumplimientos):");
            lineas.AddRange(planta.Verificaciones.Select(v => "  " + v));
            if (planta.Avisos.Count > 0)
            {
                lineas.Add("");
                lineas.Add("Avisos:");
                lineas.AddRange(planta.Avisos.Select(v => "  • " + v));
            }
            return String.Join(Environment.NewLine, lineas);
        }

        // ----------------------------------------------------------------- Utilidades

        /// <summary>True si otro muro llega a este eje dentro del hueco [a, c] o de sus jambas.</summary>
        private static bool HayEncuentroEntre(PlantaVivienda planta, LineaMuro muro, double a, double c)
        {
            double medio = planta.Parametros.LadoColumnaMm / 2.0;
            foreach (LineaMuro otro in planta.Muros)
            {
                if (ReferenceEquals(otro, muro))
                    continue;
                foreach (PuntoPlano extremo in new[] { otro.Punto(otro.Desde), otro.Punto(otro.Hasta) })
                {
                    if (!muro.Contiene(extremo, 1.0))
                        continue;
                    double pos = muro.EnX ? extremo.X : extremo.Y;
                    // Un encuentro pegado al borde (su CE hace de jamba) no molesta.
                    if (pos > a - medio + 1.0 && pos < c + medio - 1.0)
                        return true;
                }
            }
            return false;
        }

        private static bool TieneAbertura(LineaMuro muro, double a, double c)
        {
            return muro.Aberturas.Any(ab => ab.Desde > a - 0.5 && ab.Hasta < c + 0.5);
        }

        private static void AgregarSiLejos(List<double> lista, double valor, double tolerancia)
        {
            if (!lista.Any(v => Math.Abs(v - valor) < tolerancia))
                lista.Add(valor);
        }

        /// <summary>Corta el largo total en tramos proporcionales a los pesos (múltiplos de 50 mm).</summary>
        private static List<double> Repartir(double total, IList<double> pesos)
        {
            double suma = pesos.Sum();
            List<double> cortes = new List<double> { 0 };
            double acumulado = 0;
            for (int i = 0; i < pesos.Count - 1; i++)
            {
                acumulado += pesos[i];
                cortes.Add(Redondear(total * acumulado / suma));
            }
            cortes.Add(total);
            return cortes;
        }

        private static double Redondear(double mm, double paso = 50)
        {
            return Math.Round(mm / paso) * paso;
        }

        internal static string Num(double valor, string formato = "0")
        {
            return valor.ToString(formato, CultureInfo.CurrentCulture);
        }
    }
}
