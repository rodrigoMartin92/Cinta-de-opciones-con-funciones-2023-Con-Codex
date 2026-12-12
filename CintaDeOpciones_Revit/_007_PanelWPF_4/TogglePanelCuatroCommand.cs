using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._007_PanelWPF_4
{
    /// <summary>Comando de cinta que alterna la visibilidad del cuarto panel.</summary>
    [Transaction(TransactionMode.Manual)]
    public class TogglePanelCuatroCommand : IExternalCommand
    {
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {
            try
            {
                DockablePaneId id = new DockablePaneId(DockablePaneIds.PanelCuatro);
                DockablePane pane = commandData.Application.GetDockablePane(id);
                if (pane.IsShown())
                    pane.Hide();
                else
                    pane.Show();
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
