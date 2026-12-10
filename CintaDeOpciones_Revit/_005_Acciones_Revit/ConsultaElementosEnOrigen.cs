using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Adaptación didáctica de ObtenerObjetosPuntoCero de RAPI 2.
    /// Informa qué instancias tienen una caja envolvente que contiene (0,0,0).
    /// </summary>
    internal static class ConsultaElementosEnOrigen
    {
        private const int MaximoRenglonesEnDialogo = 150;

        internal static void Mostrar(UIApplication uiApplication)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Elementos en el origen", "No hay ningún documento activo.");
                return;
            }

            // XYZ representa una posición en coordenadas internas de Revit.
            XYZ origen = XYZ.Zero;

            // Este filtro espacial comprueba la BoundingBox de cada elemento.
            // Es una búsqueda aproximada: una caja puede contener el origen aunque
            // la geometría real del elemento no lo toque.
            BoundingBoxContainsPointFilter filtro = new BoundingBoxContainsPointFilter(origen);

            // Primero limitar a instancias y después aplicar el filtro espacial.
            FilteredElementCollector collector = new FilteredElementCollector(uiDocument.Document)
                .WhereElementIsNotElementType()
                .WherePasses(filtro);

            List<string> renglones = new List<string>();
            int total = 0;
            foreach (Element element in collector)
            {
                total++;
                if (renglones.Count < MaximoRenglonesEnDialogo)
                {
                    string categoria = element.Category == null ? "Sin categoría" : element.Category.Name;
                    renglones.Add(String.Format(
                        "Id {0} | {1} | {2}", element.Id.IntegerValue, categoria, element.Name));
                }
            }

            if (total == 0)
            {
                TaskDialog.Show("Elementos en el origen", "No se encontraron cajas envolventes que contengan (0,0,0).");
                return;
            }

            string resultado = String.Format(
                "Cajas envolventes encontradas: {0}{1}{1}{2}",
                total,
                Environment.NewLine,
                String.Join(Environment.NewLine, renglones));

            if (total > renglones.Count)
            {
                resultado += String.Format(
                    "{0}{0}Se muestran las primeras {1} instancias.",
                    Environment.NewLine,
                    renglones.Count);
            }

            TaskDialog.Show("Elementos en el origen", resultado);
        }
    }
}
