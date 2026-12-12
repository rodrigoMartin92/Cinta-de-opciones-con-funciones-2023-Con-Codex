using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Coloca una etiqueta estructural asociada a cada columna visible en la
    /// vista de planta activa. La familia de etiqueta controla el texto mostrado.
    /// </summary> 
    internal static class EtiquetadorColumnas
    {
        private static readonly double SeparacionEtiqueta =
            UnitUtils.ConvertToInternalUnits(500.0, UnitTypeId.Millimeters);

        internal static void Ejecutar(UIApplication uiApplication)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Etiquetar columnas", "No hay un documento activo.");
                return;
            }

            Document document = uiDocument.Document;
            ViewPlan view = document.ActiveView as ViewPlan;
            if (view == null)
            {
                TaskDialog.Show("Etiquetar columnas", "Activa una vista de planta para etiquetar las columnas visibles.");
                return;
            }

            IList<Element> columns = new FilteredElementCollector(document, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WhereElementIsNotElementType()
                .ToElements();

            if (columns.Count == 0)
            {
                TaskDialog.Show("Etiquetar columnas", "No hay columnas estructurales visibles en esta vista.");
                return;
            }

            FamilySymbol tagType = GetColumnTagType(document);
            if (tagType == null)
            {
                TaskDialog.Show(
                    "Etiquetar columnas",
                    "El proyecto no tiene cargada una familia de etiqueta para columnas estructurales. " +
                    "Carga una etiqueta de categoría Column Tags y vuelve a ejecutar el comando.");
                return;
            }

            // No crear una segunda etiqueta si la columna ya está etiquetada en esta vista.
            HashSet<ElementId> alreadyTagged = GetAlreadyTaggedElementIds(document, view);
            int created = 0;
            int skipped = 0;
            List<string> errors = new List<string>();

            using (Transaction transaction = new Transaction(document, "Etiquetar columnas estructurales"))
            {
                transaction.Start();

                if (!tagType.IsActive)
                {
                    tagType.Activate();
                    document.Regenerate();
                }

                foreach (Element column in columns)
                {
                    if (alreadyTagged.Contains(column.Id))
                    {
                        skipped++;
                        continue;
                    }

                    Reference reference = new Reference(column);
                    XYZ anchor = GetPointInView(column, view);
                    XYZ head = anchor.Add(view.UpDirection.Multiply(SeparacionEtiqueta));

                    using (SubTransaction subTransaction = new SubTransaction(document))
                    {
                        bool started = false;
                        try
                        {
                            subTransaction.Start();
                            started = true;

                            // El overload con tagType.Id selecciona explícitamente la familia
                            // de etiqueta que se usará, en vez de depender de una elección implícita.
                            IndependentTag tag = IndependentTag.Create(
                                document,
                                tagType.Id,
                                view.Id,
                                reference,
                                true,
                                TagOrientation.Horizontal,
                                anchor);

                            if (tag == null)
                            {
                                subTransaction.RollBack();
                                started = false;
                                skipped++;
                                continue;
                            }

                            // El extremo de la directriz queda en la columna y la cabeza
                            // se separa del elemento para que el texto no lo tape.
                            tag.LeaderEndCondition = LeaderEndCondition.Free;
                            tag.SetLeaderEnd(reference, anchor);
                            tag.TagHeadPosition = head;

                            if (subTransaction.Commit() == TransactionStatus.Committed)
                            {
                                created++;
                                alreadyTagged.Add(column.Id);
                            }
                            else
                            {
                                skipped++;
                            }

                            started = false;
                        }
                        catch (Exception ex)
                        {
                            if (started)
                            {
                                try { subTransaction.RollBack(); }
                                catch { /* La transacción principal conserva el control del documento. */ }
                            }

                            skipped++;
                            if (errors.Count < 3)
                                errors.Add("Id " + column.Id.IntegerValue + ": " + ex.Message);
                            RegistroErrores.Registrar("Etiquetar columnas", ex);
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
            report.AppendFormat("Etiquetas creadas: {0}", created);
            report.AppendLine();
            report.AppendFormat("Tipo de etiqueta: {0} - {1}", tagType.FamilyName, tagType.Name);
            if (skipped > 0)
            {
                report.AppendLine();
                report.AppendFormat("Omitidas o ya etiquetadas: {0}", skipped);
            }

            if (errors.Count > 0)
            {
                report.AppendLine();
                report.AppendLine();
                report.AppendLine("Detalles de algunos elementos:");
                foreach (string error in errors)
                    report.AppendLine(error);
            }

            report.AppendLine();
            report.AppendLine();
            report.Append("El texto depende de los parámetros configurados en la familia de etiqueta. ");
            report.Append("Para mostrar el nombre del tipo, esa familia debe tener una etiqueta de texto que incluya dicho nombre.");

            TaskDialog.Show("Etiquetar columnas", report.ToString());
        }

        /// <summary>
        /// Prefiere el tipo de etiqueta predeterminado de la categoría; si el
        /// documento no lo define, usa el primer tipo cargado en orden alfabético.
        /// </summary>
        private static FamilySymbol GetColumnTagType(Document document)
        {
            ElementId tagCategoryId = new ElementId(BuiltInCategory.OST_StructuralColumnTags);
            ElementId defaultTypeId = document.GetDefaultFamilyTypeId(tagCategoryId);
            FamilySymbol defaultType = document.GetElement(defaultTypeId) as FamilySymbol;
            if (defaultType != null)
                return defaultType;

            List<FamilySymbol> tagTypes = new FilteredElementCollector(document)
                .OfCategory(BuiltInCategory.OST_StructuralColumnTags)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .ToList();

            tagTypes.Sort((left, right) =>
            {
                int familyOrder = String.Compare(
                    left.FamilyName, right.FamilyName, StringComparison.CurrentCultureIgnoreCase);
                return familyOrder != 0
                    ? familyOrder
                    : String.Compare(left.Name, right.Name, StringComparison.CurrentCultureIgnoreCase);
            });

            return tagTypes.Count == 0 ? null : tagTypes[0];
        }

        /// <summary>Recopila IDs de elementos que ya tienen etiqueta en esta vista.</summary>
        private static HashSet<ElementId> GetAlreadyTaggedElementIds(Document document, ViewPlan view)
        {
            HashSet<ElementId> result = new HashSet<ElementId>();
            IEnumerable<IndependentTag> tags = new FilteredElementCollector(document, view.Id)
                .OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>();

            foreach (IndependentTag tag in tags)
            {
                foreach (ElementId elementId in tag.GetTaggedLocalElementIds())
                    result.Add(elementId);
            }

            return result;
        }

        /// <summary>
        /// Sitúa el punto de anclaje en el centro de la caja envolvente y lo
        /// proyecta al plano de la vista; sirve para columnas verticales en planta.
        /// </summary>
        private static XYZ GetPointInView(Element element, ViewPlan view)
        {
            BoundingBoxXYZ box = element.get_BoundingBox(view) ?? element.get_BoundingBox(null);
            XYZ center = box == null
                ? XYZ.Zero
                : box.Transform.OfPoint(new XYZ(
                    (box.Min.X + box.Max.X) / 2.0,
                    (box.Min.Y + box.Max.Y) / 2.0,
                    (box.Min.Z + box.Max.Z) / 2.0));

            XYZ fromOrigin = center.Subtract(view.Origin);
            double right = fromOrigin.DotProduct(view.RightDirection);
            double up = fromOrigin.DotProduct(view.UpDirection);

            return view.Origin
                .Add(view.RightDirection.Multiply(right))
                .Add(view.UpDirection.Multiply(up));
        }
    }
}
