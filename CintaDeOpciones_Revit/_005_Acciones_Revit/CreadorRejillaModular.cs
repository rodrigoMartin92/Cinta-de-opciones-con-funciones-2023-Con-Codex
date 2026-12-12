using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CintaDeOpciones_Revit._004_ExternalEvents;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Crea una grilla rectangular de líneas datum en el plano horizontal.
    /// X e Y indican los ejes globales del proyecto.
    /// </summary>
    internal static class CreadorRejillaModular
    {
        private const int MaximoModulosPorDireccion = 100;

        internal static void Ejecutar(UIApplication uiApplication, PendingRequest request)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");
            if (request == null)
                throw new ArgumentNullException("request");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Rejilla modular", "No hay un documento activo.");
                return;
            }

            Document document = uiDocument.Document;
            if (document.IsFamilyDocument)
            {
                TaskDialog.Show("Rejilla modular", "Las rejillas solo se pueden crear en un documento de proyecto.");
                return;
            }

            if (!(document.ActiveView is ViewPlan))
            {
                TaskDialog.Show("Rejilla modular", "Activa una vista de planta para crear la rejilla.");
                return;
            }

            if (request.SeparacionesXmm == null || request.SeparacionesYmm == null
                || request.SeparacionesXmm.Count < 1 || request.SeparacionesXmm.Count > MaximoModulosPorDireccion
                || request.SeparacionesYmm.Count < 1 || request.SeparacionesYmm.Count > MaximoModulosPorDireccion)
            {
                TaskDialog.Show(
                    "Rejilla modular",
                    "Ingresa entre 1 y " +
                    MaximoModulosPorDireccion + ".");
                return;
            }

            if (request.SeparacionesXmm.Any(value => value <= 0 || Double.IsNaN(value) || Double.IsInfinity(value))
                || request.SeparacionesYmm.Any(value => value <= 0 || Double.IsNaN(value) || Double.IsInfinity(value)))
            {
                TaskDialog.Show("Rejilla modular", "Todas las separaciones deben ser números mayores que cero.");
                return;
            }

            XYZ origen;
            try
            {
                // El usuario indica dónde empieza la esquina de la grilla.
                // PickPoint se ejecuta ahora dentro del contexto de la API de Revit.
                origen = uiDocument.Selection.PickPoint(
                    ObjectSnapTypes.None,
                    "Indica el punto de origen de la rejilla modular.");
            }
            catch (OperationCanceledException)
            {
                TaskDialog.Show("Rejilla modular", "Se canceló la creación de la rejilla.");
                return;
            }
            catch (InvalidOperationException)
            {
                TaskDialog.Show(
                    "Rejilla modular",
                    "La vista no tiene un plano de trabajo activo para elegir el punto de origen.");
                return;
            }

            // Cada entrada es la distancia hasta el siguiente eje. Acumulamos
            // sin ordenar para conservar el orden exacto indicado por el usuario.
            List<double> offsetsX = CreateCumulativeOffsets(request.SeparacionesXmm);
            List<double> offsetsY = CreateCumulativeOffsets(request.SeparacionesYmm);
            double extensionX = offsetsX[offsetsX.Count - 1];
            double extensionY = offsetsY[offsetsY.Count - 1];

            List<GridJob> gridJobs = new List<GridJob>();

            // Los módulos X se miden a lo largo de X. Por eso sus líneas
            // divisorias son paralelas a Y y se desplazan en X.
            foreach (double offsetX in offsetsX)
            {
                XYZ start = origen.Add(XYZ.BasisX.Multiply(offsetX));
                XYZ end = start.Add(XYZ.BasisY.Multiply(extensionY));
                gridJobs.Add(new GridJob(start, end, true));
            }

            // Los módulos Y se miden a lo largo de Y. Sus líneas divisorias
            // son paralelas a X y se desplazan en Y.
            foreach (double offsetY in offsetsY)
            {
                XYZ start = origen.Add(XYZ.BasisY.Multiply(offsetY));
                XYZ end = start.Add(XYZ.BasisX.Multiply(extensionX));
                gridJobs.Add(new GridJob(start, end, false));
            }

            int createdX = 0;
            int createdY = 0;
            int skipped = 0;
            List<string> errors = new List<string>();

            // Grid modifica el documento; todas las creaciones ocurren dentro
            // de una transacción. Cada línea usa una subtransacción para que un
            // error individual no descarte las demás líneas válidas.
            using (Transaction transaction = new Transaction(document, "Crear rejilla modular"))
            {
                transaction.Start();

                foreach (GridJob job in gridJobs)
                {
                    using (SubTransaction subTransaction = new SubTransaction(document))
                    {
                        bool started = false;
                        try
                        {
                            subTransaction.Start();
                            started = true;

                            Line line = Line.CreateBound(job.Start, job.End);
                            Grid grid = Grid.Create(document, line);
                            if (grid == null)
                            {
                                subTransaction.RollBack();
                                started = false;
                                skipped++;
                                continue;
                            }

                            TransactionStatus status = subTransaction.Commit();
                            started = false;
                            if (status == TransactionStatus.Committed)
                            {
                                if (job.IsXDivision)
                                    createdX++;
                                else
                                    createdY++;
                            }
                            else
                            {
                                skipped++;
                            }
                        }
                        catch (Exception ex)
                        {
                            if (started)
                            {
                                try { subTransaction.RollBack(); }
                                catch { /* La transacción principal gestiona el estado final. */ }
                            }

                            skipped++;
                            if (errors.Count < 3)
                                errors.Add(ex.Message);
                            RegistroErrores.Registrar("Crear rejilla modular", ex);
                        }
                    }
                }

                if (createdX + createdY == 0)
                    transaction.RollBack();
                else
                    transaction.Commit();
            }

            StringBuilder report = new StringBuilder();
            report.AppendFormat("Líneas en dirección X: {0}", createdX);
            report.AppendLine();
            report.AppendFormat("Líneas en dirección Y: {0}", createdY);
            report.AppendLine();
            report.AppendFormat("Total de líneas: {0}", createdX + createdY);
            report.AppendLine();
            report.AppendLine("Las rejillas se nombran automáticamente por Revit.");

            if (skipped > 0)
            {
                report.AppendLine();
                report.AppendFormat("Líneas omitidas: {0}", skipped);
            }

            if (errors.Count > 0)
            {
                report.AppendLine();
                report.AppendLine();
                report.AppendLine("Detalles de algunos errores:");
                foreach (string error in errors)
                    report.AppendLine(error);
            }

            TaskDialog.Show("Rejilla modular", report.ToString());
        }

        /// <summary>
        /// Convierte milímetros a unidades internas y devuelve 0 más las
        /// posiciones acumuladas de cada módulo (n módulos producen n+1 ejes).
        /// </summary>
        private static List<double> CreateCumulativeOffsets(IList<double> spacingsMm)
        {
            List<double> offsets = new List<double> { 0.0 };
            double currentOffset = 0.0;

            foreach (double spacingMm in spacingsMm)
            {
                currentOffset += UnitUtils.ConvertToInternalUnits(spacingMm, UnitTypeId.Millimeters);
                offsets.Add(currentOffset);
            }

            return offsets;
        }

        private sealed class GridJob
        {
            internal XYZ Start { get; private set; }
            internal XYZ End { get; private set; }
            internal bool IsXDivision { get; private set; }

            internal GridJob(XYZ start, XYZ end, bool isXDivision)
            {
                Start = start;
                End = end;
                IsXDivision = isXDivision;
            }
        }
    }
}
