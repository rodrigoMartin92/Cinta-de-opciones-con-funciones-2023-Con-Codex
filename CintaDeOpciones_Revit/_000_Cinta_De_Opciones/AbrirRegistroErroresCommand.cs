using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._000_Cinta_De_Opciones
{
    /// <summary>Botón de cinta que abre el registro de errores del complemento.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class AbrirRegistroErroresCommand : IExternalCommand
    {
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {
            try
            {
                if (!RegistroErrores.AbrirRegistro())
                {
                    TaskDialog.Show(
                        "Registro de errores",
                        "Todavía no se registró ningún error." + Environment.NewLine + Environment.NewLine
                        + "Cuando ocurra alguno, se guardará en:" + Environment.NewLine + RegistroErrores.Carpeta);
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                RegistroErrores.Registrar("Abrir el registro de errores", ex);
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
