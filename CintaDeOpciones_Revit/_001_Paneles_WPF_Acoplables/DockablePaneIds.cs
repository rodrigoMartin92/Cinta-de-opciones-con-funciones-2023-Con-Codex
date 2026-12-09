using System;

namespace CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables
{
    // Estos GUID deben permanecer estables para que Revit reconozca los paneles.
    internal static class DockablePaneIds
    {
        public static readonly Guid PanelUno = new Guid("6f6fe7f8-1f07-4189-8692-7064b5020450");
        public static readonly Guid PanelDos = new Guid("2eae0d32-b6d3-4dc8-b297-d887a5bbe635");

        public const string PanelUnoTitle = "Formulario WPF 1";
        public const string PanelDosTitle = "Formulario WPF 2";
    }
}
