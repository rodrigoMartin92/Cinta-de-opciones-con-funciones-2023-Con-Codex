using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables;
using CintaDeOpciones_Revit._005_Acciones_Revit;

namespace CintaDeOpciones_Revit._003_PanelWPF_2
{
    /// <summary>Comando de cinta que alterna la visibilidad del segundo panel.</summary>
    [Transaction(TransactionMode.Manual)]
    public class TogglePanelDosCommand : IExternalCommand
    {
        public Result Execute(
            ExternalCommandData commandData,
            ref string message,
            ElementSet elements)
        {
            try
            {
                DockablePaneId id = new DockablePaneId(DockablePaneIds.PanelDos);
                DockablePane pane = commandData.Application.GetDockablePane(id);
                Toggle(pane);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                RegistroErrores.Registrar("Comando " + GetType().Name, ex);
                message = ex.Message;
                return Result.Failed;
            }
        }

        private static void Toggle(DockablePane pane)
        {
            if (pane.IsShown())
                pane.Hide();
            else
                pane.Show();
        }
    }
}
