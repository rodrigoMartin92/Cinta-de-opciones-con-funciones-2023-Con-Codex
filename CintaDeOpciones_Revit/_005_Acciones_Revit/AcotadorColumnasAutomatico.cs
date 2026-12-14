using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Crea dos cotas por columna estructural visible en una vista de planta:
    /// una en cada dirección del plano de la vista.
    /// </summary>
    internal static class AcotadorColumnasAutomatico
    {
        private const double ToleranciaParalelismo = 0.98;
        private const double ToleranciaDistancia = 0.00001;
        private static readonly double SeparacionCota =
            UnitUtils.ConvertToInternalUnits(300.0, UnitTypeId.Millimeters);

        internal static void Ejecutar(UIApplication uiApplication)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Acotar columnas", "No hay un documento activo.");
                return;
            }

            Document document = uiDocument.Document;
            ViewPlan view = document.ActiveView as ViewPlan;
            if (view == null)
            {
                TaskDialog.Show("Acotar columnas", "Activa una vista de planta antes de ejecutar el acotado.");
                return;
            }

            // Solo considera las columnas que Revit muestra en la vista activa.
            IList<Element> columns = new FilteredElementCollector(document, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WhereElementIsNotElementType()
                .ToElements();

            if (columns.Count == 0)
            {
                TaskDialog.Show("Acotar columnas", "No hay columnas estructurales visibles en esta vista.");
                return;
            }

            List<DimensionJob> jobs = new List<DimensionJob>();
            int skipped = 0;
            List<string> errors = new List<string>();

            foreach (Element column in columns)
            {
                try
                {
                    Options options = new Options();
                    options.ComputeReferences = true;
                    options.DetailLevel = ViewDetailLevel.Fine;

                    GeometryElement geometry = column.get_Geometry(options);
                    if (geometry == null)
                    {
                        skipped += 2;
                        continue;
                    }

                    // GetSymbolGeometry conserva referencias a la geometría original,
                    // necesarias para que las cotas queden vinculadas al elemento.
                    List<FaceInfo> faces = new List<FaceInfo>();
                    CollectPlanarFaces(geometry, Transform.Identity, faces);

                    DimensionJob horizontal = BuildJob(
                        column, view, faces, view.RightDirection, view.UpDirection);
                    DimensionJob vertical = BuildJob(
                        column, view, faces, view.UpDirection, view.RightDirection);

                    if (horizontal == null)
                        skipped++;
                    else
                        jobs.Add(horizontal);

                    if (vertical == null)
                        skipped++;
                    else
                        jobs.Add(vertical);
                }
                catch (Exception ex)
                {
                    skipped += 2;
                    if (errors.Count < 3)
                        errors.Add("Id " + column.Id.IntegerValue + ": " + ex.Message);
                    RegistroErrores.Registrar("Acotar columnas automáticamente", ex);
                }
            }

            if (jobs.Count == 0)
            {
                string message = "No se encontraron pares de caras planas alineadas con los ejes de la vista.";
                if (errors.Count > 0)
                    message += Environment.NewLine + String.Join(Environment.NewLine, errors);
                TaskDialog.Show("Acotar columnas", message);
                return;
            }

            int created = 0;
            using (Transaction transaction = new Transaction(document, "Acotar columnas en dos direcciones"))
            {
                transaction.Start();

                foreach (DimensionJob job in jobs)
                {
                    using (SubTransaction subTransaction = new SubTransaction(document))
                    {
                        bool started = false;
                        try
                        {
                            subTransaction.Start();
                            started = true;

                            ReferenceArray references = new ReferenceArray();
                            references.Append(job.FirstReference);
                            references.Append(job.SecondReference);

                            Dimension dimension = document.Create.NewDimension(
                                view, job.DimensionLine, references);
                            if (dimension == null)
                            {
                                subTransaction.RollBack();
                                started = false;
                                skipped++;
                                continue;
                            }

                            if (subTransaction.Commit() == TransactionStatus.Committed)
                                created++;
                            else
                                skipped++;
                            started = false;
                        }
                        catch (Exception ex)
                        {
                            if (started)
                            {
                                try { subTransaction.RollBack(); }
                                catch { /* La transacción principal resolverá su propio estado. */ }
                            }

                            skipped++;
                            if (errors.Count < 3)
                                errors.Add("Id " + job.ElementId.IntegerValue + ": " + ex.Message);
                            RegistroErrores.Registrar("Acotar columnas automáticamente", ex);
                        }
                    }
                }

                if (created == 0)
                    transaction.RollBack();
                else
                    transaction.Commit();
            }

            StringBuilder report = new StringBuilder();
            report.AppendFormat("Columnas estructurales visibles: {0}", columns.Count);
            report.AppendLine();
            report.AppendFormat("Cotas creadas: {0}", created);
            report.AppendLine();
            report.AppendLine("Se intenta una cota horizontal y otra vertical por columna.");
            if (skipped > 0)
            {
                report.AppendFormat("Direcciones omitidas o no compatibles: {0}", skipped);
                report.AppendLine();
            }

            if (errors.Count > 0)
            {
                report.AppendLine();
                report.AppendLine("Detalles de algunos elementos:");
                foreach (string error in errors)
                    report.AppendLine(error);
            }

            TaskDialog.Show("Acotar columnas", report.ToString());
        }

        private static readonly double ToleranciaAlineacion =
            UnitUtils.ConvertToInternalUnits(30.0, UnitTypeId.Millimeters);
        private static readonly double SeparacionCadenaExterior =
            UnitUtils.ConvertToInternalUnits(700.0, UnitTypeId.Millimeters);
        private static readonly double SeparacionCadenaInterior =
            UnitUtils.ConvertToInternalUnits(350.0, UnitTypeId.Millimeters);

        /// <summary>
        /// Acota entre columnas con cadenas de cotas, en las dos direcciones de la vista: una
        /// cadena por cada fila de columnas alineadas (mismo eje), tomando las dos caras de cada
        /// columna. Las filas del borde se acotan por fuera.
        /// </summary>
        internal static void EjecutarEntreColumnas(UIApplication uiApplication)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Acotar entre columnas", "No hay un documento activo.");
                return;
            }

            Document document = uiDocument.Document;
            ViewPlan view = document.ActiveView as ViewPlan;
            if (view == null)
            {
                TaskDialog.Show("Acotar entre columnas", "Activa una vista de planta antes de acotar.");
                return;
            }

            IList<Element> columns = new FilteredElementCollector(document, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WhereElementIsNotElementType()
                .ToElements();
            if (columns.Count < 2)
            {
                TaskDialog.Show("Acotar entre columnas", "Hacen falta al menos dos columnas estructurales visibles en esta vista.");
                return;
            }

            List<string> errors = new List<string>();
            int created;
            using (Transaction transaction = new Transaction(document, "Acotar entre columnas"))
            {
                transaction.Start();
                created = CrearCadenasEntreColumnas(document, view, columns, errors);
                if (created == 0)
                    transaction.RollBack();
                else
                    transaction.Commit();
            }

            StringBuilder report = new StringBuilder();
            report.AppendFormat("Columnas estructurales visibles: {0}", columns.Count);
            report.AppendLine();
            report.AppendFormat("Cadenas de cotas creadas: {0}", created);
            report.AppendLine();
            report.AppendLine("Una cadena por cada fila de columnas alineadas, en las dos direcciones de la vista.");
            if (errors.Count > 0)
            {
                report.AppendLine();
                report.AppendLine("Detalles:");
                foreach (string error in errors)
                    report.AppendLine(error);
            }
            TaskDialog.Show("Acotar entre columnas", report.ToString());
        }

        /// <summary>
        /// Crea las cadenas de cotas entre columnas en la vista de planta. Necesita una
        /// transacción abierta. Devuelve cuántas cadenas creó.
        /// </summary>
        internal static int CrearCadenasEntreColumnas(Document document, ViewPlan view,
            IEnumerable<Element> columns, IList<string> errors)
        {
            XYZ right = view.RightDirection;
            XYZ up = view.UpDirection;
            double? cutZ = AlturaDeCorte(document, view);

            // Una entrada por posición en planta (las columnas cortadas en trozos comparten
            // posición: se prefiere el trozo que corta el plano de corte de la vista).
            List<ColumnaEnPlanta> datos = new List<ColumnaEnPlanta>();
            foreach (Element column in columns)
            {
                try
                {
                    BoundingBoxXYZ box = column.get_BoundingBox(null);
                    if (box == null)
                        continue;
                    XYZ center = (box.Min + box.Max) * 0.5;
                    double u = center.Subtract(view.Origin).DotProduct(right);
                    double v = center.Subtract(view.Origin).DotProduct(up);
                    bool cortada = cutZ.HasValue && box.Min.Z <= cutZ.Value && box.Max.Z >= cutZ.Value;

                    ColumnaEnPlanta existente = datos.FirstOrDefault(d =>
                        Math.Abs(d.U - u) < ToleranciaAlineacion && Math.Abs(d.V - v) < ToleranciaAlineacion);
                    if (existente != null && (existente.Cortada || !cortada))
                        continue;

                    Options options = new Options();
                    options.ComputeReferences = true;
                    options.DetailLevel = ViewDetailLevel.Fine;
                    GeometryElement geometry = column.get_Geometry(options);
                    if (geometry == null)
                        continue;
                    List<FaceInfo> faces = new List<FaceInfo>();
                    CollectPlanarFaces(geometry, Transform.Identity, faces);

                    ColumnaEnPlanta dato = new ColumnaEnPlanta { U = u, V = v, Cortada = cortada };
                    if (!CarasExtremas(view, faces, right, out dato.MinU, out dato.MaxU, out dato.RefMinU, out dato.RefMaxU)
                        || !CarasExtremas(view, faces, up, out dato.MinV, out dato.MaxV, out dato.RefMinV, out dato.RefMaxV))
                        continue;

                    if (existente != null)
                        datos.Remove(existente);
                    datos.Add(dato);
                }
                catch (Exception ex)
                {
                    if (errors.Count < 5)
                        errors.Add("Columna: " + ex.Message);
                    RegistroErrores.Registrar("Acotar entre columnas", ex);
                }
            }

            if (datos.Count < 2)
                return 0;

            return CrearCadenas(document, view, datos, true, errors)
                + CrearCadenas(document, view, datos, false, errors);
        }

        /// <summary>
        /// horizontal = true: filas de columnas con la misma V, cota a lo largo de RightDirection.
        /// </summary>
        private static int CrearCadenas(Document document, ViewPlan view, List<ColumnaEnPlanta> datos,
            bool horizontal, IList<string> errors)
        {
            XYZ dimensionAxis = horizontal ? view.RightDirection : view.UpDirection;
            XYZ offsetAxis = horizontal ? view.UpDirection : view.RightDirection;
            Func<ColumnaEnPlanta, double> clave = d => horizontal ? d.V : d.U;
            Func<ColumnaEnPlanta, double> posicion = d => horizontal ? d.U : d.V;

            double claveMin = datos.Min(clave);
            double claveMax = datos.Max(clave);

            // Agrupa por eje (misma clave, con tolerancia).
            List<List<ColumnaEnPlanta>> filas = new List<List<ColumnaEnPlanta>>();
            foreach (ColumnaEnPlanta d in datos.OrderBy(clave))
            {
                List<ColumnaEnPlanta> ultima = filas.Count > 0 ? filas[filas.Count - 1] : null;
                if (ultima != null && Math.Abs(clave(ultima[0]) - clave(d)) < ToleranciaAlineacion)
                    ultima.Add(d);
                else
                    filas.Add(new List<ColumnaEnPlanta> { d });
            }

            int created = 0;
            foreach (List<ColumnaEnPlanta> fila in filas)
            {
                if (fila.Count < 2)
                    continue;
                List<ColumnaEnPlanta> ordenada = fila.OrderBy(posicion).ToList();

                ReferenceArray references = new ReferenceArray();
                foreach (ColumnaEnPlanta d in ordenada)
                {
                    references.Append(horizontal ? d.RefMinU : d.RefMinV);
                    references.Append(horizontal ? d.RefMaxU : d.RefMaxV);
                }

                // Línea de cota: por fuera en las filas del borde, al costado en las interiores.
                double k = clave(ordenada[0]);
                double mitadLado = ordenada.Max(d => horizontal ? (d.MaxV - d.MinV) : (d.MaxU - d.MinU)) / 2.0;
                double offset;
                if (Math.Abs(k - claveMax) < ToleranciaAlineacion && Math.Abs(claveMax - claveMin) > ToleranciaAlineacion)
                    offset = k + mitadLado + SeparacionCadenaExterior;
                else if (Math.Abs(k - claveMin) < ToleranciaAlineacion)
                    offset = k - mitadLado - SeparacionCadenaExterior;
                else
                    offset = k - mitadLado - SeparacionCadenaInterior;

                double desde = horizontal ? ordenada[0].MinU : ordenada[0].MinV;
                double hasta = horizontal ? ordenada[ordenada.Count - 1].MaxU : ordenada[ordenada.Count - 1].MaxV;
                XYZ start = view.Origin.Add(dimensionAxis.Multiply(desde)).Add(offsetAxis.Multiply(offset));
                XYZ end = view.Origin.Add(dimensionAxis.Multiply(hasta)).Add(offsetAxis.Multiply(offset));

                using (SubTransaction sub = new SubTransaction(document))
                {
                    bool started = false;
                    try
                    {
                        sub.Start();
                        started = true;
                        Dimension dimension = document.Create.NewDimension(view, Line.CreateBound(start, end), references);
                        if (dimension != null && sub.Commit() == TransactionStatus.Committed)
                            created++;
                        else if (dimension == null)
                            sub.RollBack();
                        started = false;
                    }
                    catch (Exception ex)
                    {
                        if (started)
                        {
                            try { sub.RollBack(); }
                            catch { /* La transacción principal resolverá su propio estado. */ }
                        }
                        if (errors.Count < 5)
                            errors.Add("Cadena " + (horizontal ? "horizontal" : "vertical") + ": " + ex.Message);
                        RegistroErrores.Registrar("Acotar entre columnas", ex);
                    }
                }
            }
            return created;
        }

        /// <summary>Caras planas extremas perpendiculares al eje (coordenadas medidas desde el origen de la vista).</summary>
        private static bool CarasExtremas(View view, IList<FaceInfo> faces, XYZ axis,
            out double minimum, out double maximum, out Reference first, out Reference last)
        {
            minimum = Double.MaxValue;
            maximum = Double.MinValue;
            first = null;
            last = null;
            foreach (FaceInfo face in faces)
            {
                if (Math.Abs(face.Normal.DotProduct(axis)) < ToleranciaParalelismo)
                    continue;
                double coordinate = face.Origin.Subtract(view.Origin).DotProduct(axis);
                if (coordinate < minimum)
                {
                    minimum = coordinate;
                    first = face.Reference;
                }
                if (coordinate > maximum)
                {
                    maximum = coordinate;
                    last = face.Reference;
                }
            }
            return first != null && last != null && maximum - minimum > ToleranciaDistancia;
        }

        /// <summary>Cota absoluta del plano de corte de la vista, si se puede leer.</summary>
        private static double? AlturaDeCorte(Document document, ViewPlan view)
        {
            try
            {
                PlanViewRange range = view.GetViewRange();
                Level level = document.GetElement(range.GetLevelId(PlanViewPlane.CutPlane)) as Level
                    ?? view.GenLevel;
                if (level == null)
                    return null;
                return level.Elevation + range.GetOffset(PlanViewPlane.CutPlane);
            }
            catch
            {
                return null;
            }
        }

        private sealed class ColumnaEnPlanta
        {
            internal double U;
            internal double V;
            internal bool Cortada;
            internal double MinU, MaxU, MinV, MaxV;
            internal Reference RefMinU, RefMaxU, RefMinV, RefMaxV;
        }

        /// <summary>
        /// Recorre sólidos y geometría anidada. Las transformaciones permiten
        /// analizar normales y posiciones de caras en coordenadas del modelo.
        /// </summary>
        private static void CollectPlanarFaces(
            GeometryElement geometry,
            Transform parentTransform,
            IList<FaceInfo> result)
        {
            foreach (GeometryObject geometryObject in geometry)
            {
                Solid solid = geometryObject as Solid;
                if (solid != null && solid.Faces.Size > 0)
                {
                    foreach (Face face in solid.Faces)
                    {
                        PlanarFace planarFace = face as PlanarFace;
                        if (planarFace == null || planarFace.Reference == null)
                            continue;

                        XYZ normal = parentTransform.OfVector(planarFace.FaceNormal);
                        if (normal.GetLength() < ToleranciaDistancia)
                            continue;

                        result.Add(new FaceInfo
                        {
                            Reference = planarFace.Reference,
                            Origin = parentTransform.OfPoint(planarFace.Origin),
                            Normal = normal.Normalize()
                        });
                    }

                    continue;
                }

                GeometryInstance instance = geometryObject as GeometryInstance;
                if (instance != null)
                {
                    Transform transform = parentTransform.Multiply(instance.Transform);
                    CollectPlanarFaces(instance.GetSymbolGeometry(), transform, result);
                }
            }
        }

        /// <summary>
        /// Elige las caras extremas paralelas al eje de cota y sitúa la línea
        /// fuera de la caja envolvente proyectada sobre el otro eje de la vista.
        /// </summary>
        private static DimensionJob BuildJob(
            Element element,
            ViewPlan view,
            IList<FaceInfo> faces,
            XYZ dimensionAxis,
            XYZ offsetAxis)
        {
            FaceInfo first = null;
            FaceInfo last = null;
            double minimum = Double.MaxValue;
            double maximum = Double.MinValue;

            foreach (FaceInfo face in faces)
            {
                if (Math.Abs(face.Normal.DotProduct(dimensionAxis)) < ToleranciaParalelismo)
                    continue;

                double coordinate = face.Origin.Subtract(view.Origin).DotProduct(dimensionAxis);
                if (coordinate < minimum)
                {
                    minimum = coordinate;
                    first = face;
                }

                if (coordinate > maximum)
                {
                    maximum = coordinate;
                    last = face;
                }
            }

            if (first == null || last == null || maximum - minimum < ToleranciaDistancia)
                return null;

            double offset = GetMaximumProjection(element, view, offsetAxis)
                + SeparacionCota;

            XYZ start = view.Origin
                .Add(dimensionAxis.Multiply(minimum))
                .Add(offsetAxis.Multiply(offset));
            XYZ end = view.Origin
                .Add(dimensionAxis.Multiply(maximum))
                .Add(offsetAxis.Multiply(offset));

            return new DimensionJob
            {
                ElementId = element.Id,
                FirstReference = first.Reference,
                SecondReference = last.Reference,
                DimensionLine = Line.CreateBound(start, end)
            };
        }

        /// <summary>
        /// Proyecta las ocho esquinas de BoundingBoxXYZ. Se aplica su Transform
        /// porque Min y Max pueden estar expresados en coordenadas locales.
        /// </summary>
        private static double GetMaximumProjection(Element element, View view, XYZ axis)
        {
            BoundingBoxXYZ box = element.get_BoundingBox(view) ?? element.get_BoundingBox(null);
            if (box == null)
                return 0.0;

            double maximum = Double.MinValue;
            for (int x = 0; x <= 1; x++)
            {
                for (int y = 0; y <= 1; y++)
                {
                    for (int z = 0; z <= 1; z++)
                    {
                        XYZ localPoint = new XYZ(
                            x == 0 ? box.Min.X : box.Max.X,
                            y == 0 ? box.Min.Y : box.Max.Y,
                            z == 0 ? box.Min.Z : box.Max.Z);
                        XYZ modelPoint = box.Transform.OfPoint(localPoint);
                        double projection = modelPoint.Subtract(view.Origin).DotProduct(axis);
                        maximum = Math.Max(maximum, projection);
                    }
                }
            }

            return maximum == Double.MinValue ? 0.0 : maximum;
        }

        private sealed class FaceInfo
        {
            internal Reference Reference;
            internal XYZ Origin;
            internal XYZ Normal;
        }

        private sealed class DimensionJob
        {
            internal ElementId ElementId;
            internal Reference FirstReference;
            internal Reference SecondReference;
            internal Line DimensionLine;
        }
    }
}
