using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Aquí se implementa el trabajo de las funciones. El comando externo
    /// únicamente las activa y devuelve a Revit el resultado de la ejecución.
    /// </summary>
    internal static class FuncionesBasicas
    {
        /// <summary>Muestra el TaskDialog básico de prueba.</summary>
        internal static void Funcion1()
        {
            TaskDialog.Show("funcion de prueba", "funcion 1");
        }

        /// <summary>
        /// Busca instancias del documento activo cuyas categorías tienen
        /// Category.IsCuttable y las muestra en un TaskDialog.
        /// </summary>
        internal static void MostrarElementosCortables(UIApplication uiApplication)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Elementos cortables", "No hay ningún documento activo.");
                return;
            }

            Document document = uiDocument.Document;
            const int maxRowsInDialog = 150;
            int totalCuttableElements = 0;
            List<string> rows = new List<string>();

            FilteredElementCollector collector =
                new FilteredElementCollector(document).WhereElementIsNotElementType();

            foreach (Element element in collector)
            {
                Category category = element.Category;
                if (category == null || !category.IsCuttable)
                    continue;

                totalCuttableElements++;
                if (rows.Count < maxRowsInDialog)
                {
                    rows.Add(String.Format(
                        "Id {0} | {1} | {2}",
                        element.Id.IntegerValue,
                        category.Name,
                        element.Name));
                }
            }

            if (totalCuttableElements == 0)
            {
                TaskDialog.Show(
                    "Elementos cortables",
                    "No se encontraron instancias de categorías cortables en el documento.");
                return;
            }

            string result = String.Format(
                "Instancias encontradas: {0}{1}{1}{2}",
                totalCuttableElements,
                Environment.NewLine,
                String.Join(Environment.NewLine, rows));

            if (totalCuttableElements > rows.Count)
            {
                result += String.Format(
                    "{0}{0}Se muestran las primeras {1}; hay {2} más.",
                    Environment.NewLine,
                    rows.Count,
                    totalCuttableElements - rows.Count);
            }

            TaskDialog.Show("Elementos cortables", result);
        }
    }
}
