using Autodesk.Revit.UI;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Funciones pequeñas para probar llamadas desde un comando externo.</summary>
    internal static class FuncionDePrueba
    {
        internal static void MostrarMensaje()
        {
            TaskDialog.Show("Función de prueba", "Función 1");
        }
    }
}
