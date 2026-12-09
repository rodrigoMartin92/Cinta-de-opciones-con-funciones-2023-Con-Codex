using Autodesk.Revit.UI;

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
    }
}
