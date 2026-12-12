using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Comando de cinta que consulta parámetros de la selección actual.</summary>
    [Transaction(TransactionMode.Manual)]
    public class MostrarAlmacenamientoSeleccionCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                ConsultaAlmacenamientoSeleccion.Mostrar(commandData.Application);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                RegistroErrores.Registrar("Comando " + GetType().Name, ex);
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
