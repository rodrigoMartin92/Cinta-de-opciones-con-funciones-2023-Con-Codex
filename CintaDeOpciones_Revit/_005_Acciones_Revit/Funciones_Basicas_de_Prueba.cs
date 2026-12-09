using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Autodesk.Revit.UI;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    internal static class Funciones_Basicas_de_Prueba
    {
        /// <summary>Muestra un cuadro de diálogo de prueba de Revit.</summary>
        internal static void Funcion_1()
        {
            TaskDialog.Show("funcion de prueba", "funcion 1");
        }
    }
}
