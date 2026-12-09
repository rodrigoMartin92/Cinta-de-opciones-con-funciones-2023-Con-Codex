using Autodesk.Revit.DB;
using System;
using System.Collections.Generic;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Consultas de solo lectura sobre el modelo. Mantenerlas fuera del
    /// RequestHandler permite que el handler coordine y esta clase haga el trabajo.
    /// </summary>
    internal static class ConsultaCategorias
    {
        /// <summary>
        /// Devuelve una lista alfabética de las categorías que tienen al menos
        /// una instancia en el documento. Debe llamarse desde contexto de la API.
        /// </summary>
        public static IList<string> GetNamesWithInstances(Document document)
        {
            if (document == null)
                throw new ArgumentNullException("document");

            HashSet<int> seenCategoryIds = new HashSet<int>();
            List<string> names = new List<string>();

            FilteredElementCollector collector =
                new FilteredElementCollector(document).WhereElementIsNotElementType();

            foreach (Element element in collector)
            {
                Category category = element.Category;
                if (category == null)
                    continue;

                int categoryId = category.Id.IntegerValue;
                if (seenCategoryIds.Add(categoryId))
                    names.Add(category.Name);
            }

            names.Sort(StringComparer.CurrentCultureIgnoreCase);
            return names;
        }
    }
}
