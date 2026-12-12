using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Comando para probar el filtro espacial de cajas envolventes.</summary>
    [Transaction(TransactionMode.Manual)]
    public class MostrarElementosEnOrigenCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                ConsultaElementosEnOrigen.Mostrar(commandData.Application);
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
