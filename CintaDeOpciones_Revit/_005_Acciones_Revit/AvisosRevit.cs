using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Carteles de Revit (TaskDialog) para avisar qué no se pudo mover o rotar y por qué.
    /// Todos los problemas de una misma operación van en un solo cartel.
    /// Debe llamarse en contexto de la API (desde RequestHandler).
    /// </summary>
    internal static class AvisosRevit
    {
        private const int MaximoLineas = 25;

        internal static void Mostrar(string titulo, string resumen, IList<string> problemas)
        {
            if (problemas == null || problemas.Count == 0)
                return;

            RegistroErrores.RegistrarAviso(titulo, resumen + ": " + String.Join(" | ", problemas));

            IEnumerable<string> lineas = problemas.Take(MaximoLineas).Select(p => "• " + p);
            string contenido = String.Join(Environment.NewLine, lineas);
            if (problemas.Count > MaximoLineas)
                contenido += Environment.NewLine + "... y " + (problemas.Count - MaximoLineas) + " más.";

            TaskDialog cartel = new TaskDialog(titulo)
            {
                MainIcon = TaskDialogIcon.TaskDialogIconWarning,
                MainInstruction = resumen,
                MainContent = contenido,
                CommonButtons = TaskDialogCommonButtons.Close
            };
            cartel.Show();
        }

        internal static void Mostrar(string titulo, string resumen, string problema)
        {
            Mostrar(titulo, resumen, new List<string> { problema });
        }
    }
}
