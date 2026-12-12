using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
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
