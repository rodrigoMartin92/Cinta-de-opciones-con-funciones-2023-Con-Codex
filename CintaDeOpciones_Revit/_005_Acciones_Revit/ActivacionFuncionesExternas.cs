using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Punto de entrada para Herramientas externas. Esta clase adapta el
    /// contrato IExternalCommand de Revit y delega el trabajo a la clase
    /// especializada que implementa la consulta solicitada.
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
                ConsultaAlmacenamientoSeleccion.Mostrar(
                    commandData.Application);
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
