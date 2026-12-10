using Autodesk.Revit.UI;
using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using CintaDeOpciones_Revit._002_PanelWPF_1;
using CintaDeOpciones_Revit._003_PanelWPF_2;
using CintaDeOpciones_Revit._005_Acciones_Revit;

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
            RibbonPanel panelConsultas = application.CreateRibbonPanel(TabName, "Consultas del modelo");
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

            // Las funciones de consulta son comandos independientes: el botón
            // solamente los activa y la lógica está en clases especializadas.
            AddCommandButton(
                panelConsultas,
                "MostrarAlmacenamientoSeleccion",
                "Parámetros\nseleccionados",
                assemblyPath,
                typeof(MostrarAlmacenamientoSeleccionCommand).FullName,
                "iconA3.png",
                "Muestra el tipo de almacenamiento y el valor de los parámetros de los elementos seleccionados.");

            AddCommandButton(
                panelConsultas,
                "MostrarResumenCategorias",
                "Resumen por\ncategoría",
                assemblyPath,
                typeof(MostrarResumenCategoriasCommand).FullName,
                "iconA4.png",
                "Cuenta las instancias del documento agrupándolas por categoría.");

            AddCommandButton(
                panelConsultas,
                "MostrarElementosEnOrigen",
                "Elementos en\nel origen",
                assemblyPath,
                typeof(MostrarElementosEnOrigenCommand).FullName,
                "iconA5.png",
                "Busca instancias cuya caja envolvente contiene el punto (0,0,0).");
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
            button.LargeImage = LoadEmbeddedIcon(iconName);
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
