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
    internal sealed class ParametrosVivienda
    {
        // Programa
        public int Dormitorios = 2;
        public int Banos = 1;
        public bool CocinaSeparada = true;
        public double SuperficieM2 = 70;      // a ejes de muros
        public double RelacionLados = 1.6;    // largo / ancho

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
        public bool Exterior;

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
        public double ProfundidadFrente;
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
        public bool Cumple = true;
        public double DensidadXPct;
        public double DensidadYPct;
        public double SeparacionEfectivaMm;

        public double AreaPlantaM2
        {
            get
            {
                double t = Parametros.EspesorMuroMm;
                return (Largo + t) * (Ancho + t) / 1e6;
            }
        }
    }

    internal static class DisenoVivienda
    {
        private const double PesoDormitorio = 3200;
        private const double PesoBano = 1800;
        private const double PesoEstar = 5000;
        private const double PesoCocina = 2800;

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
            planta.ProfundidadFrente = Redondear(planta.Ancho / 2.0);

            // 2. Ambientes: franja de frente (estar/cocina) y franja de fondo (dormitorios/baños).
            List<KeyValuePair<string, double>> fondo = new List<KeyValuePair<string, double>>();
            fondo.Add(new KeyValuePair<string, double>("Dormitorio 1", PesoDormitorio));
            for (int i = 1; i <= p.Banos; i++)
                fondo.Add(new KeyValuePair<string, double>(p.Banos == 1 ? "Baño" : "Baño " + i, PesoBano));
            for (int i = 2; i <= p.Dormitorios; i++)
                fondo.Add(new KeyValuePair<string, double>("Dormitorio " + i, PesoDormitorio));

            List<KeyValuePair<string, double>> frente = new List<KeyValuePair<string, double>>();
            if (p.CocinaSeparada)
            {
                frente.Add(new KeyValuePair<string, double>("Estar-comedor", PesoEstar));
                frente.Add(new KeyValuePair<string, double>("Cocina", PesoCocina));
            }
            else
            {
                frente.Add(new KeyValuePair<string, double>("Estar-comedor-cocina", PesoEstar + PesoCocina));
            }

            List<double> cortesFondo = Repartir(planta.Largo, fondo.Select(f => f.Value).ToList());
            List<double> cortesFrente = Repartir(planta.Largo, frente.Select(f => f.Value).ToList());

            for (int i = 0; i < frente.Count; i++)
                planta.Ambientes.Add(new Ambiente
                {
                    Nombre = frente[i].Key,
                    X0 = cortesFrente[i], X1 = cortesFrente[i + 1],
                    Y0 = 0, Y1 = planta.ProfundidadFrente
                });
            for (int i = 0; i < fondo.Count; i++)
                planta.Ambientes.Add(new Ambiente
                {
                    Nombre = fondo[i].Key,
                    X0 = cortesFondo[i], X1 = cortesFondo[i + 1],
                    Y0 = planta.ProfundidadFrente, Y1 = planta.Ancho
                });

            // 3. Muros sobre ejes.
            LineaMuro muroFrente = AgregarMuro(planta, "Frente", true, 0, 0, planta.Largo, true);
            LineaMuro muroFondo = AgregarMuro(planta, "Fondo", true, planta.Ancho, 0, planta.Largo, true);
            AgregarMuro(planta, "Lateral izquierdo", false, 0, 0, planta.Ancho, true);
            AgregarMuro(planta, "Lateral derecho", false, planta.Largo, 0, planta.Ancho, true);
            LineaMuro muroCentral = AgregarMuro(planta, "Muro central", true, planta.ProfundidadFrente, 0, planta.Largo, false);

            List<LineaMuro> divisoriosFrente = new List<LineaMuro>();
            for (int i = 1; i < cortesFrente.Count - 1; i++)
                divisoriosFrente.Add(AgregarMuro(planta, "Divisorio frente " + i, false, cortesFrente[i], 0, planta.ProfundidadFrente, false));
            for (int i = 1; i < cortesFondo.Count - 1; i++)
                AgregarMuro(planta, "Divisorio fondo " + i, false, cortesFondo[i], planta.ProfundidadFrente, planta.Ancho, false);

            // 4. Aberturas.
            double medio = p.LadoColumnaMm / 2.0;
            foreach (Ambiente amb in planta.Ambientes)
            {
                bool esFrente = amb.Y0 < 1;
                bool esBano = amb.Nombre.StartsWith("Baño", StringComparison.Ordinal);
                if (esFrente)
                {
                    if (amb.Nombre.StartsWith("Estar", StringComparison.Ordinal))
                    {
                        // Puerta de entrada en la primera mitad del frente, ventana en la segunda.
                        double mitad = (amb.X0 + amb.X1) / 2.0;
                        AgregarAbertura(planta, muroFrente, TipoAbertura.Puerta, "Puerta de entrada", amb.X0, mitad,
                            p.PuertaExteriorAnchoMm, 0, p.PuertaAltoMm, false, true);
                        AgregarAbertura(planta, muroFrente, TipoAbertura.Ventana, "Ventana " + amb.Nombre, mitad, amb.X1,
                            p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);
                    }
                    else
                    {
                        AgregarAbertura(planta, muroFrente, TipoAbertura.Ventana, "Ventana " + amb.Nombre, amb.X0, amb.X1,
                            p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);
                    }
                }
                else
                {
                    // Puerta interior sobre el muro central, pegada a la columna de un extremo del
                    // ambiente. Si ahí llega un divisorio del frente, se prueba el otro extremo.
                    double desde = amb.X0 + medio;
                    double hasta = amb.X1 - medio;
                    if (!HayEncuentroEntre(planta, muroCentral, desde, desde + p.PuertaInteriorAnchoMm))
                        AgregarAberturaFija(planta, muroCentral, TipoAbertura.Puerta, "Puerta " + amb.Nombre,
                            desde, desde + p.PuertaInteriorAnchoMm, amb.X0, amb.X1, 0, p.PuertaAltoMm, false, false);
                    else if (!HayEncuentroEntre(planta, muroCentral, hasta - p.PuertaInteriorAnchoMm, hasta))
                        AgregarAberturaFija(planta, muroCentral, TipoAbertura.Puerta, "Puerta " + amb.Nombre,
                            hasta - p.PuertaInteriorAnchoMm, hasta, amb.X0, amb.X1, 0, p.PuertaAltoMm, false, false);
                    else
                        planta.Avisos.Add("Puerta " + amb.Nombre + ": un muro del frente llega justo donde iría; no se colocó.");

                    if (esBano)
                        AgregarAbertura(planta, muroFondo, TipoAbertura.Ventana, "Ventana " + amb.Nombre, amb.X0, amb.X1,
                            p.VentanaBanoAnchoMm, p.VentanaBanoAntepechoMm, p.VentanaBanoAltoMm, true, true);
                    else
                        AgregarAbertura(planta, muroFondo, TipoAbertura.Ventana, "Ventana " + amb.Nombre, amb.X0, amb.X1,
                            p.VentanaAnchoMm, p.VentanaAntepechoMm, p.VentanaAltoMm, false, true);
                }
            }

            // Puerta cocina -> estar, junto al muro central.
            if (p.CocinaSeparada && divisoriosFrente.Count > 0)
            {
                LineaMuro div = divisoriosFrente[0];
                double hasta = div.Hasta - medio;
                AgregarAberturaFija(planta, div, TipoAbertura.Puerta, "Puerta Cocina",
                    hasta - p.PuertaInteriorAnchoMm, hasta, div.Desde, div.Hasta, 0, p.PuertaAltoMm, false, false);
            }

            // 5. Columnas de encadenado (CE).
            planta.SeparacionEfectivaMm = Math.Min(p.SeparacionMaxColumnasMm,
                Math.Min(2.0 * p.AlturaMm, p.AreaMaxPanoM2 * 1e6 / p.AlturaMm));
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
                Antepecho = antepecho, Alto = alto, EsBano = esBano, Exterior = exterior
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
            lineas.Add("Planta a ejes: " + Num(planta.Largo) + " x " + Num(planta.Ancho) + " mm  ("
                + Num(planta.Largo * planta.Ancho / 1e6, "0.0") + " m² a ejes, "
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
