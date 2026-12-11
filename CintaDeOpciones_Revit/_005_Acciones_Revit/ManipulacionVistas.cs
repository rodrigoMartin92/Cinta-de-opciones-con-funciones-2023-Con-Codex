using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Plano en el que se gira (el eje de giro es perpendicular a ese plano).</summary>
    internal enum PlanoRotacion
    {
        XY = 0,  // eje Z (giro horizontal)
        YZ = 1,  // eje X
        XZ = 2   // eje Y
    }

    internal static class PlanosRotacion
    {
        /// <summary>Eje de giro de cada plano. Ángulo positivo = antihorario mirando desde la punta del eje.</summary>
        internal static XYZ Eje(PlanoRotacion plano)
        {
            switch (plano)
            {
                case PlanoRotacion.YZ: return XYZ.BasisX;
                case PlanoRotacion.XZ: return XYZ.BasisY;
                default: return XYZ.BasisZ;
            }
        }
    }

    /// <summary>
    /// Mueve y rota vistas existentes. Qué se mueve depende del tipo de vista:
    /// plantas = región de recorte (y rango de vista en Z); cortes = línea de corte;
    /// alzados = marcador de alzado; 3D = caja de sección o cámara.
    /// Valores en mm y grados. Debe llamarse en contexto de la API (desde RequestHandler).
    /// </summary>
    internal static class ManipulacionVistas
    {
        private enum ClaseVista { Planta, Corte, Alzado, Vista3D, NoAdmite }

        // ----- Recarga automática del panel -----

        /// <summary>
        /// True si el cambio del modelo crea o modifica una vista, su línea de corte,
        /// su región de recorte o un marcador de alzado. Los borrados se devuelven aparte
        /// porque ya no se puede saber qué eran.
        /// </summary>
        internal static bool CambioAfectaVistas(DocumentChangedEventArgs e, out List<int> borrados)
        {
            borrados = e.GetDeletedElementIds().Select(id => id.IntegerValue).ToList();
            Document document = e.GetDocument();

            foreach (ElementId id in e.GetAddedElementIds().Concat(e.GetModifiedElementIds()))
            {
                Element elemento = document.GetElement(id);
                if (elemento == null)
                    continue;
                if (elemento is View || elemento is ElevationMarker)
                    return true;

                Category categoria = elemento.Category;
                if (categoria != null
                    && (categoria.Id.IntegerValue == (int)BuiltInCategory.OST_Viewers
                        || categoria.Id.IntegerValue == (int)BuiltInCategory.OST_CropBoundary
                        || categoria.Id.IntegerValue == (int)BuiltInCategory.OST_SectionBox))
                    return true;
            }
            return false;
        }

        // ----- Texto de ayuda para el panel -----

        internal static string Describir(View vista)
        {
            switch (Clasificar(vista))
            {
                case ClaseVista.Planta:
                    return "Planta. Mover X/Y desplaza la región de recorte. Mover Z sube o baja el rango de vista (todos sus planos). "
                        + "Rotar XY gira la región de recorte sobre su centro. Una planta no se puede inclinar (YZ y XZ no aplican).";
                case ClaseVista.Corte:
                    return "Corte o detalle. Mover X/Y mueve la línea de corte. Mover Z sube o baja la región de recorte. "
                        + "Rotar XY gira la línea de corte sobre su centro. Un corte existente no se puede inclinar (YZ y XZ no aplican).";
                case ClaseVista.Alzado:
                    return "Alzado. Mover X/Y mueve el marcador de alzado (con todas sus vistas). Mover Z sube o baja la región de recorte. "
                        + "Rotar XY gira el marcador entero. Un alzado no se puede inclinar (YZ y XZ no aplican).";
                case ClaseVista.Vista3D:
                    View3D vista3D = (View3D)vista;
                    if (vista3D.IsLocked)
                        return "Vista 3D bloqueada: desbloqueala en Revit para poder moverla o rotarla.";
                    if (vista3D.IsSectionBoxActive)
                        return "Vista 3D con caja de sección. Mover X/Y/Z mueve la caja. Rotar gira la caja sobre su centro; "
                            + "Revit normalmente solo acepta girarla en el plano XY.";
                    return "Vista 3D sin caja de sección. Mover X/Y/Z mueve la cámara. Rotar gira la cámara sobre su propio punto: "
                        + "XY la gira a los lados, YZ y XZ la inclinan.";
                default:
                    return "Este tipo de vista (hoja, tabla, leyenda, diseño...) no se mueve ni se rota.";
            }
        }

        // ----- Mover -----

        internal static string Mover(Document document, int vistaId, double dxMm, double dyMm, double dzMm)
        {
            View vista = Obtener(document, vistaId);
            XYZ delta = new XYZ(Pies(dxMm), Pies(dyMm), Pies(dzMm));
            if (delta.IsZeroLength())
                return "El desplazamiento es cero.";

            ClaseVista clase = Clasificar(vista);
            if (clase == ClaseVista.NoAdmite)
                throw new InvalidOperationException("Este tipo de vista no se puede mover.");

            XYZ horizontal = new XYZ(delta.X, delta.Y, 0);
            bool hayHorizontal = !horizontal.IsZeroLength();
            bool hayVertical = Math.Abs(delta.Z) > 1e-9;
            List<string> hechos = new List<string>();

            using (Transaction transaccion = new Transaction(document, "Mover vista"))
            {
                transaccion.Start();
                switch (clase)
                {
                    case ClaseVista.Planta:
                        if (hayHorizontal)
                        {
                            DesplazarRecorte(vista, horizontal);
                            hechos.Add("región de recorte movida en X/Y");
                        }
                        if (hayVertical)
                        {
                            DesplazarRangoVista((ViewPlan)vista, delta.Z);
                            hechos.Add("rango de vista desplazado en Z");
                        }
                        break;

                    case ClaseVista.Corte:
                    case ClaseVista.Alzado:
                        if (hayHorizontal)
                        {
                            Element marcador = clase == ClaseVista.Corte ? LineaDeCorte(document, vista) : MarcadorDeAlzado(document, vista);
                            ElementTransformUtils.MoveElement(document, marcador.Id, horizontal);
                            hechos.Add(clase == ClaseVista.Corte ? "línea de corte movida en X/Y" : "marcador de alzado movido en X/Y");
                        }
                        if (hayVertical)
                        {
                            DesplazarRecorte(vista, new XYZ(0, 0, delta.Z));
                            hechos.Add("región de recorte movida en Z");
                        }
                        break;

                    case ClaseVista.Vista3D:
                        View3D vista3D = (View3D)vista;
                        ComprobarNoBloqueada(vista3D);
                        if (vista3D.IsSectionBoxActive)
                        {
                            BoundingBoxXYZ caja = vista3D.GetSectionBox();
                            Transform transformacion = caja.Transform;
                            transformacion.Origin = transformacion.Origin + delta;
                            caja.Transform = transformacion;
                            vista3D.SetSectionBox(caja);
                            hechos.Add("caja de sección movida");
                        }
                        else
                        {
                            ViewOrientation3D orientacion = vista3D.GetOrientation();
                            vista3D.SetOrientation(new ViewOrientation3D(
                                orientacion.EyePosition + delta, orientacion.UpDirection, orientacion.ForwardDirection));
                            hechos.Add("cámara movida");
                        }
                        break;
                }
                transaccion.Commit();
            }

            return Capitalizar(String.Join(", ", hechos)) + "." + AvisoRecorte(vista, clase);
        }

        // ----- Rotar -----

        internal static string Rotar(Document document, int vistaId, PlanoRotacion plano, double grados)
        {
            View vista = Obtener(document, vistaId);
            if (Math.Abs(grados) < 1e-9)
                return "El ángulo es cero.";

            ClaseVista clase = Clasificar(vista);
            if (clase == ClaseVista.NoAdmite)
                throw new InvalidOperationException("Este tipo de vista no se puede rotar.");
            if (plano != PlanoRotacion.XY && clase != ClaseVista.Vista3D)
                throw new InvalidOperationException(
                    "Revit no permite inclinar plantas, cortes ni alzados existentes: solo se giran en el plano XY.");

            double radianes = grados * Math.PI / 180.0;
            XYZ eje = PlanosRotacion.Eje(plano);
            string hecho;

            using (Transaction transaccion = new Transaction(document, "Rotar vista"))
            {
                transaccion.Start();
                switch (clase)
                {
                    case ClaseVista.Planta:
                    {
                        Element recorte = RegionDeRecorte(document, vista);
                        XYZ centro = CentroRecorte(vista, false);
                        ElementTransformUtils.RotateElement(document, recorte.Id, Line.CreateBound(centro, centro + XYZ.BasisZ), radianes);
                        hecho = "Región de recorte girada " + grados + "° sobre su centro.";
                        break;
                    }
                    case ClaseVista.Corte:
                    {
                        Element linea = LineaDeCorte(document, vista);
                        XYZ centro = CentroRecorte(vista, true);
                        ElementTransformUtils.RotateElement(document, linea.Id, Line.CreateBound(centro, centro + XYZ.BasisZ), radianes);
                        hecho = "Línea de corte girada " + grados + "° sobre su centro.";
                        break;
                    }
                    case ClaseVista.Alzado:
                    {
                        Element marcador = MarcadorDeAlzado(document, vista);
                        XYZ centro = CentroDeElemento(document, marcador);
                        ElementTransformUtils.RotateElement(document, marcador.Id, Line.CreateBound(centro, centro + XYZ.BasisZ), radianes);
                        hecho = "Marcador de alzado girado " + grados + "° (gira con todas sus vistas).";
                        break;
                    }
                    default:
                    {
                        View3D vista3D = (View3D)vista;
                        ComprobarNoBloqueada(vista3D);
                        if (vista3D.IsSectionBoxActive)
                        {
                            BoundingBoxXYZ caja = vista3D.GetSectionBox();
                            Transform actual = caja.Transform;
                            XYZ centro = actual.OfPoint((caja.Min + caja.Max) / 2);
                            Transform giro = Transform.CreateRotationAtPoint(eje, radianes, centro);
                            XYZ ejeZEsperado = giro.OfVector(actual.BasisZ);
                            caja.Transform = giro.Multiply(actual);
                            vista3D.SetSectionBox(caja);
                            document.Regenerate();

                            // Revit puede ignorar la inclinación de la caja sin avisar: se verifica.
                            XYZ ejeZReal = vista3D.GetSectionBox().Transform.BasisZ;
                            if (!ejeZReal.IsAlmostEqualTo(ejeZEsperado, 1e-4))
                                throw new InvalidOperationException(
                                    "Revit no aceptó girar la caja de sección en ese plano. Solo admite girarla en el plano XY.");
                            hecho = "Caja de sección girada " + grados + "° sobre su centro.";
                        }
                        else
                        {
                            ViewOrientation3D orientacion = vista3D.GetOrientation();
                            Transform giro = Transform.CreateRotationAtPoint(eje, radianes, orientacion.EyePosition);
                            vista3D.SetOrientation(new ViewOrientation3D(
                                orientacion.EyePosition,
                                giro.OfVector(orientacion.UpDirection),
                                giro.OfVector(orientacion.ForwardDirection)));
                            hecho = "Cámara girada " + grados + "° sobre su propio punto.";
                        }
                        break;
                    }
                }
                transaccion.Commit();
            }

            return hecho + AvisoRecorte(vista, clase);
        }

        // ----- Utilidades -----

        private static ClaseVista Clasificar(View vista)
        {
            if (vista == null || vista.IsTemplate)
                return ClaseVista.NoAdmite;
            if (vista is ViewPlan)
                return ClaseVista.Planta;
            if (vista is View3D)
                return ClaseVista.Vista3D;
            if (vista is ViewSection)
                return vista.ViewType == ViewType.Elevation ? ClaseVista.Alzado : ClaseVista.Corte;
            return ClaseVista.NoAdmite;
        }

        private static View Obtener(Document document, int vistaId)
        {
            View vista = document.GetElement(new ElementId(vistaId)) as View;
            if (vista == null)
                throw new InvalidOperationException("La vista ya no existe. Actualizá la lista.");
            return vista;
        }

        private static void ComprobarNoBloqueada(View3D vista3D)
        {
            if (vista3D.IsLocked)
                throw new InvalidOperationException("La vista 3D está bloqueada. Desbloqueala en Revit para moverla o rotarla.");
        }

        private static void ComprobarSinCuadroDeReferencia(View vista)
        {
            Parameter cuadro = vista.get_Parameter(BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);
            if (cuadro != null && cuadro.AsElementId() != ElementId.InvalidElementId)
                throw new InvalidOperationException(
                    "La región de recorte la controla un cuadro de referencia (scope box). Quitalo de la vista o mové el cuadro.");
        }

        /// <summary>Desplaza la región de recorte dentro del plano de la vista (sin tocar la profundidad).</summary>
        private static void DesplazarRecorte(View vista, XYZ deltaModelo)
        {
            ComprobarSinCuadroDeReferencia(vista);
            BoundingBoxXYZ caja = vista.CropBox;
            Transform transformacion = caja.Transform;
            XYZ local = transformacion.Inverse.OfVector(deltaModelo);
            XYZ enPlano = new XYZ(local.X, local.Y, 0);
            if (enPlano.IsZeroLength())
                throw new InvalidOperationException("Ese desplazamiento es perpendicular a la vista y no cambia su región de recorte.");

            vista.CropBox = new BoundingBoxXYZ
            {
                Transform = transformacion,
                Min = caja.Min + enPlano,
                Max = caja.Max + enPlano
            };
        }

        /// <summary>Sube o baja todos los planos del rango de vista de una planta (los "ilimitado" quedan igual).</summary>
        private static void DesplazarRangoVista(ViewPlan planta, double dz)
        {
            PlanViewRange rango = planta.GetViewRange();
            PlanViewPlane[] planos =
            {
                PlanViewPlane.TopClipPlane, PlanViewPlane.CutPlane,
                PlanViewPlane.BottomClipPlane, PlanViewPlane.ViewDepthPlane
            };

            foreach (PlanViewPlane plano in planos)
            {
                ElementId nivel = rango.GetLevelId(plano);
                if (nivel == null || nivel == ElementId.InvalidElementId || nivel == PlanViewRange.Unlimited)
                    continue;
                rango.SetOffset(plano, rango.GetOffset(plano) + dz);
            }

            planta.SetViewRange(rango);
        }

        /// <summary>Centro de la región de recorte en coordenadas del modelo. En cortes se toma sobre el plano de corte.</summary>
        private static XYZ CentroRecorte(View vista, bool sobrePlanoDeCorte)
        {
            BoundingBoxXYZ caja = vista.CropBox;
            XYZ medio = (caja.Min + caja.Max) / 2;
            if (sobrePlanoDeCorte)
                medio = new XYZ(medio.X, medio.Y, 0);
            return caja.Transform.OfPoint(medio);
        }

        private static XYZ CentroDeElemento(Document document, Element elemento)
        {
            BoundingBoxXYZ caja = elemento.get_BoundingBox(null) ?? elemento.get_BoundingBox(document.ActiveView);
            if (caja == null)
                throw new InvalidOperationException("No se pudo ubicar el marcador. Abrí una planta donde se vea y probá de nuevo.");
            return (caja.Transform.OfPoint(caja.Min) + caja.Transform.OfPoint(caja.Max)) / 2;
        }

        /// <summary>Elemento de la región de recorte de una planta (es lo que se gira con "Rotar").</summary>
        private static Element RegionDeRecorte(Document document, View vista)
        {
            ComprobarSinCuadroDeReferencia(vista);
            ElementId id = vista.GetDependentElements(new ElementCategoryFilter(BuiltInCategory.OST_CropBoundary))
                .FirstOrDefault(i => i != vista.Id);
            Element recorte = id != null ? document.GetElement(id) : null;
            if (recorte == null)
                recorte = VisorPorNombre(document, vista);
            if (recorte == null)
                throw new InvalidOperationException("No se encontró la región de recorte de la vista.");
            ComprobarNoFijado(recorte);
            return recorte;
        }

        /// <summary>Línea de corte (o contorno de llamada) que define un corte o detalle.</summary>
        private static Element LineaDeCorte(Document document, View vista)
        {
            ElementId id = vista.GetDependentElements(new ElementCategoryFilter(BuiltInCategory.OST_Viewers))
                .FirstOrDefault(i => i != vista.Id);
            Element linea = id != null ? document.GetElement(id) : null;
            if (linea == null)
                linea = VisorPorNombre(document, vista);
            if (linea == null)
                throw new InvalidOperationException("No se encontró la línea de corte de la vista.");
            ComprobarNoFijado(linea);
            return linea;
        }

        /// <summary>Respaldo: los visores tienen el mismo nombre que su vista. Si hay varios, el de Id más cercano.</summary>
        private static Element VisorPorNombre(Document document, View vista)
        {
            int idVista = vista.Id.IntegerValue;
            return new FilteredElementCollector(document)
                .OfCategory(BuiltInCategory.OST_Viewers)
                .WhereElementIsNotElementType()
                .Where(e => e.Id != vista.Id && e.Name == vista.Name)
                .OrderBy(e => Math.Abs(e.Id.IntegerValue - idVista))
                .FirstOrDefault();
        }

        private static Element MarcadorDeAlzado(Document document, View vista)
        {
            foreach (ElevationMarker marcador in new FilteredElementCollector(document).OfClass(typeof(ElevationMarker)).Cast<ElevationMarker>())
            {
                for (int i = 0; i < marcador.MaximumViewCount; i++)
                {
                    if (marcador.GetViewId(i) == vista.Id)
                    {
                        ComprobarNoFijado(marcador);
                        return marcador;
                    }
                }
            }
            throw new InvalidOperationException("No se encontró el marcador de alzado de la vista.");
        }

        private static void ComprobarNoFijado(Element elemento)
        {
            if (elemento.Pinned)
                throw new InvalidOperationException("El marcador o la región de recorte está fijado (pin). Desfijalo y probá de nuevo.");
        }

        private static string AvisoRecorte(View vista, ClaseVista clase)
        {
            if ((clase == ClaseVista.Planta || clase == ClaseVista.Corte || clase == ClaseVista.Alzado) && !vista.CropBoxActive)
                return " Ojo: la región de recorte está desactivada; activala para ver el efecto.";
            return "";
        }

        private static double Pies(double mm)
        {
            return UnitUtils.ConvertToInternalUnits(mm, UnitTypeId.Millimeters);
        }

        private static string Capitalizar(string texto)
        {
            return String.IsNullOrEmpty(texto) ? texto : Char.ToUpper(texto[0]) + texto.Substring(1);
        }
    }
}
