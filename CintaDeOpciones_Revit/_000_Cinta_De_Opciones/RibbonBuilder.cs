using Autodesk.Revit.UI;
using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using CintaDeOpciones_Revit._002_PanelWPF_1;
using CintaDeOpciones_Revit._003_PanelWPF_2;

namespace CintaDeOpciones_Revit._000_Cinta_De_Opciones
{
    /// <summary>
    /// Construye los controles de la cinta. Mantener este código separado de
    /// App permite modificar pestañas, paneles e iconos sin tocar el ciclo de vida.
    /// </summary>
    internal static class RibbonBuilder
    {
        private const string TabName = "Plug ins - Rodrigo Martin";

        public static void CreateRibbon(UIControlledApplication application)
        {
            application.CreateRibbonTab(TabName);

            RibbonPanel panelUno = application.CreateRibbonPanel(TabName, "Panel 1");
            RibbonPanel panelDos = application.CreateRibbonPanel(TabName, "Panel 2");
            string assemblyPath = Assembly.GetExecutingAssembly().Location;

            AddPanelButton(
                panelUno,
                "MostrarPanelUno",
                "Panel WPF 1",
                assemblyPath,
                typeof(TogglePanelUnoCommand).FullName,
                "iconA1.png");

            AddPanelButton(
                panelDos,
                "MostrarPanelDos",
                "Panel WPF 2",
                assemblyPath,
                typeof(TogglePanelDosCommand).FullName,
                "iconA2.png");
        }

        private static void AddPanelButton(
            RibbonPanel panel,
            string internalName,
            string displayName,
            string assemblyPath,
            string commandClass,
            string iconName)
        {
            PushButtonData buttonData = new PushButtonData(
                internalName,
                displayName,
                assemblyPath,
                commandClass);

            PushButton button = panel.AddItem(buttonData) as PushButton;
            if (button == null)
            {
                throw new InvalidOperationException(
                    "Revit no pudo crear el botón " + displayName + ".");
            }

            button.ToolTip = "Mostrar u ocultar " + displayName + ".";
            button.LargeImage = LoadEmbeddedIcon(iconName);
        }

        /// <summary>
        /// Lee el icono incluido en el ensamblado. Así el complemento no depende
        /// de una ruta local de Dropbox u otra carpeta de desarrollo.
        /// </summary>
        private static BitmapImage LoadEmbeddedIcon(string fileName)
        {
            string resourceName = "CintaDeOpciones_Revit.Imagenes.Iconos." + fileName;
            Assembly assembly = Assembly.GetExecutingAssembly();

            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    throw new FileNotFoundException(
                        "No se encontró el icono incrustado " + resourceName + ".");
                }

                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
