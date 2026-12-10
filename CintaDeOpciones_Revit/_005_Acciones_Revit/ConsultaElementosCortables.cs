using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Funciones de consulta para encontrar elementos de categorías cortables.</summary>
    internal static class ConsultaElementosCortables
    {
        private const int MaximoRenglonesEnDialogo = 180;

        internal static void Mostrar(UIApplication uiApplication)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Elementos cortables", "No hay ningún documento activo.");
                return;
            }

            int total = 0;
            List<string> renglones = new List<string>();
            foreach (Element element in new FilteredElementCollector(uiDocument.Document).WhereElementIsNotElementType())
            {
                Category category = element.Category;
                if (category == null || !category.IsCuttable)
                    continue;

                total++;
                if (renglones.Count < MaximoRenglonesEnDialogo)
                {
                    renglones.Add(String.Format(
                        "Id {0} | {1} | {2}",
                        element.Id.IntegerValue,
                        category.Name,
                        element.Name));
                }
            }

            if (total == 0)
            {
                TaskDialog.Show("Elementos cortables", "No se encontraron instancias de categorías cortables.");
                return;
            }

            string texto = String.Format(
                "Instancias encontradas: {0}{1}{1}{2}",
                total,
                Environment.NewLine,
                String.Join(Environment.NewLine, renglones));
            if (total > renglones.Count)
            {
                texto += String.Format(
                    "{0}{0}Se muestran las primeras {1}; se omitieron {2}.",
                    Environment.NewLine,
                    renglones.Count,
                    total - renglones.Count);
            }

            TaskDialog.Show("Elementos cortables", texto);
        }
    }
}
