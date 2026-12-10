using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Ejemplo de consulta de solo lectura inspirado en los colectores de RAPI 2.
    /// Recorre instancias del documento y agrupa el resultado por categoría.
    /// </summary>
    internal static class ConsultaResumenCategorias
    {
        private const int MaximoRenglonesEnDialogo = 150;

        internal static void Mostrar(UIApplication uiApplication)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Resumen por categoría", "No hay ningún documento activo.");
                return;
            }

            // Filtrar tipos evita contar definiciones de familia y otros ElementType.
            // El collector debe construirse y usarse dentro del contexto de la API de Revit.
            FilteredElementCollector collector = new FilteredElementCollector(uiDocument.Document)
                .WhereElementIsNotElementType();

            // La clave es el nombre visible de la categoría; el valor es el total de instancias.
            SortedDictionary<string, int> cantidades =
                new SortedDictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);

            foreach (Element element in collector)
            {
                Category category = element.Category;
                if (category == null)
                    continue; // Algunos elementos del documento no pertenecen a una categoría.

                int cantidadActual;
                if (cantidades.TryGetValue(category.Name, out cantidadActual))
                    cantidades[category.Name] = cantidadActual + 1;
                else
                    cantidades.Add(category.Name, 1);
            }

            if (cantidades.Count == 0)
            {
                TaskDialog.Show("Resumen por categoría", "No se encontraron instancias con categoría.");
                return;
            }

            List<string> renglones = new List<string>();
            int totalInstancias = 0;
            foreach (KeyValuePair<string, int> categoria in cantidades)
            {
                totalInstancias += categoria.Value;
                if (renglones.Count < MaximoRenglonesEnDialogo)
                {
                    renglones.Add(String.Format("{0}: {1}", categoria.Key, categoria.Value));
                }
            }

            string resultado = String.Format(
                "Categorías: {0} | Instancias: {1}{2}{2}{3}",
                cantidades.Count,
                totalInstancias,
                Environment.NewLine,
                String.Join(Environment.NewLine, renglones));

            if (cantidades.Count > renglones.Count)
            {
                resultado += String.Format(
                    "{0}{0}Se muestran las primeras {1} categorías.",
                    Environment.NewLine,
                    renglones.Count);
            }

            TaskDialog.Show("Resumen por categoría", resultado);
        }
    }
}
