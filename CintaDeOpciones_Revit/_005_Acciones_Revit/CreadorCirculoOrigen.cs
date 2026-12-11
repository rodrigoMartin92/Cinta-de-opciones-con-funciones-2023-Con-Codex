using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Dibuja un círculo de 1 m de diámetro con una línea de modelo, centrado en el
    /// origen interno del modelo (0, 0, 0), sobre el plano horizontal Z = 0.
    /// Sirve como marca de referencia para ubicar el origen interno.
    /// </summary>
    internal static class CreadorCirculoOrigen
    {
        private const double DiametroMm = 1000;

        internal static void Ejecutar(UIApplication uiApplication)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            if (document.IsFamilyDocument)
            {
                TaskDialog.Show("Círculo en el origen", "Esta herramienta necesita un documento de proyecto.");
                return;
            }

            double radio = UnitUtils.ConvertToInternalUnits(DiametroMm / 2, UnitTypeId.Millimeters);
            Plane plano = Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero);

            using (Transaction transaccion = new Transaction(document, "Círculo en el origen interno"))
            {
                transaccion.Start();

                SketchPlane sketchPlane = SketchPlane.Create(document, plano);
                try
                {
                    // Círculo completo en una sola línea de modelo.
                    Arc circulo = Arc.Create(plano, radio, 0, 2 * Math.PI);
                    document.Create.NewModelCurve(circulo, sketchPlane);
                }
                catch (Exception)
                {
                    // Si Revit no acepta el círculo cerrado, se dibuja con dos semicírculos.
                    document.Create.NewModelCurve(Arc.Create(plano, radio, 0, Math.PI), sketchPlane);
                    document.Create.NewModelCurve(Arc.Create(plano, radio, Math.PI, 2 * Math.PI), sketchPlane);
                }

                transaccion.Commit();
            }
        }
    }
}
