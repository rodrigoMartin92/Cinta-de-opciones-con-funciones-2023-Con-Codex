using Autodesk.Revit.UI;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Lugar único donde el complemento anota y comunica los errores.
    /// Cada error se agrega a un archivo de texto por mes en
    /// %LOCALAPPDATA%\CintaDeOpciones_Revit\Registro (errores_AAAA-MM.log),
    /// con fecha, versión de Revit y del complemento, qué se estaba haciendo y el detalle técnico.
    /// Nunca lanza excepciones: si no puede escribir, sigue sin interrumpir a Revit.
    /// </summary>
    internal static class RegistroErrores
    {
        private const int MesesQueSeConservan = 6;
        private const int MaximoDetalleEnCartel = 1500;
        private static readonly object Candado = new object();
        private static string _versionRevit = "?";

        /// <summary>Carpeta donde se guardan los registros.</summary>
        internal static string Carpeta
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CintaDeOpciones_Revit",
                    "Registro");
            }
        }

        /// <summary>Archivo del mes actual.</summary>
        internal static string ArchivoActual
        {
            get { return Path.Combine(Carpeta, "errores_" + DateTime.Now.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".log"); }
        }

        /// <summary>Se llama una vez al iniciar (App.OnStartup). Borra registros viejos.</summary>
        internal static void Inicializar(string versionRevit)
        {
            _versionRevit = String.IsNullOrEmpty(versionRevit) ? "?" : versionRevit;
            try
            {
                if (!Directory.Exists(Carpeta))
                    return;
                DateTime limite = DateTime.Now.AddMonths(-MesesQueSeConservan);
                foreach (string archivo in Directory.GetFiles(Carpeta, "errores_*.log"))
                {
                    if (File.GetLastWriteTime(archivo) < limite)
                        File.Delete(archivo);
                }
            }
            catch (Exception)
            {
                // Limpiar el registro nunca debe impedir que arranque el complemento.
            }
        }

        /// <summary>Anota el error en el archivo, sin mostrar nada al usuario.</summary>
        internal static void Registrar(string contexto, Exception ex)
        {
            if (ex == null)
                return;

            StringBuilder texto = new StringBuilder();
            texto.AppendLine("==================================================================");
            texto.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                + "  |  Revit " + _versionRevit
                + "  |  Complemento " + VersionComplemento());
            texto.AppendLine("Qué se estaba haciendo: " + (String.IsNullOrEmpty(contexto) ? "(sin dato)" : contexto));
            texto.AppendLine("Error: " + ex.GetType().FullName + ": " + ex.Message);
            texto.AppendLine("Detalle:");
            texto.AppendLine(ex.ToString());
            Escribir(texto.ToString());
        }

        /// <summary>Anota un aviso sin excepción (por ejemplo, un dato inesperado).</summary>
        internal static void RegistrarAviso(string contexto, string mensaje)
        {
            Escribir(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                + "  |  AVISO  |  " + contexto + ": " + mensaje + Environment.NewLine);
        }

        /// <summary>
        /// Anota el error y muestra un cartel de Revit breve, con el detalle técnico plegado
        /// y un enlace para abrir el registro. Llamar desde el hilo de Revit.
        /// </summary>
        internal static void Informar(string contexto, Exception ex)
        {
            Registrar(contexto, ex);
            try
            {
                string detalle = ex == null ? "" : ex.ToString();
                if (detalle.Length > MaximoDetalleEnCartel)
                    detalle = detalle.Substring(0, MaximoDetalleEnCartel) + "...";

                TaskDialog cartel = new TaskDialog("Complemento - error")
                {
                    MainIcon = TaskDialogIcon.TaskDialogIconWarning,
                    MainInstruction = "No se pudo completar: " + contexto,
                    MainContent = (ex == null ? "" : ex.Message + Environment.NewLine + Environment.NewLine)
                        + "El detalle quedó guardado en el registro de errores.",
                    ExpandedContent = detalle,
                    CommonButtons = TaskDialogCommonButtons.Close
                };
                cartel.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Abrir el registro de errores");

                if (cartel.Show() == TaskDialogResult.CommandLink1)
                    AbrirRegistro();
            }
            catch (Exception)
            {
                // Si ni siquiera se puede mostrar el cartel, el error ya quedó anotado.
            }
        }

        /// <summary>
        /// Abre el registro más reciente con el programa asociado (normalmente el Bloc de notas).
        /// Devuelve false si todavía no hay ningún error anotado.
        /// </summary>
        internal static bool AbrirRegistro()
        {
            if (!Directory.Exists(Carpeta))
                return false;

            string masReciente = Directory.GetFiles(Carpeta, "errores_*.log")
                .OrderByDescending(a => File.GetLastWriteTime(a))
                .FirstOrDefault();
            if (masReciente == null)
                return false;

            Process.Start(new ProcessStartInfo(masReciente) { UseShellExecute = true });
            return true;
        }

        /// <summary>True si la excepción pasó por código de este complemento.</summary>
        internal static bool EsDelComplemento(Exception ex)
        {
            return ex != null && ex.ToString().IndexOf("CintaDeOpciones_Revit.", StringComparison.Ordinal) >= 0;
        }

        private static void Escribir(string texto)
        {
            try
            {
                lock (Candado)
                {
                    Directory.CreateDirectory(Carpeta);
                    File.AppendAllText(ArchivoActual, texto, Encoding.UTF8);
                }
            }
            catch (Exception)
            {
                // Sin permisos o disco lleno: no hay más que hacer, y no se interrumpe a Revit.
            }
        }

        private static string VersionComplemento()
        {
            try
            {
                return Assembly.GetExecutingAssembly().GetName().Version.ToString();
            }
            catch (Exception)
            {
                return "?";
            }
        }
    }
}
