using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Elemento de un ComboBox del WPF 3 (nivel o tipo de Revit).</summary>
    internal sealed class OpcionVivienda
    {
        public string UniqueId { get; set; }
        public string Nombre { get; set; }
        public override string ToString() { return Nombre; }
    }

    internal sealed class ListasVivienda
    {
        public List<OpcionVivienda> Niveles = new List<OpcionVivienda>();
        public List<OpcionVivienda> TiposMuro = new List<OpcionVivienda>();
        public List<OpcionVivienda> TiposColumna = new List<OpcionVivienda>();
        public List<OpcionVivienda> TiposViga = new List<OpcionVivienda>();
        public List<OpcionVivienda> TiposPuerta = new List<OpcionVivienda>();
        public List<OpcionVivienda> TiposVentana = new List<OpcionVivienda>();
        public List<OpcionVivienda> TiposSuelo = new List<OpcionVivienda>();
        public List<OpcionVivienda> TiposRelleno = new List<OpcionVivienda>();
        public string Error;
    }

    /// <summary>Tipos de Revit elegidos en el WPF 3 (UniqueId; null = no crear ese elemento).</summary>
    internal sealed class TiposVivienda
    {
        public string NivelBase;
        public string Muro;
        public string Columna;
        public string VigaVE;
        public string VigaVA;
        public string VigaVD;
        public string Puerta;
        public string Ventana;
        public string SueloTecho;
        public string Relleno;     // CrearRelleno = duplicar el tipo de muro como "Relleno liviano - chapa"
        public bool AcotarEntreColumnas = true; // cadenas de cotas entre CE en la planta del nivel base
    }

    /// <summary>
    /// Crea en Revit la vivienda que arma DisenoVivienda: nivel de techo, muros,
    /// columnas de encadenado (CE), vigas de encadenado (VE), vigas de arriostramiento (VA),
    /// dinteles (VD), vigas bajo antepecho, puertas, ventanas, losa de techo y habitaciones.
    /// Todo en una transacción (Ctrl+Z la deshace entera).
    /// </summary>
    internal static class CreadorVivienda
    {
        internal const string SinCrear = "(no crear)";
        internal const string CrearRelleno = "*crear-relleno*";
        internal const string NombreRelleno = "Relleno liviano - chapa";

        // ----------------------------------------------------------------- Listas

        internal static ListasVivienda LeerListas(UIApplication uiApplication)
        {
            ListasVivienda listas = new ListasVivienda();
            try
            {
                Document doc = uiApplication.ActiveUIDocument.Document;

                listas.Niveles = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                    .OrderBy(l => l.Elevation)
                    .Select(l => new OpcionVivienda
                    {
                        UniqueId = l.UniqueId,
                        Nombre = l.Name + " (" + Mm(l.Elevation).ToString("0", CultureInfo.CurrentCulture) + " mm)"
                    }).ToList();

                listas.TiposMuro = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>()
                    .Where(w => w.Kind == WallKind.Basic)
                    .OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(w => new OpcionVivienda
                    {
                        UniqueId = w.UniqueId,
                        Nombre = w.Name + " (" + Mm(w.Width).ToString("0", CultureInfo.CurrentCulture) + " mm)"
                    }).ToList();

                listas.TiposColumna = Simbolos(doc, BuiltInCategory.OST_StructuralColumns);
                listas.TiposViga = Simbolos(doc, BuiltInCategory.OST_StructuralFraming);
                listas.TiposPuerta = Simbolos(doc, BuiltInCategory.OST_Doors);
                listas.TiposVentana = Simbolos(doc, BuiltInCategory.OST_Windows);
                listas.TiposSuelo = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>()
                    .Where(f => !f.IsFoundationSlab)
                    .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(f => new OpcionVivienda { UniqueId = f.UniqueId, Nombre = f.Name }).ToList();

                // Opción para no crear puertas, ventanas o losa.
                listas.TiposPuerta.Insert(0, new OpcionVivienda { UniqueId = null, Nombre = SinCrear });
                listas.TiposVentana.Insert(0, new OpcionVivienda { UniqueId = null, Nombre = SinCrear });
                listas.TiposSuelo.Insert(0, new OpcionVivienda { UniqueId = null, Nombre = SinCrear });

                // Relleno liviano sobre aberturas (sin dintel): un tipo de muro aparte.
                listas.TiposRelleno = listas.TiposMuro.ToList();
                if (!listas.TiposRelleno.Any(o => o.Nombre.StartsWith(NombreRelleno, StringComparison.OrdinalIgnoreCase)))
                    listas.TiposRelleno.Insert(0, new OpcionVivienda { UniqueId = CrearRelleno, Nombre = "(crear \"" + NombreRelleno + "\")" });
                listas.TiposRelleno.Insert(0, new OpcionVivienda { UniqueId = null, Nombre = SinCrear });

                if (listas.TiposColumna.Count == 0 || listas.TiposViga.Count == 0)
                    listas.Error = "Cargá en el proyecto una familia de columna estructural y una de viga (hormigón rectangular) para las CE y las vigas.";
            }
            catch (Exception ex)
            {
                RegistroErrores.Registrar("WPF 3: listas de vivienda", ex);
                listas.Error = "No se pudieron leer las listas: " + ex.Message;
            }
            return listas;
        }

        private static List<OpcionVivienda> Simbolos(Document doc, BuiltInCategory categoria)
        {
            return new FilteredElementCollector(doc).OfCategory(categoria).OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .OrderBy(s => s.FamilyName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(s => new OpcionVivienda { UniqueId = s.UniqueId, Nombre = s.FamilyName + " : " + s.Name })
                .ToList();
        }

        // ----------------------------------------------------------------- Creación

        internal static string Crear(UIApplication uiApplication, PlantaVivienda planta, TiposVivienda tipos)
        {
            Document doc = uiApplication.ActiveUIDocument.Document;
            ParametrosVivienda p = planta.Parametros;
            List<string> avisos = new List<string>(planta.Avisos);

            Level nivelBase = doc.GetElement(tipos.NivelBase ?? "") as Level;
            WallType tipoMuro = doc.GetElement(tipos.Muro ?? "") as WallType;
            FamilySymbol tipoColumna = doc.GetElement(tipos.Columna ?? "") as FamilySymbol;
            FamilySymbol tipoVE = doc.GetElement(tipos.VigaVE ?? "") as FamilySymbol;
            FamilySymbol tipoVA = doc.GetElement(tipos.VigaVA ?? "") as FamilySymbol;
            FamilySymbol tipoVD = doc.GetElement(tipos.VigaVD ?? "") as FamilySymbol;
            FamilySymbol tipoPuerta = String.IsNullOrEmpty(tipos.Puerta) ? null : doc.GetElement(tipos.Puerta) as FamilySymbol;
            FamilySymbol tipoVentana = String.IsNullOrEmpty(tipos.Ventana) ? null : doc.GetElement(tipos.Ventana) as FamilySymbol;
            FloorType tipoSuelo = String.IsNullOrEmpty(tipos.SueloTecho) ? null : doc.GetElement(tipos.SueloTecho) as FloorType;

            if (nivelBase == null || tipoMuro == null || tipoColumna == null || tipoVE == null || tipoVA == null || tipoVD == null)
                return "Faltan datos: elegí nivel base, tipo de muro, columna (CE) y vigas VE, VA y VD (tocá Recargar listas).";

            if (Math.Abs(Mm(tipoMuro.Width) - p.EspesorMuroMm) > 1)
                avisos.Add("El tipo de muro mide " + Mm(tipoMuro.Width).ToString("0", CultureInfo.CurrentCulture)
                    + " mm y el diseño usa " + p.EspesorMuroMm.ToString("0", CultureInfo.CurrentCulture) + " mm.");

            double z0 = nivelBase.Elevation;
            double ox = p.OrigenXMm;
            double oy = p.OrigenYMm;
            int muros = 0, columnas = 0, vigas = 0, aberturas = 0, ambientes = 0, cotas = 0;
            bool losa = false;

            using (Transaction tx = new Transaction(doc, "Crear vivienda de mampostería encadenada"))
            {
                FailureHandlingOptions opciones = tx.GetFailureHandlingOptions();
                opciones.SetFailuresPreprocessor(new OcultarAdvertencias());
                tx.SetFailureHandlingOptions(opciones);
                tx.Start();

                // 1. Nivel de techo.
                Level nivelTecho = Level.Create(doc, z0 + Ft(p.AlturaMm));
                nivelTecho.Name = NombreNivelUnico(doc, "Vivienda - Techo");

                // 1b. Tipos propios con las medidas del diseño (se duplican de la familia base elegida):
                //     "Columna de encadenado 20 x 20 cm", "Viga de encadenado 20 x 20 cm", etc.
                double anchoViga = p.EspesorMuroMm;
                tipoColumna = TipoEstructural(doc, tipoColumna, "Columna de encadenado", p.LadoColumnaMm, p.LadoColumnaMm, avisos);
                tipoVE = TipoEstructural(doc, tipoVE, "Viga de encadenado", anchoViga, p.AltoVEMm, avisos);
                tipoVA = TipoEstructural(doc, tipoVA, "Viga de arriostramiento", anchoViga, p.AltoVAMm, avisos);
                FamilySymbol tipoAntepecho = TipoEstructural(doc, tipoVD, "Antepecho", anchoViga, p.AltoAntepechoMm, avisos);
                if (!p.SinDintel)
                    tipoVD = TipoEstructural(doc, tipoVD, "Dintel", anchoViga, p.AltoVDMm, avisos);

                // Tipo de muro para el relleno liviano sobre las aberturas.
                WallType tipoRelleno = null;
                if (tipos.Relleno == CrearRelleno)
                {
                    tipoRelleno = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>()
                        .FirstOrDefault(w => w.Name == NombreRelleno)
                        ?? tipoMuro.Duplicate(NombreRelleno) as WallType;
                }
                else if (!String.IsNullOrEmpty(tipos.Relleno))
                    tipoRelleno = doc.GetElement(tipos.Relleno) as WallType;

                foreach (FamilySymbol s in new[] { tipoColumna, tipoVE, tipoVA, tipoVD, tipoAntepecho, tipoPuerta, tipoVentana })
                    if (s != null && !s.IsActive)
                        s.Activate();
                doc.Regenerate();

                // 2. Muros: solo los trozos de mampostería reales (entre CE, VA, VE, VD y antepechos).
                //    Los huecos quedan vacíos; si se eligió puerta/ventana, el hueco lleva un muro
                //    del tamaño justo para alojarla (Revit descuenta la abertura en los cómputos).
                Dictionary<Abertura, Wall> portadores = new Dictionary<Abertura, Wall>();
                List<TramoMuro> tramosCreados = new List<TramoMuro>();
                foreach (TramoMuro tramo in planta.Tramos)
                {
                    if (tramo.Portadora != null && (tramo.Portadora.EsVano
                        || (tramo.Portadora.Tipo == TipoAbertura.Puerta ? tipoPuerta : tipoVentana) == null))
                        continue;
                    if (tramo.Relleno && tipoRelleno == null)
                        continue;

                    PuntoPlano a = tramo.Muro.Punto(tramo.Desde);
                    PuntoPlano b = tramo.Muro.Punto(tramo.Hasta);
                    Line eje = Line.CreateBound(Pt(a, ox, oy, z0), Pt(b, ox, oy, z0));
                    Wall muro = Wall.Create(doc, eje, tramo.Relleno ? tipoRelleno.Id : tipoMuro.Id, nivelBase.Id,
                        Ft(tramo.Tope - tramo.Base), Ft(tramo.Base), false, !tramo.Relleno);
                    // Sin uniones en los extremos: cada trozo termina en la cara de una CE.
                    WallUtils.DisallowWallJoinAtEnd(muro, 0);
                    WallUtils.DisallowWallJoinAtEnd(muro, 1);
                    Comentario(muro, tramo.Portadora != null
                        ? "Muro de abertura - " + tramo.Portadora.Nombre
                        : tramo.Relleno
                            ? "Relleno liviano sobre abertura - " + tramo.Muro.Nombre
                            : "Mampostería encadenada - " + tramo.Muro.Nombre, null);
                    if (tramo.Portadora != null)
                        portadores[tramo.Portadora] = muro;
                    tramosCreados.Add(tramo);
                    muros++;
                }
                doc.Regenerate();

                // 3. Puertas y ventanas (tipos duplicados con las medidas del diseño).
                Dictionary<string, FamilySymbol> tiposCreados = new Dictionary<string, FamilySymbol>();
                foreach (Abertura ab in planta.Aberturas)
                {
                    FamilySymbol baseTipo = ab.Tipo == TipoAbertura.Puerta ? tipoPuerta : tipoVentana;
                    Wall anfitrion;
                    if (ab.EsVano || baseTipo == null || !portadores.TryGetValue(ab, out anfitrion))
                        continue;
                    try
                    {
                        FamilySymbol tipo = TipoConMedidas(doc, baseTipo, ab.Ancho, ab.Alto, tiposCreados, avisos);
                        PuntoPlano c = ab.Muro.Punto(ab.Centro);
                        FamilyInstance fi = doc.Create.NewFamilyInstance(Pt(c, ox, oy, z0), tipo,
                            anfitrion, nivelBase, StructuralType.NonStructural);
                        if (ab.Tipo == TipoAbertura.Ventana)
                            Parametro(fi, BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM, Ft(ab.Antepecho));
                        Comentario(fi, ab.Nombre, null);
                        aberturas++;
                    }
                    catch (Exception ex)
                    {
                        avisos.Add(ab.Nombre + ": no se pudo insertar (" + ex.Message + ").");
                    }
                }

                // 4. Columnas de encadenado, cortadas por las vigas (las vigas tienen prioridad):
                //    de la VA a la VE, interrumpidas en cada VD o viga de antepecho que apoya en ellas.
                List<Element> columnasCreadas = new List<Element>();
                foreach (TramoColumna t in planta.TramosColumna)
                {
                    FamilyInstance col = doc.Create.NewFamilyInstance(Pt(t.Punto, ox, oy, z0), tipoColumna, nivelBase, StructuralType.Column);
                    Parametro(col, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, nivelBase.Id);
                    Parametro(col, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, nivelTecho.Id);
                    // Primero el tope (para que nunca quede por debajo de la base), después la base.
                    Parametro(col, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, Ft(t.Tope - p.AlturaMm));
                    Parametro(col, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM, Ft(t.Base));
                    Comentario(col, "CE", t.Partes > 1 ? "CE-" + t.Numero + "/" + t.Parte : "CE-" + t.Numero);
                    columnasCreadas.Add(col);
                    columnas++;
                }

                // 5. VE (coronamiento) y VA (arriostramiento, a nivel base). En los nudos pasan las
                //    vigas en X hasta la cara exterior de la columna; las vigas en Y llegan a su cara.
                int nVE = 1, nVA = 1;
                foreach (TramoViga t in planta.TramosVigaEncadenado)
                {
                    CrearViga(doc, t.Muro, t.Desde, t.Hasta, tipoVE, nivelTecho, nivelTecho.Elevation, ox, oy, "VE", "VE-" + nVE++);
                    CrearViga(doc, t.Muro, t.Desde, t.Hasta, tipoVA, nivelBase, z0, ox, oy, "VA", "VA-" + nVA++);
                    vigas += 2;
                }

                // 6. VD (dinteles) y vigas bajo antepecho, hasta la cara exterior de las CE de cada
                //    abertura (la CE está cortada a esa altura, así la viga ocupa todo el nudo).
                double medioCE = p.LadoColumnaMm / 2.0;
                int nVD = 1, nAnt = 1;
                foreach (VigaAbertura v in planta.VigasAberturas)
                {
                    bool esVD = v.Tipo == "VD";
                    CrearViga(doc, v.Muro, v.Desde - medioCE, v.Hasta + medioCE, esVD ? tipoVD : tipoAntepecho, nivelBase, z0 + Ft(v.CotaSuperiorMm), ox, oy,
                        esVD ? "VD - " + v.Abertura.Nombre : "Antepecho - " + v.Abertura.Nombre,
                        esVD ? "VD-" + nVD++ : "Ant-" + nAnt++);
                    vigas++;
                }

                // 7. Losa de techo (diafragma rígido) a cara exterior de muros.
                if (tipoSuelo != null)
                {
                    try
                    {
                        // Contorno a cara exterior de muros (rectángulo o en L).
                        List<PuntoPlano> esquinas = DisenoVivienda.ContornoExterior(planta);
                        CurveLoop contorno = new CurveLoop();
                        for (int i = 0; i < esquinas.Count; i++)
                            contorno.Append(Line.CreateBound(Pt(esquinas[i], ox, oy, nivelTecho.Elevation),
                                Pt(esquinas[(i + 1) % esquinas.Count], ox, oy, nivelTecho.Elevation)));
                        Floor suelo = Floor.Create(doc, new List<CurveLoop> { contorno }, tipoSuelo.Id, nivelTecho.Id);
                        Parametro(suelo, BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL, 1);
                        Comentario(suelo, "Losa de techo (diafragma)", null);
                        losa = true;
                    }
                    catch (Exception ex)
                    {
                        avisos.Add("Losa de techo: no se pudo crear (" + ex.Message + ").");
                    }
                }

                // 8. Habitaciones con el nombre de cada ambiente.
                //    Como los muros son paños sueltos, donde a nivel de piso no hay muro (CE, puertas
                //    sin insertar) se dibujan líneas de separación de habitación sobre el eje.
                ViewPlan planta0 = VistaPlanta(uiApplication, nivelBase);
                if (planta0 == null)
                    avisos.Add("No hay una vista de planta del nivel base: no se crearon líneas de separación ni etiquetas de habitación.");
                else
                {
                    try
                    {
                        CurveArray separaciones = new CurveArray();
                        foreach (LineaMuro linea in planta.Muros)
                            foreach (double[] hueco in HuecosAPiso(linea, tramosCreados))
                                separaciones.Append(Line.CreateBound(Pt(linea.Punto(hueco[0]), ox, oy, z0), Pt(linea.Punto(hueco[1]), ox, oy, z0)));
                        if (!separaciones.IsEmpty)
                        {
                            SketchPlane plano = SketchPlane.Create(doc, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, new XYZ(0, 0, z0)));
                            doc.Create.NewRoomBoundaryLines(plano, separaciones, planta0);
                        }
                    }
                    catch (Exception ex)
                    {
                        avisos.Add("Líneas de separación de habitación: no se pudieron crear (" + ex.Message + ").");
                    }
                }

                doc.Regenerate();
                bool avisoEtiqueta = false;
                foreach (Ambiente amb in planta.Ambientes)
                {
                    try
                    {
                        UV centro = new UV(Ft(ox + (amb.X0 + amb.X1) / 2.0), Ft(oy + (amb.Y0 + amb.Y1) / 2.0));
                        Room hab = doc.Create.NewRoom(nivelBase, centro);
                        if (hab != null)
                        {
                            hab.Name = amb.Nombre;
                            // La habitación llega hasta el nivel de techo.
                            Parametro(hab, BuiltInParameter.ROOM_UPPER_LEVEL, nivelTecho.Id);
                            Parametro(hab, BuiltInParameter.ROOM_UPPER_OFFSET, 0.0);
                            ambientes++;

                            // Etiqueta con el nombre, en la planta del nivel base.
                            if (planta0 != null)
                            {
                                try
                                {
                                    doc.Create.NewRoomTag(new LinkElementId(hab.Id), centro, planta0.Id);
                                }
                                catch (Exception exTag)
                                {
                                    if (!avisoEtiqueta)
                                        avisos.Add("Etiquetas de habitación: no se pudieron crear (" + exTag.Message
                                            + "). Cargá una familia de etiqueta de habitación en el proyecto.");
                                    avisoEtiqueta = true;
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        avisos.Add("Habitación " + amb.Nombre + ": no se pudo crear (" + ex.Message + ").");
                    }
                }

                // 9. Cadenas de cotas entre columnas, en las dos direcciones, en la planta del nivel base.
                if (tipos.AcotarEntreColumnas && planta0 != null)
                {
                    try
                    {
                        doc.Regenerate();
                        List<string> erroresCotas = new List<string>();
                        cotas = AcotadorColumnasAutomatico.CrearCadenasEntreColumnas(doc, planta0, columnasCreadas, erroresCotas);
                        foreach (string e in erroresCotas)
                            avisos.Add("Cotas: " + e);
                    }
                    catch (Exception ex)
                    {
                        avisos.Add("Cotas entre columnas: no se pudieron crear (" + ex.Message + ").");
                    }
                }

                tx.Commit();
            }

            string resumen = "Vivienda creada: " + muros + " trozos de muro, " + planta.Columnas.Count + " CE (" + columnas + " trozos), " + vigas + " vigas (VE, VA, VD y antepechos), "
                + aberturas + " aberturas, " + ambientes + " habitaciones" + (losa ? ", losa de techo" : "")
                + (cotas > 0 ? ", " + cotas + " cadenas de cotas." : ".");

            TaskDialog cartel = new TaskDialog("Generador de edificio - Vivienda")
            {
                MainIcon = planta.Cumple ? TaskDialogIcon.TaskDialogIconInformation : TaskDialogIcon.TaskDialogIconWarning,
                MainInstruction = resumen,
                MainContent = DisenoVivienda.Resumen(planta)
                    + (avisos.Count > planta.Avisos.Count
                        ? Environment.NewLine + Environment.NewLine + "Avisos al crear:" + Environment.NewLine
                          + String.Join(Environment.NewLine, avisos.Skip(planta.Avisos.Count).Select(a => "  • " + a))
                        : ""),
                CommonButtons = TaskDialogCommonButtons.Close
            };
            cartel.Show();
            return resumen;
        }

        /// <summary>Vista de planta (no plantilla) del nivel: la activa si sirve, si no la primera.</summary>
        private static ViewPlan VistaPlanta(UIApplication uiApplication, Level nivel)
        {
            Document doc = uiApplication.ActiveUIDocument.Document;
            ViewPlan activa = uiApplication.ActiveUIDocument.ActiveView as ViewPlan;
            if (activa != null && !activa.IsTemplate && activa.ViewType == ViewType.FloorPlan
                && activa.GenLevel != null && activa.GenLevel.Id == nivel.Id)
                return activa;
            return new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                .FirstOrDefault(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan
                    && v.GenLevel != null && v.GenLevel.Id == nivel.Id);
        }

        /// <summary>
        /// Tramos del eje del muro donde no hay muro apoyado en el piso (columnas, huecos de
        /// puertas sin insertar): ahí van las líneas de separación de habitación.
        /// </summary>
        private static List<double[]> HuecosAPiso(LineaMuro linea, List<TramoMuro> creados)
        {
            List<double[]> cubiertos = creados
                .Where(t => t.Muro == linea && t.Base < 1.0 && !t.Relleno)
                .Select(t => new[] { t.Desde, t.Hasta })
                .OrderBy(t => t[0]).ToList();

            List<double[]> huecos = new List<double[]>();
            double actual = linea.Desde;
            foreach (double[] c in cubiertos)
            {
                if (c[0] - actual > 1.0)
                    huecos.Add(new[] { actual, c[0] });
                actual = Math.Max(actual, c[1]);
            }
            if (linea.Hasta - actual > 1.0)
                huecos.Add(new[] { actual, linea.Hasta });
            return huecos;
        }

        private static void CrearViga(Document doc, LineaMuro linea, double desde, double hasta, FamilySymbol tipo,
            Level nivel, double cotaSuperior, double ox, double oy, string comentario, string marca)
        {
            Line eje = Line.CreateBound(Pt(linea.Punto(desde), ox, oy, cotaSuperior), Pt(linea.Punto(hasta), ox, oy, cotaSuperior));
            FamilyInstance viga = doc.Create.NewFamilyInstance(eje, tipo, nivel, StructuralType.Beam);
            if (viga == null)
                throw new InvalidOperationException("Revit no pudo crear la viga " + marca + ".");
            // La cara superior de la viga queda en la cota pedida (desfase respecto del nivel de referencia).
            double desfase = cotaSuperior - nivel.Elevation;
            Parametro(viga, BuiltInParameter.STRUCTURAL_BEAM_END0_ELEVATION, desfase);
            Parametro(viga, BuiltInParameter.STRUCTURAL_BEAM_END1_ELEVATION, desfase);
            Comentario(viga, comentario, marca);
        }

        /// <summary>Busca o duplica un tipo de puerta/ventana con el ancho y alto pedidos.</summary>
        private static FamilySymbol TipoConMedidas(Document doc, FamilySymbol baseTipo, double anchoMm, double altoMm,
            Dictionary<string, FamilySymbol> cache, List<string> avisos)
        {
            string nombre = baseTipo.Name + " " + anchoMm.ToString("0", CultureInfo.InvariantCulture)
                + "x" + altoMm.ToString("0", CultureInfo.InvariantCulture) + " (vivienda)";
            string clave = baseTipo.Family.Id + "|" + nombre;
            FamilySymbol tipo;
            if (cache.TryGetValue(clave, out tipo))
                return tipo;

            tipo = baseTipo.Family.GetFamilySymbolIds().Select(id => doc.GetElement(id) as FamilySymbol)
                .FirstOrDefault(s => s != null && s.Name == nombre);
            if (tipo == null)
            {
                tipo = baseTipo.Duplicate(nombre) as FamilySymbol;
                bool ancho = FijarLongitud(tipo, anchoMm, new[] { BuiltInParameter.DOOR_WIDTH, BuiltInParameter.WINDOW_WIDTH,
                    BuiltInParameter.FAMILY_WIDTH_PARAM }, new[] { "Ancho", "Width", "Anchura" });
                bool alto = FijarLongitud(tipo, altoMm, new[] { BuiltInParameter.DOOR_HEIGHT, BuiltInParameter.WINDOW_HEIGHT,
                    BuiltInParameter.FAMILY_HEIGHT_PARAM }, new[] { "Altura", "Alto", "Height" });
                if (!ancho || !alto)
                    avisos.Add("El tipo \"" + nombre + "\" no tiene parámetros de ancho/alto editables; quedó con las medidas de la familia.");
            }
            if (!tipo.IsActive)
                tipo.Activate();
            cache[clave] = tipo;
            return tipo;
        }

        /// <summary>
        /// Busca en la familia base un tipo llamado "{prefijo} {b} x {h} cm"; si no existe lo
        /// duplica y le fija la sección (parámetros b/h de las familias de hormigón rectangular).
        /// </summary>
        private static FamilySymbol TipoEstructural(Document doc, FamilySymbol baseTipo, string prefijo,
            double bMm, double hMm, List<string> avisos)
        {
            string nombre = prefijo + " " + Cm(bMm) + " x " + Cm(hMm) + " cm";
            FamilySymbol tipo = baseTipo.Family.GetFamilySymbolIds().Select(id => doc.GetElement(id) as FamilySymbol)
                .FirstOrDefault(s => s != null && s.Name == nombre);
            if (tipo != null)
                return tipo;

            tipo = baseTipo.Duplicate(nombre) as FamilySymbol;
            bool okB = FijarLongitud(tipo, bMm, new BuiltInParameter[0], new[] { "b", "Ancho", "Width", "Anchura" });
            bool okH = FijarLongitud(tipo, hMm, new BuiltInParameter[0], new[] { "h", "Altura", "Height", "Profundidad", "Depth", "Canto" });
            if (!okB || !okH)
                avisos.Add("\"" + nombre + "\" se creó en la familia \"" + baseTipo.FamilyName
                    + "\", pero esa familia no tiene parámetros de tipo b/h editables: revisá su sección o elegí una familia de hormigón rectangular.");
            return tipo;
        }

        private static string Cm(double mm)
        {
            return (mm / 10.0).ToString("0.#", CultureInfo.CurrentCulture);
        }

        private static bool FijarLongitud(Element e, double mm, BuiltInParameter[] integrados, string[] nombres)
        {
            foreach (BuiltInParameter bip in integrados)
            {
                Parameter par = e.get_Parameter(bip);
                if (par != null && !par.IsReadOnly && par.StorageType == StorageType.Double)
                    return par.Set(Ft(mm));
            }
            foreach (string nombre in nombres)
            {
                Parameter par = e.LookupParameter(nombre);
                if (par != null && !par.IsReadOnly && par.StorageType == StorageType.Double)
                    return par.Set(Ft(mm));
            }
            return false;
        }

        // ----------------------------------------------------------------- Utilidades

        private static void Parametro(Element e, BuiltInParameter bip, ElementId valor)
        {
            Parameter par = e.get_Parameter(bip);
            if (par != null && !par.IsReadOnly)
                par.Set(valor);
        }

        private static void Parametro(Element e, BuiltInParameter bip, double valor)
        {
            Parameter par = e.get_Parameter(bip);
            if (par != null && !par.IsReadOnly)
                par.Set(valor);
        }

        private static void Parametro(Element e, BuiltInParameter bip, int valor)
        {
            Parameter par = e.get_Parameter(bip);
            if (par != null && !par.IsReadOnly)
                par.Set(valor);
        }

        private static void Comentario(Element e, string comentario, string marca)
        {
            Parameter c = e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
            if (c != null && !c.IsReadOnly && comentario != null)
                c.Set(comentario);
            Parameter m = e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
            if (m != null && !m.IsReadOnly && marca != null)
                m.Set(marca);
        }

        private static string NombreNivelUnico(Document doc, string nombre)
        {
            HashSet<string> existentes = new HashSet<string>(new FilteredElementCollector(doc).OfClass(typeof(Level))
                .Select(l => l.Name), StringComparer.CurrentCultureIgnoreCase);
            if (!existentes.Contains(nombre))
                return nombre;
            int i = 2;
            while (existentes.Contains(nombre + " (" + i + ")"))
                i++;
            return nombre + " (" + i + ")";
        }

        private static XYZ Pt(PuntoPlano p, double ox, double oy, double z)
        {
            return new XYZ(Ft(p.X + ox), Ft(p.Y + oy), z);
        }

        private static double Ft(double mm)
        {
            return UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);
        }

        private static double Mm(double pies)
        {
            return UnitUtils.ConvertFromInternalUnits(pies, UnitTypeId.Millimeters);
        }

        /// <summary>
        /// Descarta las advertencias y resuelve los errores con la solución por defecto de Revit
        /// (por ejemplo, una abertura que no puede cortar su muro), para no perder toda la vivienda.
        /// </summary>
        private sealed class OcultarAdvertencias : IFailuresPreprocessor
        {
            public FailureProcessingResult PreprocessFailures(FailuresAccessor accessor)
            {
                bool resolvio = false;
                foreach (FailureMessageAccessor f in accessor.GetFailureMessages())
                {
                    if (f.GetSeverity() == FailureSeverity.Warning)
                        accessor.DeleteWarning(f);
                    else if (f.GetSeverity() == FailureSeverity.Error && f.HasResolutions())
                    {
                        accessor.ResolveFailure(f);
                        resolvio = true;
                    }
                }
                return resolvio ? FailureProcessingResult.ProceedWithCommit : FailureProcessingResult.Continue;
            }
        }
    }
}
