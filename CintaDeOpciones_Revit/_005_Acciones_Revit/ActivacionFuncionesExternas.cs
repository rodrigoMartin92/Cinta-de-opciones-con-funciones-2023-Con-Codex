using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Punto de entrada para Herramientas externas. Esta clase adapta el
    /// contrato IExternalCommand de Revit y delega el trabajo a FuncionesBasicas.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ActivacionFuncionesExternas : IExternalCommand
    {
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {
            try
            {
                FuncionesBasicas.MostrarElementosCortables(commandData.Application);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                return Result.Failed;
            }
        }
    }
}
