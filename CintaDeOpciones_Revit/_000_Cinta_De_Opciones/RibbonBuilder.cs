using Autodesk.Revit.UI;
using System;
using System.IO;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CintaDeOpciones_Revit._002_PanelWPF_1;
using CintaDeOpciones_Revit._003_PanelWPF_2;
using CintaDeOpciones_Revit._006_PanelWPF_3;
using CintaDeOpciones_Revit._007_PanelWPF_4;
using CintaDeOpciones_Revit._008_PanelWPF_0;
using CintaDeOpciones_Revit._009_PanelWPF_5;
using CintaDeOpciones_Revit._010_PanelWPF_6;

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
                "MostrarPanelCero",
                "Panel WPF 0",
                assemblyPath,
                typeof(TogglePanelCeroCommand).FullName,
                "iconA0.png");

            AddPanelButton(
                panelUno,
                "MostrarPanelUno",
                "Panel WPF 1",
                assemblyPath,
                typeof(TogglePanelUnoCommand).FullName,
                "iconA1.png");

            // Los botones que muestran u ocultan los formularios WPF van juntos en el Panel 1.
            // El Panel 2 queda disponible para otros botones.
            AddPanelButton(
                panelUno,
                "MostrarPanelDos",
                "Panel WPF 2",
                assemblyPath,
                typeof(TogglePanelDosCommand).FullName,
                "iconA2.png");

            AddPanelButton(
                panelUno,
                "MostrarPanelTres",
                "Panel WPF 3",
                assemblyPath,
                typeof(TogglePanelTresCommand).FullName,
                "iconA3.png");

            AddPanelButton(
                panelUno,
                "MostrarPanelCuatro",
                "Panel WPF 4",
                assemblyPath,
                typeof(TogglePanelCuatroCommand).FullName,
                "iconA4.png");

            AddPanelButton(
                panelUno,
                "MostrarPanelCinco",
                "Panel WPF 5",
                assemblyPath,
                typeof(TogglePanelCincoCommand).FullName,
                "iconA5.png");

            AddPanelButton(
                panelUno,
                "MostrarPanelSeis",
                "Panel WPF 6",
                assemblyPath,
                typeof(TogglePanelSeisCommand).FullName,
                "iconA6.png");

            AddCommandButton(
                panelDos,
                "AbrirRegistroErrores",
                "Registro de errores",
                assemblyPath,
                typeof(AbrirRegistroErroresCommand).FullName,
                "_2Ico1.png",
                "Abre el archivo donde el complemento anota los errores (qué falló, cuándo y el detalle técnico).");
        }

        private static void AddCommandButton(
            RibbonPanel panel,
            string internalName,
            string displayName,
            string assemblyPath,
            string commandClass,
            string iconName,
            string toolTip)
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

            button.ToolTip = toolTip;
            button.LargeImage = LoadEmbeddedIcon(iconName, 32);
            button.Image = LoadEmbeddedIcon(iconName, 16);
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
            button.LargeImage = LoadEmbeddedIcon(iconName, 32);
            button.Image = LoadEmbeddedIcon(iconName, 16);
        }

        /// <summary>
        /// Lee el icono incluido en el ensamblado y lo devuelve de tamaño x tamaño píxeles
        /// a 96 ppp. Los PNG guardados a 72 ppp (como los de Imagenes\Iconos) WPF los
        /// agranda un 33 %, y por eso los íconos se veían más grandes que los nativos.
        /// Revit usa 32x32 para el ícono grande y 16x16 para el chico.
        /// </summary>
        private static BitmapSource LoadEmbeddedIcon(string fileName, int size)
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
                image.DecodePixelWidth = size;
                image.DecodePixelHeight = size;
                image.EndInit();

                // Se copian los píxeles a una imagen nueva a 96 ppp para que
                // 1 píxel = 1 unidad de WPF, sin importar el ppp del archivo.
                FormatConvertedBitmap converted = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
                int stride = converted.PixelWidth * 4;
                byte[] pixels = new byte[stride * converted.PixelHeight];
                converted.CopyPixels(pixels, stride, 0);

                BitmapSource icon = BitmapSource.Create(
                    converted.PixelWidth,
                    converted.PixelHeight,
                    96,
                    96,
                    PixelFormats.Pbgra32,
                    null,
                    pixels,
                    stride);
                icon.Freeze();
                return icon;
            }
        }
    }
}
