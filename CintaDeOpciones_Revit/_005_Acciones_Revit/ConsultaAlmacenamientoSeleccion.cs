using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Funciones relacionadas con el tipo de almacenamiento y el valor bruto
    /// de los parámetros de elementos seleccionados en Revit.
    /// </summary>
    internal static class ConsultaAlmacenamientoSeleccion
    {
        private const int MaximoRenglonesEnDialogo = 180;

        internal static void Mostrar(UIApplication uiApplication)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Parámetros seleccionados", "No hay ningún documento activo.");
                return;
            }

            Document document = uiDocument.Document;
            ICollection<ElementId> idsSeleccionados = uiDocument.Selection.GetElementIds();
            if (idsSeleccionados.Count == 0)
            {
                TaskDialog.Show("Parámetros seleccionados", "Selecciona uno o más elementos en Revit y vuelve a ejecutar el comando.");
                return;
            }

            int totalParametros = 0;
            List<string> renglones = new List<string>();
            foreach (ElementId id in idsSeleccionados)
            {
                Element element = document.GetElement(id);
                if (element == null)
                    continue;

                string categoria = element.Category == null ? "Sin categoría" : element.Category.Name;
                AgregarRenglon(renglones, String.Format(
                    "Elemento Id {0} | {1} | {2}", id.IntegerValue, categoria, element.Name));

                foreach (Parameter parameter in element.Parameters)
                {
                    totalParametros++;
                    string nombre = parameter.Definition == null ? "Parámetro sin nombre" : parameter.Definition.Name;
                    AgregarRenglon(renglones, String.Format(
                        "  {0} | {1} | {2}", nombre, parameter.StorageType, ObtenerValorAlmacenado(parameter)));
                }
            }

            if (totalParametros == 0)
            {
                TaskDialog.Show("Parámetros seleccionados", "Los elementos seleccionados no tienen parámetros para mostrar.");
                return;
            }

            string resultado = String.Format(
                "Elementos seleccionados: {0} | Parámetros encontrados: {1}{2}{2}{3}",
                idsSeleccionados.Count,
                totalParametros,
                Environment.NewLine,
                String.Join(Environment.NewLine, renglones));
            if (totalParametros + idsSeleccionados.Count > renglones.Count)
            {
                resultado += String.Format(
                    "{0}{0}Se alcanzó el límite de {1} renglones para mantener legible el diálogo.",
                    Environment.NewLine,
                    MaximoRenglonesEnDialogo);
            }

            TaskDialog.Show("Almacenamiento de parámetros", resultado);
        }

        /// <summary>
        /// Usa el accessor correspondiente al StorageType. Los valores Double
        /// se muestran en unidades internas de Revit.
        /// </summary>
        private static string ObtenerValorAlmacenado(Parameter parameter)
        {
            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return parameter.AsString() ?? "(null)";
                case StorageType.Integer:
                    return parameter.AsInteger().ToString(CultureInfo.InvariantCulture);
                case StorageType.Double:
                    return parameter.AsDouble().ToString("G", CultureInfo.InvariantCulture);
                case StorageType.ElementId:
                    ElementId id = parameter.AsElementId();
                    return id == ElementId.InvalidElementId
                        ? "ElementId inválido"
                        : id.IntegerValue.ToString(CultureInfo.InvariantCulture);
                default: // StorageType.None
                    return "(sin valor almacenado)";
            }
        }

        private static void AgregarRenglon(List<string> renglones, string texto)
        {
            if (renglones.Count < MaximoRenglonesEnDialogo)
                renglones.Add(texto);
        }
    }
}
