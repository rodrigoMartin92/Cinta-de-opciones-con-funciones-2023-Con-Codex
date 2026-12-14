using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Qué se compara contra qué (opciones del combobox del Panel 1, en el mismo orden).</summary>
    internal enum TipoChequeoInterferencias
    {
        InstalacionesContraMurosYPisos = 0,
        MurosContraMuros = 1,
        InstalacionesContraEstructura = 2,
        InstalacionesEntreSi = 3,
        ArquitecturaYEstructura = 4,
        TodoContraTodo = 5
    }

    /// <summary>Opciones leídas del Panel 1 (todo copiado como datos, sin objetos de la API).</summary>
    internal sealed class ConfiguracionInterferencias
    {
        internal TipoChequeoInterferencias Chequeo { get; set; }
        internal bool SoloVistaActiva { get; set; }
        internal bool UsarSeleccionComoGrupoA { get; set; }
        internal bool IncluirVinculos { get; set; }
        internal bool IgnorarUnidos { get; set; }
        /// <summary>Por debajo de este volumen (m³) el choque se considera un contacto mínimo y se descarta.</summary>
        internal double VolumenMinimoM3 { get; set; }
    }

    /// <summary>Una fila de la tabla de interferencias del Panel 1.</summary>
    public sealed class ResultadoInterferencia
    {
        public int Numero { get; internal set; }
        public string Tipo { get; internal set; }
        public string ElementoA { get; internal set; }
        public string ElementoB { get; internal set; }
        public string Origen { get; internal set; }
        public string Volumen { get; internal set; }
        public string Ubicacion { get; internal set; }
        public string Detalle { get; internal set; }

        /// <summary>Volumen en m³ para ordenar; -1 si Revit no pudo medirlo.</summary>
        public double VolumenM3 { get; internal set; }

        // Datos internos para resaltar y hacer zoom (coordenadas del modelo anfitrión, en pies).
        internal string ClaveDocumento { get; set; }
        internal ElementId IdA { get; set; }
        /// <summary>Id del elemento B si está en el modelo anfitrión; null si está en un vínculo.</summary>
        internal ElementId IdB { get; set; }
        /// <summary>Instancia del vínculo cuando B está en un modelo vinculado.</summary>
        internal ElementId IdVinculo { get; set; }
        internal XYZ CajaMin { get; set; }
        internal XYZ CajaMax { get; set; }
        internal XYZ Centro { get; set; }
    }

    /// <summary>Resultado completo de una búsqueda, para el texto de resumen del panel.</summary>
    internal sealed class ResumenInterferencias
    {
        internal List<ResultadoInterferencia> Resultados { get; set; }
        internal int ElementosA { get; set; }
        internal int ElementosB { get; set; }
        internal int Descartadas { get; set; }
        internal int VinculosRevisados { get; set; }
        internal int VinculosSinCargar { get; set; }
        internal bool Truncado { get; set; }
        internal string Mensaje { get; set; }
    }

    /// <summary>
    /// Detección de interferencias (choques) entre elementos del modelo y de modelos vinculados.
    /// Pasos: 1) BoundingBoxIntersectsFilter como filtro rápido; 2) ElementIntersectsElementFilter /
    /// ElementIntersectsSolidFilter para confirmar que los sólidos se tocan; 3) BooleanOperationsUtils
    /// (Intersect) para medir el volumen del choque y descartar contactos mínimos; 4) ReferenceIntersector
    /// para ubicar por dónde una instalación lineal atraviesa un muro, piso, cubierta o cielorraso.
    /// Los vínculos se revisan con RevitLinkInstance.GetTotalTransform().
    /// Todo se ejecuta en contexto de la API (desde RequestHandler).
    /// </summary>
    internal static class DetectorInterferencias
    {
        private const int MaximoResultados = 1000;
        private const double MargenZoomMm = 1000;
        private const double MargenCajaSeccionMm = 600;
        private const string NombreVista3D = "Interferencias (complemento)";

        private static readonly BuiltInCategory[] CategoriasInstalaciones =
        {
            BuiltInCategory.OST_PipeCurves,
            BuiltInCategory.OST_FlexPipeCurves,
            BuiltInCategory.OST_PipeFitting,
            BuiltInCategory.OST_PipeAccessory,
            BuiltInCategory.OST_DuctCurves,
            BuiltInCategory.OST_FlexDuctCurves,
            BuiltInCategory.OST_DuctFitting,
            BuiltInCategory.OST_DuctAccessory,
            BuiltInCategory.OST_CableTray,
            BuiltInCategory.OST_CableTrayFitting,
            BuiltInCategory.OST_Conduit,
            BuiltInCategory.OST_ConduitFitting
        };

        private static readonly BuiltInCategory[] CategoriasMurosYPisos =
        {
            BuiltInCategory.OST_Walls,
            BuiltInCategory.OST_Floors,
            BuiltInCategory.OST_Roofs,
            BuiltInCategory.OST_Ceilings
        };

        private static readonly BuiltInCategory[] CategoriasEstructura =
        {
            BuiltInCategory.OST_StructuralColumns,
            BuiltInCategory.OST_StructuralFraming,
            BuiltInCategory.OST_StructuralFoundation,
            BuiltInCategory.OST_Floors,
            BuiltInCategory.OST_Walls
        };

        private static readonly BuiltInCategory[] CategoriasArquitecturaYEstructura =
        {
            BuiltInCategory.OST_Walls,
            BuiltInCategory.OST_Floors,
            BuiltInCategory.OST_Roofs,
            BuiltInCategory.OST_Ceilings,
            BuiltInCategory.OST_Columns,
            BuiltInCategory.OST_StructuralColumns,
            BuiltInCategory.OST_StructuralFraming,
            BuiltInCategory.OST_StructuralFoundation,
            BuiltInCategory.OST_Stairs
        };

        // Elementos pintados de rojo por "Resaltar en la vista activa", para poder quitarlo.
        private static readonly HashSet<ElementId> _resaltados = new HashSet<ElementId>();
        private static ElementId _vistaResaltada;
        private static string _documentoResaltado;

        // ------------------------------------------------------------------ Búsqueda

        internal static ResumenInterferencias Buscar(UIApplication uiApplication, ConfiguracionInterferencias config)
        {
            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            Document document = uiDocument.Document;
            ResumenInterferencias resumen = new ResumenInterferencias { Resultados = new List<ResultadoInterferencia>() };

            if (document.IsFamilyDocument)
            {
                resumen.Mensaje = "Esta herramienta necesita un documento de proyecto.";
                return resumen;
            }

            View vistaActiva = document.ActiveView;
            bool filtrarPorVista = config.SoloVistaActiva && vistaActiva != null && PuedeFiltrarPorVista(vistaActiva);

            BuiltInCategory[] categoriasA, categoriasB;
            CategoriasDelChequeo(config.Chequeo, out categoriasA, out categoriasB);

            // Grupo A: la selección actual o las categorías del chequeo.
            List<Element> grupoA;
            if (config.UsarSeleccionComoGrupoA)
            {
                grupoA = uiDocument.Selection.GetElementIds()
                    .Select(id => document.GetElement(id))
                    .Where(e => e != null && !(e is ElementType) && e.Category != null && !(e is RevitLinkInstance))
                    .ToList();
                if (grupoA.Count == 0)
                {
                    resumen.Mensaje = "Marcaste \"Usar la selección como grupo A\" pero no hay elementos seleccionados en Revit.";
                    return resumen;
                }
            }
            else
            {
                grupoA = Recolectar(document, categoriasA, filtrarPorVista ? vistaActiva.Id : null).ToList();
            }

            List<Element> grupoB = Recolectar(document, categoriasB, filtrarPorVista ? vistaActiva.Id : null).ToList();
            List<ElementId> idsB = grupoB.Select(e => e.Id).ToList();

            resumen.ElementosA = grupoA.Count;
            resumen.ElementosB = grupoB.Count;

            string claveDocumento = ClaveDe(document);
            View3D vista3D = BuscarVista3DParaRayos(document);
            Dictionary<string, List<Solid>> cacheSolidos = new Dictionary<string, List<Solid>>();
            HashSet<string> paresVistos = new HashSet<string>();
            int descartadas = 0;

            // 1) Modelo anfitrión contra modelo anfitrión.
            foreach (Element a in grupoA)
            {
                if (resumen.Resultados.Count >= MaximoResultados)
                    break;
                if (idsB.Count == 0)
                    break;

                List<Solid> solidosA = Solidos(a, null, cacheSolidos);
                BoundingBoxXYZ cajaA = a.get_BoundingBox(null);
                if (solidosA.Count == 0 || cajaA == null)
                    continue;

                foreach (Element b in CandidatosEnAnfitrion(document, a, solidosA, cajaA, idsB))
                {
                    if (b.Id == a.Id)
                        continue;
                    string clavePar = ClavePar(a.UniqueId, b.UniqueId, null);
                    if (!paresVistos.Add(clavePar))
                        continue;
                    if (config.IgnorarUnidos && EstanUnidos(document, a, b))
                        continue;

                    List<Solid> solidosB = Solidos(b, null, cacheSolidos);
                    ResultadoInterferencia resultado = Evaluar(document, a, solidosA, b, solidosB, null, null, vista3D, config);
                    if (resultado == null)
                    {
                        descartadas++;
                        continue;
                    }
                    resultado.ClaveDocumento = claveDocumento;
                    resultado.Origen = "Modelo";
                    resumen.Resultados.Add(resultado);
                    if (resumen.Resultados.Count >= MaximoResultados)
                        break;
                }
            }

            // 2) Modelo anfitrión contra modelos vinculados (en las dos direcciones: A del modelo
            //    contra B del vínculo y B del modelo contra A del vínculo).
            if (config.IncluirVinculos && resumen.Resultados.Count < MaximoResultados)
            {
                foreach (RevitLinkInstance vinculo in new FilteredElementCollector(document)
                    .OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
                {
                    Document documentoVinculo = vinculo.GetLinkDocument();
                    if (documentoVinculo == null)
                    {
                        resumen.VinculosSinCargar++;
                        continue;
                    }
                    resumen.VinculosRevisados++;
                    Transform transformacion = vinculo.GetTotalTransform();

                    descartadas += CompararContraVinculo(document, grupoA, categoriasB, vinculo, documentoVinculo,
                        transformacion, vista3D, config, cacheSolidos, paresVistos, claveDocumento, resumen);

                    if (!config.UsarSeleccionComoGrupoA)
                    {
                        descartadas += CompararContraVinculo(document, grupoB, categoriasA, vinculo, documentoVinculo,
                            transformacion, vista3D, config, cacheSolidos, paresVistos, claveDocumento, resumen);
                    }
                    if (resumen.Resultados.Count >= MaximoResultados)
                        break;
                }
            }

            resumen.Truncado = resumen.Resultados.Count >= MaximoResultados;
            resumen.Descartadas = descartadas;
            for (int i = 0; i < resumen.Resultados.Count; i++)
                resumen.Resultados[i].Numero = i + 1;
            return resumen;
        }

        private static int CompararContraVinculo(
            Document document,
            List<Element> elementosAnfitrion,
            BuiltInCategory[] categoriasVinculo,
            RevitLinkInstance vinculo,
            Document documentoVinculo,
            Transform transformacion,
            View3D vista3D,
            ConfiguracionInterferencias config,
            Dictionary<string, List<Solid>> cacheSolidos,
            HashSet<string> paresVistos,
            string claveDocumento,
            ResumenInterferencias resumen)
        {
            int descartadas = 0;
            List<ElementId> idsVinculo = Recolectar(documentoVinculo, categoriasVinculo, null).Select(e => e.Id).ToList();
            if (idsVinculo.Count == 0)
                return 0;

            Transform inversa = transformacion.Inverse;
            string nombreVinculo = vinculo.Name;

            foreach (Element a in elementosAnfitrion)
            {
                if (resumen.Resultados.Count >= MaximoResultados)
                    break;

                List<Solid> solidosA = Solidos(a, null, cacheSolidos);
                BoundingBoxXYZ cajaA = a.get_BoundingBox(null);
                if (solidosA.Count == 0 || cajaA == null)
                    continue;

                // El elemento del modelo se lleva a coordenadas del vínculo para filtrar allá.
                XYZ minEnVinculo, maxEnVinculo;
                TransformarCaja(cajaA.Min, cajaA.Max, inversa, out minEnVinculo, out maxEnVinculo);

                FilteredElementCollector candidatos = new FilteredElementCollector(documentoVinculo, idsVinculo)
                    .WherePasses(new BoundingBoxIntersectsFilter(new Outline(minEnVinculo, maxEnVinculo)));

                ElementFilter filtroSolidos = FiltroPorSolidos(solidosA.Select(s => SolidUtils.CreateTransformed(s, inversa)).ToList());
                if (filtroSolidos != null)
                    candidatos = candidatos.WherePasses(filtroSolidos);

                foreach (Element b in candidatos)
                {
                    string clavePar = ClavePar(a.UniqueId, b.UniqueId, vinculo.UniqueId);
                    if (!paresVistos.Add(clavePar))
                        continue;

                    // Sólidos del vínculo llevados a coordenadas del modelo anfitrión.
                    List<Solid> solidosB = Solidos(b, transformacion, cacheSolidos, vinculo.UniqueId);
                    ResultadoInterferencia resultado = Evaluar(document, a, solidosA, b, solidosB, transformacion, vinculo, vista3D, config);
                    if (resultado == null)
                    {
                        descartadas++;
                        continue;
                    }
                    resultado.ClaveDocumento = claveDocumento;
                    resultado.Origen = "Vínculo: " + nombreVinculo;
                    resultado.IdVinculo = vinculo.Id;
                    resultado.IdB = null;
                    resumen.Resultados.Add(resultado);
                    if (resumen.Resultados.Count >= MaximoResultados)
                        break;
                }
            }
            return descartadas;
        }

        /// <summary>Filtro rápido por caja + filtro exacto por geometría, dentro del modelo anfitrión.</summary>
        private static IEnumerable<Element> CandidatosEnAnfitrion(
            Document document, Element a, List<Solid> solidosA, BoundingBoxXYZ cajaA, ICollection<ElementId> idsB)
        {
            FilteredElementCollector colector = new FilteredElementCollector(document, idsB)
                .WherePasses(new BoundingBoxIntersectsFilter(new Outline(cajaA.Min, cajaA.Max)));

            ElementFilter filtroExacto;
            try
            {
                filtroExacto = new ElementIntersectsElementFilter(a);
            }
            catch (Exception)
            {
                // Algunos elementos no son aceptados por ElementIntersectsElementFilter:
                // se usa su sólido directamente.
                filtroExacto = FiltroPorSolidos(solidosA);
            }

            List<Element> candidatos;
            try
            {
                candidatos = filtroExacto == null ? colector.ToList() : colector.WherePasses(filtroExacto).ToList();
            }
            catch (Exception)
            {
                // Si el filtro exacto falla con este elemento, se sigue con el filtro de cajas
                // y el volumen booleano decide.
                candidatos = new FilteredElementCollector(document, idsB)
                    .WherePasses(new BoundingBoxIntersectsFilter(new Outline(cajaA.Min, cajaA.Max)))
                    .ToList();
            }
            return candidatos;
        }

        private static ElementFilter FiltroPorSolidos(IList<Solid> solidos)
        {
            List<ElementFilter> filtros = new List<ElementFilter>();
            foreach (Solid solido in solidos)
            {
                try
                {
                    filtros.Add(new ElementIntersectsSolidFilter(solido));
                }
                catch (Exception)
                {
                    // Sólido no aceptado por el filtro: se omite.
                }
            }
            if (filtros.Count == 0)
                return null;
            if (filtros.Count == 1)
                return filtros[0];
            return new LogicalOrFilter(filtros);
        }

        /// <summary>
        /// Mide el choque. Devuelve null si es un contacto mínimo (volumen menor al indicado).
        /// solidosB ya vienen en coordenadas del modelo anfitrión.
        /// </summary>
        private static ResultadoInterferencia Evaluar(
            Document document,
            Element a, List<Solid> solidosA,
            Element b, List<Solid> solidosB,
            Transform transformacionB,
            RevitLinkInstance vinculo,
            View3D vista3D,
            ConfiguracionInterferencias config)
        {
            if (solidosB.Count == 0)
                return null;

            double volumenPies3 = 0;
            bool medido = true;
            double sx = 0, sy = 0, sz = 0;
            XYZ min = null, max = null;

            foreach (Solid sa in solidosA)
            {
                foreach (Solid sb in solidosB)
                {
                    Solid interseccion;
                    try
                    {
                        interseccion = BooleanOperationsUtils.ExecuteBooleanOperation(sa, sb, BooleanOperationsType.Intersect);
                    }
                    catch (Exception)
                    {
                        // Revit no siempre puede operar geometrías complejas.
                        medido = false;
                        continue;
                    }
                    if (interseccion == null || interseccion.Volume <= 1e-9)
                        continue;

                    double v = interseccion.Volume;
                    XYZ c = interseccion.ComputeCentroid();
                    volumenPies3 += v;
                    sx += c.X * v; sy += c.Y * v; sz += c.Z * v;

                    BoundingBoxXYZ caja = interseccion.GetBoundingBox();
                    XYZ cmin, cmax;
                    TransformarCaja(caja.Min, caja.Max, caja.Transform, out cmin, out cmax);
                    Ampliar(ref min, ref max, cmin, cmax);
                }
            }

            double volumenM3 = UnitUtils.ConvertFromInternalUnits(volumenPies3, UnitTypeId.CubicMeters);
            bool hayVolumen = volumenPies3 > 1e-9;

            if (hayVolumen || medido)
            {
                // Con el volumen medido, se descartan los contactos mínimos.
                if (volumenM3 < config.VolumenMinimoM3)
                    return null;
                if (!hayVolumen && config.VolumenMinimoM3 > 0)
                    return null;
            }

            // Si no hay volumen medible, la caja del choque es el cruce de las dos cajas.
            if (min == null)
            {
                XYZ aMin, aMax, bMin, bMax;
                if (!CajaDe(a, null, out aMin, out aMax) || !CajaDe(b, transformacionB, out bMin, out bMax))
                    return null;
                min = new XYZ(Math.Max(aMin.X, bMin.X), Math.Max(aMin.Y, bMin.Y), Math.Max(aMin.Z, bMin.Z));
                max = new XYZ(Math.Min(aMax.X, bMax.X), Math.Min(aMax.Y, bMax.Y), Math.Min(aMax.Z, bMax.Z));
                if (min.X > max.X || min.Y > max.Y || min.Z > max.Z)
                {
                    XYZ medio = (min + max) / 2;
                    min = medio; max = medio;
                }
            }

            XYZ centro = hayVolumen ? new XYZ(sx / volumenPies3, sy / volumenPies3, sz / volumenPies3) : (min + max) / 2;

            ResultadoInterferencia resultado = new ResultadoInterferencia
            {
                IdA = a.Id,
                IdB = b.Id,
                ElementoA = Describir(a),
                ElementoB = Describir(b),
                VolumenM3 = medido || hayVolumen ? volumenM3 : -1,
                Volumen = hayVolumen
                    ? volumenM3.ToString("0.000000", CultureInfo.CurrentCulture)
                    : (medido ? "0 (contacto)" : "no medible"),
                Tipo = hayVolumen ? "Choque" : (medido ? "Contacto" : "Choque (sin medir)"),
                CajaMin = min,
                CajaMax = max,
                Centro = centro,
                Ubicacion = TextoPunto(centro),
                Detalle = ""
            };

            // Instalación lineal que atraviesa un muro, piso, cubierta o cielorraso.
            DescribirTravesia(document, a, null, b, transformacionB, solidosA, solidosB, vista3D, resultado);
            return resultado;
        }

        /// <summary>
        /// Si uno de los dos es una instalación lineal (tubería, conducto, bandeja, caño) y el otro
        /// un muro/piso/cubierta/cielorraso, calcula por dónde entra y sale. Para elementos del modelo
        /// usa ReferenceIntersector; si no encuentra caras (elemento oculto en la vista 3D) o el
        /// obstáculo está en un vínculo, intersecta el eje con el sólido.
        /// </summary>
        private static void DescribirTravesia(
            Document document,
            Element a, Transform transformacionA,
            Element b, Transform transformacionB,
            List<Solid> solidosA, List<Solid> solidosB,
            View3D vista3D,
            ResultadoInterferencia resultado)
        {
            Element instalacion, obstaculo;
            Transform tInstalacion, tObstaculo;
            List<Solid> solidosObstaculo;
            if (a is MEPCurve && NombreObstaculo(b) != null)
            {
                instalacion = a; tInstalacion = transformacionA;
                obstaculo = b; tObstaculo = transformacionB; solidosObstaculo = solidosB;
            }
            else if (b is MEPCurve && NombreObstaculo(a) != null)
            {
                instalacion = b; tInstalacion = transformacionB;
                obstaculo = a; tObstaculo = transformacionA; solidosObstaculo = solidosA;
            }
            else
            {
                return;
            }

            LocationCurve ubicacion = instalacion.Location as LocationCurve;
            Line eje = ubicacion == null ? null : ubicacion.Curve as Line;
            if (eje == null)
                return;
            if (tInstalacion != null)
                eje = (Line)eje.CreateTransformed(tInstalacion);

            List<XYZ> puntos = new List<XYZ>();

            // ReferenceIntersector solo funciona sobre elementos del modelo anfitrión.
            if (tObstaculo == null && vista3D != null)
            {
                try
                {
                    ReferenceIntersector rayo = new ReferenceIntersector(obstaculo.Id, FindReferenceTarget.Face, vista3D);
                    XYZ origen = eje.GetEndPoint(0);
                    double largo = eje.Length;
                    puntos = rayo.Find(origen, eje.Direction)
                        .Where(r => r.Proximity <= largo + 1e-6)
                        .OrderBy(r => r.Proximity)
                        .Select(r => r.GetReference().GlobalPoint)
                        .ToList();
                }
                catch (Exception)
                {
                    puntos.Clear();
                }
            }

            bool atraviesa;
            if (puntos.Count >= 2)
            {
                atraviesa = true;
                puntos = new List<XYZ> { puntos.First(), puntos.Last() };
            }
            else
            {
                // Sin caras encontradas por el rayo: se intersecta el eje con el sólido.
                puntos.Clear();
                foreach (Solid solido in solidosObstaculo)
                {
                    try
                    {
                        SolidCurveIntersection cruce = solido.IntersectWithCurve(eje,
                            new SolidCurveIntersectionOptions { ResultType = SolidCurveIntersectionMode.CurveSegmentsInside });
                        for (int i = 0; i < cruce.SegmentCount; i++)
                        {
                            Curve tramo = cruce.GetCurveSegment(i);
                            puntos.Add(tramo.GetEndPoint(0));
                            puntos.Add(tramo.GetEndPoint(1));
                        }
                    }
                    catch (Exception)
                    {
                        // Sólido no apto para intersección con curvas.
                    }
                }
                if (puntos.Count < 2)
                    return;
                XYZ inicio = eje.GetEndPoint(0);
                puntos = puntos.OrderBy(p => p.DistanceTo(inicio)).ToList();
                puntos = new List<XYZ> { puntos.First(), puntos.Last() };
                // Si el tramo interior toca un extremo del eje, la instalación termina adentro.
                double tolerancia = UnitUtils.ConvertToInternalUnits(1, UnitTypeId.Millimeters);
                atraviesa = puntos[0].DistanceTo(eje.GetEndPoint(0)) > tolerancia
                    && puntos[1].DistanceTo(eje.GetEndPoint(1)) > tolerancia;
            }

            string nombre = NombreObstaculo(obstaculo);
            resultado.Tipo = (atraviesa ? "Atraviesa " : "Termina dentro de ") + nombre;
            XYZ medio = (puntos[0] + puntos[1]) / 2;
            resultado.Centro = medio;
            resultado.Ubicacion = TextoPunto(medio);
            resultado.Detalle = "Entra en " + TextoPunto(puntos[0]) + "; sale en " + TextoPunto(puntos[1])
                + " (recorrido " + Mm(puntos[0].DistanceTo(puntos[1])) + " mm)";
        }

        private static string NombreObstaculo(Element e)
        {
            if (e is Wall) return "muro";
            if (e is Floor) return "piso/losa";
            if (e is RoofBase) return "cubierta";
            if (e is Ceiling) return "cielorraso";
            return null;
        }

        // ------------------------------------------------------------------ Resaltar y zoom

        /// <summary>Selecciona los elementos del choque y hace zoom en la vista activa.</summary>
        internal static void MostrarEnVistaActiva(UIApplication uiApplication, ResultadoInterferencia resultado)
        {
            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            Document document = uiDocument.Document;
            if (!MismoDocumento(document, resultado))
                return;

            List<ElementId> ids = IdsExistentes(document, resultado);
            uiDocument.Selection.SetElementIds(ids);

            View vista = document.ActiveView;
            UIView uiView = uiDocument.GetOpenUIViews().FirstOrDefault(v => v.ViewId == vista.Id);
            if (uiView == null || vista is ViewSheet || vista is ViewSchedule)
            {
                AvisosRevit.Mostrar("Interferencias", "No se pudo hacer zoom",
                    "La vista activa no admite zoom a un punto del modelo. Abrí una planta, corte o vista 3D.");
                return;
            }

            double margen = UnitUtils.ConvertToInternalUnits(MargenZoomMm, UnitTypeId.Millimeters);
            XYZ delta = new XYZ(margen, margen, margen);
            uiView.ZoomAndCenterRectangle(resultado.CajaMin - delta, resultado.CajaMax + delta);
        }

        /// <summary>
        /// Abre (o crea) la vista 3D "Interferencias (complemento)" con una caja de sección
        /// alrededor del choque y selecciona sus elementos.
        /// </summary>
        internal static void MostrarEn3D(UIApplication uiApplication, ResultadoInterferencia resultado)
        {
            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            Document document = uiDocument.Document;
            if (!MismoDocumento(document, resultado))
                return;

            View3D vista;
            using (Transaction transaccion = new Transaction(document, "Vista 3D de interferencia"))
            {
                transaccion.Start();
                vista = new FilteredElementCollector(document).OfClass(typeof(View3D)).Cast<View3D>()
                    .FirstOrDefault(v => !v.IsTemplate && v.Name == NombreVista3D);
                if (vista == null)
                {
                    ViewFamilyType tipo3D = new FilteredElementCollector(document).OfClass(typeof(ViewFamilyType))
                        .Cast<ViewFamilyType>().FirstOrDefault(t => t.ViewFamily == ViewFamily.ThreeDimensional);
                    if (tipo3D == null)
                    {
                        transaccion.RollBack();
                        AvisosRevit.Mostrar("Interferencias", "No se pudo crear la vista 3D",
                            "El proyecto no tiene un tipo de vista 3D.");
                        return;
                    }
                    vista = View3D.CreateIsometric(document, tipo3D.Id);
                    vista.Name = NombreVista3D;
                }

                double margen = UnitUtils.ConvertToInternalUnits(MargenCajaSeccionMm, UnitTypeId.Millimeters);
                XYZ delta = new XYZ(margen, margen, margen);
                vista.SetSectionBox(new BoundingBoxXYZ { Min = resultado.CajaMin - delta, Max = resultado.CajaMax + delta });
                vista.IsSectionBoxActive = true;
                transaccion.Commit();
            }

            uiDocument.Selection.SetElementIds(IdsExistentes(document, resultado));
            if (document.ActiveView == null || document.ActiveView.Id != vista.Id)
                uiDocument.RequestViewChange(vista);
        }

        /// <summary>Pinta de rojo en la vista activa todos los elementos del modelo con choques.</summary>
        internal static void Resaltar(UIApplication uiApplication, IList<ResultadoInterferencia> resultados)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            if (resultados == null || resultados.Count == 0 || !MismoDocumento(document, resultados[0]))
                return;

            View vista = document.ActiveView;
            if (vista == null || vista is ViewSheet || vista is ViewSchedule)
            {
                AvisosRevit.Mostrar("Interferencias", "No se pudo resaltar",
                    "Abrí una planta, corte o vista 3D antes de resaltar.");
                return;
            }

            OverrideGraphicSettings rojo = CrearSobrescrituraRoja(document);
            using (Transaction transaccion = new Transaction(document, "Resaltar interferencias"))
            {
                transaccion.Start();
                QuitarResaltadoSinTransaccion(document);
                foreach (ResultadoInterferencia r in resultados)
                {
                    foreach (ElementId id in IdsExistentes(document, r))
                    {
                        if (_resaltados.Add(id))
                            vista.SetElementOverrides(id, rojo);
                    }
                }
                _vistaResaltada = vista.Id;
                _documentoResaltado = ClaveDe(document);
                transaccion.Commit();
            }
        }

        internal static void QuitarResaltado(UIApplication uiApplication)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            if (_resaltados.Count == 0 || _documentoResaltado != ClaveDe(document))
                return;
            using (Transaction transaccion = new Transaction(document, "Quitar resaltado de interferencias"))
            {
                transaccion.Start();
                QuitarResaltadoSinTransaccion(document);
                transaccion.Commit();
            }
        }

        private static void QuitarResaltadoSinTransaccion(Document document)
        {
            View vista = _vistaResaltada == null ? null : document.GetElement(_vistaResaltada) as View;
            if (vista != null && _documentoResaltado == ClaveDe(document))
            {
                OverrideGraphicSettings limpio = new OverrideGraphicSettings();
                foreach (ElementId id in _resaltados)
                {
                    if (document.GetElement(id) != null)
                        vista.SetElementOverrides(id, limpio);
                }
            }
            _resaltados.Clear();
            _vistaResaltada = null;
            _documentoResaltado = null;
        }

        private static OverrideGraphicSettings CrearSobrescrituraRoja(Document document)
        {
            Color rojo = new Color(220, 30, 30);
            OverrideGraphicSettings ajustes = new OverrideGraphicSettings()
                .SetProjectionLineColor(rojo)
                .SetCutLineColor(rojo);

            // El nombre del relleno sólido cambia según el idioma: se busca por propiedad.
            FillPatternElement solido = new FilteredElementCollector(document).OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .FirstOrDefault(f => f.GetFillPattern().IsSolidFill);
            if (solido != null)
            {
                ajustes.SetSurfaceForegroundPatternId(solido.Id)
                    .SetSurfaceForegroundPatternColor(rojo)
                    .SetCutForegroundPatternId(solido.Id)
                    .SetCutForegroundPatternColor(rojo);
            }
            return ajustes;
        }

        private static bool MismoDocumento(Document document, ResultadoInterferencia resultado)
        {
            if (resultado.ClaveDocumento == ClaveDe(document))
                return true;
            AvisosRevit.Mostrar("Interferencias", "La lista es de otro documento",
                "Volvé a buscar interferencias en el documento activo.");
            return false;
        }

        /// <summary>Ids del modelo anfitrión que siguen existiendo (los del vínculo no se pueden seleccionar).</summary>
        private static List<ElementId> IdsExistentes(Document document, ResultadoInterferencia resultado)
        {
            List<ElementId> ids = new List<ElementId>();
            if (resultado.IdA != null && document.GetElement(resultado.IdA) != null)
                ids.Add(resultado.IdA);
            if (resultado.IdB != null && document.GetElement(resultado.IdB) != null)
                ids.Add(resultado.IdB);
            return ids;
        }

        // ------------------------------------------------------------------ Utilidades

        private static void CategoriasDelChequeo(TipoChequeoInterferencias chequeo,
            out BuiltInCategory[] grupoA, out BuiltInCategory[] grupoB)
        {
            switch (chequeo)
            {
                case TipoChequeoInterferencias.MurosContraMuros:
                    grupoA = new[] { BuiltInCategory.OST_Walls };
                    grupoB = new[] { BuiltInCategory.OST_Walls };
                    break;
                case TipoChequeoInterferencias.InstalacionesContraEstructura:
                    grupoA = CategoriasInstalaciones;
                    grupoB = CategoriasEstructura;
                    break;
                case TipoChequeoInterferencias.InstalacionesEntreSi:
                    grupoA = CategoriasInstalaciones;
                    grupoB = CategoriasInstalaciones;
                    break;
                case TipoChequeoInterferencias.ArquitecturaYEstructura:
                    grupoA = CategoriasArquitecturaYEstructura;
                    grupoB = CategoriasArquitecturaYEstructura;
                    break;
                case TipoChequeoInterferencias.TodoContraTodo:
                    grupoA = CategoriasArquitecturaYEstructura.Concat(CategoriasInstalaciones).ToArray();
                    grupoB = grupoA;
                    break;
                default:
                    grupoA = CategoriasInstalaciones;
                    grupoB = CategoriasMurosYPisos;
                    break;
            }
        }

        private static IEnumerable<Element> Recolectar(Document document, BuiltInCategory[] categorias, ElementId vistaId)
        {
            FilteredElementCollector colector = vistaId == null
                ? new FilteredElementCollector(document)
                : new FilteredElementCollector(document, vistaId);
            return colector
                .WherePasses(new ElementMulticategoryFilter(categorias))
                .WhereElementIsNotElementType()
                .ToElements()
                // Los muros apilados son contenedores: sus muros hijos ya se revisan solos.
                .Where(e => !(e is Wall) || !((Wall)e).IsStackedWall);
        }

        private static bool PuedeFiltrarPorVista(View vista)
        {
            return !vista.IsTemplate && !(vista is ViewSheet) && !(vista is ViewSchedule);
        }

        /// <summary>Vista 3D para ReferenceIntersector: la activa si es 3D, si no la primera que no sea plantilla.</summary>
        private static View3D BuscarVista3DParaRayos(Document document)
        {
            View3D activa = document.ActiveView as View3D;
            if (activa != null && !activa.IsTemplate)
                return activa;
            return new FilteredElementCollector(document).OfClass(typeof(View3D)).Cast<View3D>()
                .FirstOrDefault(v => !v.IsTemplate);
        }

        private static bool EstanUnidos(Document document, Element a, Element b)
        {
            try
            {
                return JoinGeometryUtils.AreElementsJoined(document, a, b);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Sólidos del elemento (con volumen), opcionalmente transformados a coordenadas del anfitrión.</summary>
        private static List<Solid> Solidos(Element elemento, Transform transformacion,
            Dictionary<string, List<Solid>> cache, string claveVinculo = null)
        {
            string clave = (claveVinculo ?? "") + "|" + elemento.UniqueId;
            List<Solid> solidos;
            if (cache.TryGetValue(clave, out solidos))
                return solidos;

            solidos = new List<Solid>();
            Options opciones = new Options { ComputeReferences = false, DetailLevel = ViewDetailLevel.Fine };
            GeometryElement geometria = elemento.get_Geometry(opciones);
            if (geometria != null)
                JuntarSolidos(geometria, solidos);

            if (transformacion != null && !transformacion.IsIdentity)
                solidos = solidos.Select(s => SolidUtils.CreateTransformed(s, transformacion)).ToList();

            cache[clave] = solidos;
            return solidos;
        }

        private static void JuntarSolidos(GeometryElement geometria, List<Solid> solidos)
        {
            foreach (GeometryObject objeto in geometria)
            {
                Solid solido = objeto as Solid;
                if (solido != null)
                {
                    if (solido.Volume > 1e-9)
                        solidos.Add(solido);
                    continue;
                }
                GeometryInstance instancia = objeto as GeometryInstance;
                if (instancia != null)
                {
                    GeometryElement interna = instancia.GetInstanceGeometry();
                    if (interna != null)
                        JuntarSolidos(interna, solidos);
                }
            }
        }

        private static bool CajaDe(Element elemento, Transform transformacion, out XYZ min, out XYZ max)
        {
            min = max = null;
            BoundingBoxXYZ caja = elemento.get_BoundingBox(null);
            if (caja == null)
                return false;
            if (transformacion == null)
            {
                min = caja.Min; max = caja.Max;
            }
            else
            {
                TransformarCaja(caja.Min, caja.Max, transformacion, out min, out max);
            }
            return true;
        }

        /// <summary>Caja alineada a los ejes que contiene las 8 esquinas transformadas.</summary>
        private static void TransformarCaja(XYZ min, XYZ max, Transform t, out XYZ nuevoMin, out XYZ nuevoMax)
        {
            nuevoMin = null; nuevoMax = null;
            foreach (double x in new[] { min.X, max.X })
                foreach (double y in new[] { min.Y, max.Y })
                    foreach (double z in new[] { min.Z, max.Z })
                    {
                        XYZ p = t == null ? new XYZ(x, y, z) : t.OfPoint(new XYZ(x, y, z));
                        Ampliar(ref nuevoMin, ref nuevoMax, p, p);
                    }
        }

        private static void Ampliar(ref XYZ min, ref XYZ max, XYZ otroMin, XYZ otroMax)
        {
            if (min == null)
            {
                min = otroMin; max = otroMax;
                return;
            }
            min = new XYZ(Math.Min(min.X, otroMin.X), Math.Min(min.Y, otroMin.Y), Math.Min(min.Z, otroMin.Z));
            max = new XYZ(Math.Max(max.X, otroMax.X), Math.Max(max.Y, otroMax.Y), Math.Max(max.Z, otroMax.Z));
        }

        private static string ClavePar(string uniqueIdA, string uniqueIdB, string vinculo)
        {
            // En modelo contra modelo el par no tiene orden (A-B = B-A).
            if (vinculo == null && String.CompareOrdinal(uniqueIdA, uniqueIdB) > 0)
            {
                string t = uniqueIdA; uniqueIdA = uniqueIdB; uniqueIdB = t;
            }
            return uniqueIdA + "|" + uniqueIdB + "|" + (vinculo ?? "");
        }

        private static string ClaveDe(Document document)
        {
            return document.PathName + "|" + document.Title;
        }

        private static string Describir(Element elemento)
        {
            string categoria = elemento.Category == null ? "Elemento" : elemento.Category.Name;
            string nombre = elemento.Name;
            FamilyInstance instancia = elemento as FamilyInstance;
            if (instancia != null && instancia.Symbol != null)
                nombre = instancia.Symbol.FamilyName + " - " + instancia.Symbol.Name;
            else
            {
                ElementType tipo = elemento.Document.GetElement(elemento.GetTypeId()) as ElementType;
                if (tipo != null)
                    nombre = tipo.Name;
            }
            return categoria + ": " + nombre + " [" + elemento.Id + "]";
        }

        private static string Mm(double piesInternos)
        {
            return UnitUtils.ConvertFromInternalUnits(piesInternos, UnitTypeId.Millimeters)
                .ToString("0", CultureInfo.CurrentCulture);
        }

        /// <summary>Coordenadas en mm respecto del origen interno.</summary>
        private static string TextoPunto(XYZ p)
        {
            return "(" + Mm(p.X) + "; " + Mm(p.Y) + "; " + Mm(p.Z) + ")";
        }
    }
}
