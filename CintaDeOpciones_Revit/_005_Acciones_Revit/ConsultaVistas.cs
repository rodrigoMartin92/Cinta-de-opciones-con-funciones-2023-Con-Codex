using Autodesk.Revit.DB;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Vista del modelo para la lista del panel 4.</summary>
    public sealed class VistaResumen
    {
        public int Id { get; set; }
        public string Nombre { get; set; }
        public string Tipo { get; set; }

        /// <summary>Qué hacen "Mover" y "Rotar" en este tipo de vista (texto de ayuda del panel).</summary>
        public string Manipulacion { get; set; }

        public override string ToString()
        {
            return Nombre + "   (" + Tipo + ")";
        }
    }

    /// <summary>
    /// Solo lectura: lista las vistas del documento y describe la ubicación, orientación,
    /// recorte, rango y demás datos de una vista. Longitudes en mm, respecto del origen
    /// interno. Debe llamarse en contexto de la API (desde RequestHandler).
    /// </summary>
    internal static class ConsultaVistas
    {
        internal static List<VistaResumen> ObtenerVistas(Document document)
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate
                    && v.ViewType != ViewType.Undefined
                    && v.ViewType != ViewType.Internal
                    && v.ViewType != ViewType.ProjectBrowser
                    && v.ViewType != ViewType.SystemBrowser)
                .Select(v => new VistaResumen
                {
                    Id = v.Id.IntegerValue,
                    Nombre = v.Name,
                    Tipo = NombreTipo(v.ViewType),
                    Manipulacion = ManipulacionVistas.Describir(v)
                })
                .OrderBy(v => v.Tipo, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(v => v.Nombre, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        internal static List<FilaUbicacion> Detalle(Document document, int vistaId)
        {
            List<FilaUbicacion> filas = new List<FilaUbicacion>();
            View vista = document.GetElement(new ElementId(vistaId)) as View;
            if (vista == null)
            {
                filas.Add(Texto("Error", "La vista ya no existe. Actualizá la lista."));
                return filas;
            }

            // Datos generales
            filas.Add(Texto("Nombre", vista.Name));
            filas.Add(Texto("Tipo", NombreTipo(vista.ViewType)));
            filas.Add(Texto("Id", vista.Id.IntegerValue.ToString(CultureInfo.InvariantCulture)));
            Intentar(filas, "Nivel asociado", () =>
                filas.Add(Texto("Nivel asociado", vista.GenLevel != null
                    ? vista.GenLevel.Name + " (elev. " + Mm(vista.GenLevel.Elevation) + " mm)"
                    : "—")));
            Intentar(filas, "Escala", () => filas.Add(Texto("Escala", "1:" + vista.Scale)));
            Intentar(filas, "Nivel de detalle", () => filas.Add(Texto("Nivel de detalle", vista.DetailLevel.ToString())));
            Intentar(filas, "Plantilla", () =>
            {
                Element plantilla = document.GetElement(vista.ViewTemplateId);
                filas.Add(Texto("Plantilla de vista", plantilla != null ? plantilla.Name : "Ninguna"));
            });

            AgregarPlano(document, vista, filas);

            // Orientación (las hojas, tablas y leyendas pueden no tenerla).
            Intentar(filas, "Origen", () => filas.Add(Punto("Origen", vista.Origin)));
            Intentar(filas, "Dirección de vista", () => filas.Add(Vector("Dirección de vista (ViewDirection)", vista.ViewDirection)));
            Intentar(filas, "Dirección arriba", () => filas.Add(Vector("Arriba (UpDirection)", vista.UpDirection)));
            Intentar(filas, "Dirección derecha", () => filas.Add(Vector("Derecha (RightDirection)", vista.RightDirection)));

            AgregarRecorte(vista, filas);

            ViewPlan planta = vista as ViewPlan;
            if (planta != null)
                AgregarRangoDeVista(document, planta, filas);

            ViewSection corte = vista as ViewSection;
            if (corte != null)
                AgregarProfundidadLejana(corte, filas);

            View3D vista3D = vista as View3D;
            if (vista3D != null)
                Agregar3D(vista3D, filas);

            return filas;
        }

        private static void AgregarPlano(Document document, View vista, List<FilaUbicacion> filas)
        {
            Intentar(filas, "Plano", () =>
            {
                Viewport viewport = new FilteredElementCollector(document)
                    .OfClass(typeof(Viewport))
                    .Cast<Viewport>()
                    .FirstOrDefault(v => v.ViewId == vista.Id);

                if (viewport == null)
                {
                    filas.Add(Texto("En un plano", "No"));
                    return;
                }

                ViewSheet plano = document.GetElement(viewport.SheetId) as ViewSheet;
                filas.Add(Texto("En un plano", plano != null ? plano.SheetNumber + " - " + plano.Name : "Sí"));
                // Centro de la ventana gráfica medido en el plano (coordenadas del papel).
                filas.Add(Punto("Centro en el plano (papel)", viewport.GetBoxCenter()));
            });
        }

        private static void AgregarRecorte(View vista, List<FilaUbicacion> filas)
        {
            Intentar(filas, "Recorte", () =>
            {
                filas.Add(Texto("Recortar vista (activo)", vista.CropBoxActive ? "Sí" : "No"));
                filas.Add(Texto("Región de recorte visible", vista.CropBoxVisible ? "Sí" : "No"));

                BoundingBoxXYZ caja = vista.CropBox;
                if (caja == null)
                    return;

                Transform t = caja.Transform;
                XYZ min = t.OfPoint(caja.Min);
                XYZ max = t.OfPoint(caja.Max);
                filas.Add(Punto("Recorte: mínimo (modelo)", min));
                filas.Add(Punto("Recorte: máximo (modelo)", max));
                filas.Add(Punto("Recorte: centro (modelo)", (min + max) / 2));
                filas.Add(Texto("Recorte: ancho x alto",
                    Mm(caja.Max.X - caja.Min.X) + " x " + Mm(caja.Max.Y - caja.Min.Y) + " mm"));
                filas.Add(Texto("Recorte: profundidad", Mm(caja.Max.Z - caja.Min.Z) + " mm"));
                filas.Add(Punto("Recorte: origen de su sistema", t.Origin));
            });
        }

        private static void AgregarRangoDeVista(Document document, ViewPlan planta, List<FilaUbicacion> filas)
        {
            Intentar(filas, "Rango de vista", () =>
            {
                PlanViewRange rango = planta.GetViewRange();
                AgregarPlanoDeRango(document, rango, PlanViewPlane.TopClipPlane, "Rango: superior", filas);
                AgregarPlanoDeRango(document, rango, PlanViewPlane.CutPlane, "Rango: plano de corte", filas);
                AgregarPlanoDeRango(document, rango, PlanViewPlane.BottomClipPlane, "Rango: inferior", filas);
                AgregarPlanoDeRango(document, rango, PlanViewPlane.ViewDepthPlane, "Rango: profundidad de vista", filas);
            });
        }

        private static void AgregarPlanoDeRango(Document document, PlanViewRange rango, PlanViewPlane plano, string concepto, List<FilaUbicacion> filas)
        {
            ElementId nivelId = rango.GetLevelId(plano);
            double desfase = rango.GetOffset(plano);
            Level nivel = document.GetElement(nivelId) as Level;

            string texto;
            if (nivel != null)
                texto = nivel.Name + " " + (desfase >= 0 ? "+" : "") + Mm(desfase) + " mm  (cota " + Mm(nivel.Elevation + desfase) + " mm)";
            else if (nivelId == PlanViewRange.Unlimited)
                texto = "Ilimitado";
            else
                texto = "Nivel asociado " + (desfase >= 0 ? "+" : "") + Mm(desfase) + " mm";

            filas.Add(Texto(concepto, texto));
        }

        private static void AgregarProfundidadLejana(ViewSection corte, List<FilaUbicacion> filas)
        {
            Intentar(filas, "Profundidad lejana", () =>
            {
                Parameter recorteLejano = corte.get_Parameter(BuiltInParameter.VIEWER_BOUND_FAR_CLIPPING);
                if (recorteLejano != null && recorteLejano.HasValue)
                    filas.Add(Texto("Recorte lejano", recorteLejano.AsValueString()));

                Parameter desfase = corte.get_Parameter(BuiltInParameter.VIEWER_BOUND_OFFSET_FAR);
                if (desfase != null && desfase.HasValue)
                    filas.Add(Texto("Desfase lejano", Mm(desfase.AsDouble()) + " mm"));
            });
        }

        private static void Agregar3D(View3D vista, List<FilaUbicacion> filas)
        {
            Intentar(filas, "Vista 3D", () =>
            {
                filas.Add(Texto("Perspectiva", vista.IsPerspective ? "Sí" : "No"));
                ViewOrientation3D orientacion = vista.GetOrientation();
                filas.Add(Punto("Posición del ojo", orientacion.EyePosition));
                filas.Add(Vector("Dirección hacia adelante", orientacion.ForwardDirection));
                filas.Add(Vector("Dirección arriba (3D)", orientacion.UpDirection));

                filas.Add(Texto("Caja de sección activa", vista.IsSectionBoxActive ? "Sí" : "No"));
                if (vista.IsSectionBoxActive)
                {
                    BoundingBoxXYZ caja = vista.GetSectionBox();
                    filas.Add(Punto("Caja de sección: mínimo", caja.Transform.OfPoint(caja.Min)));
                    filas.Add(Punto("Caja de sección: máximo", caja.Transform.OfPoint(caja.Max)));
                }
            });
        }

        // ----- Formato -----

        private static void Intentar(List<FilaUbicacion> filas, string concepto, Action accion)
        {
            try
            {
                accion();
            }
            catch (Exception ex)
            {
                filas.Add(Texto(concepto, "No disponible (" + ex.Message + ")"));
            }
        }

        private static string NombreTipo(ViewType tipo)
        {
            switch (tipo)
            {
                case ViewType.FloorPlan: return "Planta";
                case ViewType.CeilingPlan: return "Plano de techo";
                case ViewType.EngineeringPlan: return "Planta estructural";
                case ViewType.AreaPlan: return "Plano de áreas";
                case ViewType.Elevation: return "Alzado";
                case ViewType.Section: return "Sección";
                case ViewType.Detail: return "Detalle";
                case ViewType.ThreeD: return "3D";
                case ViewType.DrawingSheet: return "Plano (hoja)";
                case ViewType.Schedule: return "Tabla";
                case ViewType.Legend: return "Leyenda";
                case ViewType.DraftingView: return "Vista de diseño";
                case ViewType.Walkthrough: return "Recorrido";
                case ViewType.Rendering: return "Render";
                default: return tipo.ToString();
            }
        }

        private static string Mm(double pies)
        {
            return UnitUtils.ConvertFromInternalUnits(pies, UnitTypeId.Millimeters).ToString("0.###", CultureInfo.CurrentCulture);
        }

        private static FilaUbicacion Punto(string concepto, XYZ p)
        {
            return new FilaUbicacion { Concepto = concepto, X = Mm(p.X), Y = Mm(p.Y), Z = Mm(p.Z), Valor = "" };
        }

        private static FilaUbicacion Vector(string concepto, XYZ v)
        {
            Func<double, string> f = d => d.ToString("0.#####", CultureInfo.CurrentCulture);
            return new FilaUbicacion { Concepto = concepto, X = f(v.X), Y = f(v.Y), Z = f(v.Z), Valor = "(vector)" };
        }

        private static FilaUbicacion Texto(string concepto, string valor)
        {
            return new FilaUbicacion { Concepto = concepto, X = "", Y = "", Z = "", Valor = valor ?? "" };
        }
    }
}
