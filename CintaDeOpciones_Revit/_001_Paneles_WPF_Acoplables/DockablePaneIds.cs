using System;

namespace CintaDeOpciones_Revit._001_Paneles_WPF_Acoplables
{
    // Estos GUID deben permanecer estables para que Revit reconozca los paneles.
    internal static class DockablePaneIds
    {
        public static readonly Guid PanelCero = new Guid("4fcf40c0-11b7-42fc-a8e4-751b28b7d1e5");
        public static readonly Guid PanelUno = new Guid("6f6fe7f8-1f07-4189-8692-7064b5020450");
        public static readonly Guid PanelDos = new Guid("2eae0d32-b6d3-4dc8-b297-d887a5bbe635");
        public static readonly Guid PanelTres = new Guid("a1915d98-7152-4396-9527-a035a510cd04");
        public static readonly Guid PanelCuatro = new Guid("ff8cdb11-819c-4d7f-b03a-34c07ceb0d6f");
        public static readonly Guid PanelCinco = new Guid("b6984751-db7e-4e47-b833-5a227de4efc9");
        public static readonly Guid PanelSeis = new Guid("4078e821-8e3b-471a-9834-45bf402f899a");

        public const string PanelCeroTitle = "Formulario WPF 0 - Inspector";
        public const string PanelUnoTitle = "Formulario WPF 1";
        public const string PanelDosTitle = "Formulario WPF 2";
        public const string PanelTresTitle = "Formulario WPF 3";
        public const string PanelCuatroTitle = "Formulario WPF 4";
        public const string PanelCincoTitle = "Formulario WPF 5 - Ubicación precisa";
        public const string PanelSeisTitle = "Formulario WPF 6 - Armaduras";
    }
}
