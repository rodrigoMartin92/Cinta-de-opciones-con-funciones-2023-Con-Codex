using Autodesk.Revit.DB;
using Autodesk.Revit.UI.Selection;
using System;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Permite seleccionar solamente elementos que pertenecen a las categorías indicadas.
    /// Las categorías se comparan por nombre, sin distinguir mayúsculas de minúsculas.
    /// </summary>
    public class FiltroDeSeleccionDeCategoriaMultiple : ISelectionFilter
    {
        private readonly string[] categorias;

        public FiltroDeSeleccionDeCategoriaMultiple(params string[] categorias)
        {
            this.categorias = categorias ?? new string[0];
        }

        public bool AllowElement(Element element)
        {
            return element != null
                && element.Category != null
                && Array.Exists(categorias, categoria =>
                    String.Equals(categoria, element.Category.Name, StringComparison.OrdinalIgnoreCase));
        }

        public bool AllowReference(Reference reference, XYZ position)
        {
            return true;
        }
    }
}
