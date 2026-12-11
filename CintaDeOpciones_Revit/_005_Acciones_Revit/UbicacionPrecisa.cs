using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>Qué punto de cada elemento se usa como referencia para mover o rotar.</summary>
    internal enum PuntoReferencia
    {
        Ubicacion = 0,   // punto de inserción, o inicio del eje si el elemento tiene curva
        PuntoMedio = 1,  // punto de inserción, o punto medio del eje
        CentroCaja = 2   // centro de la caja de límites
    }

    /// <summary>Lo que el panel necesita saber de la selección actual, en unidades del proyecto.</summary>
    internal sealed class EstadoUbicacion
    {
        internal int Cantidad { get; set; }
        internal string Descripcion { get; set; }
        internal string Unidad { get; set; }

        /// <summary>Punto de referencia del primer elemento (X, Y, Z), o null.</summary>
        internal double[] Referencia { get; set; }

        /// <summary>Extremos del eje recto del primer elemento, o null si no tiene.</summary>
        internal double[] Inicio { get; set; }
        internal double[] Fin { get; set; }
    }

    /// <summary>
    /// Manipulación precisa de ubicaciones sobre la selección actual de Revit:
    /// mover por desplazamiento o a una coordenada, fijar extremos de ejes rectos
    /// (tuberías, conductos, vigas, muros...) y rotar. Los valores entran y salen en
    /// milímetros, respecto del origen interno (el mismo origen que usa el WPF 0).
    /// Debe llamarse en contexto de la API (desde RequestHandler).
    /// </summary>
    internal static class UbicacionPrecisa
    {
        internal static EstadoUbicacion LeerSeleccion(UIApplication uiApplication, PuntoReferencia referencia)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            List<Element> elementos = Seleccion(uiApplication);
            ForgeTypeId unidad = UnidadLongitud(document);

            EstadoUbicacion estado = new EstadoUbicacion
            {
                Cantidad = elementos.Count,
                Unidad = "mm"
            };

            if (elementos.Count == 0)
            {
                estado.Descripcion = "No hay elementos seleccionados en Revit.";
                return estado;
            }

            Element primero = elementos[0];
            estado.Descripcion = elementos.Count == 1
                ? primero.Name + "  [" + primero.Id.IntegerValue + "]"
                : elementos.Count + " elementos seleccionados (la referencia es la del primero: " + primero.Name + ").";

            XYZ punto = PuntoDe(primero, referencia);
            if (punto != null)
                estado.Referencia = AProyecto(punto, unidad);

            Line eje = EjeRecto(primero);
            if (eje != null)
            {
                estado.Inicio = AProyecto(eje.GetEndPoint(0), unidad);
                estado.Fin = AProyecto(eje.GetEndPoint(1), unidad);
            }

            return estado;
        }

        /// <summary>Mueve toda la selección un desplazamiento fijo.</summary>
        internal static string MoverPorDelta(UIApplication uiApplication, double dx, double dy, double dz)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            List<Element> elementos = Seleccion(uiApplication);
            if (elementos.Count == 0)
                return "No hay elementos seleccionados.";

            ForgeTypeId unidad = UnidadLongitud(document);
            XYZ vector = new XYZ(
                UnitUtils.ConvertToInternalUnits(dx, unidad),
                UnitUtils.ConvertToInternalUnits(dy, unidad),
                UnitUtils.ConvertToInternalUnits(dz, unidad));

            if (vector.IsZeroLength())
                return "El desplazamiento es cero.";

            Mover(document, elementos, vector, "Mover por desplazamiento");
            return elementos.Count + " elementos movidos.";
        }

        /// <summary>
        /// Mueve la selección en bloque para que el punto de referencia del primer elemento
        /// quede en la coordenada indicada. Un valor null deja ese eje como está.
        /// </summary>
        internal static string MoverACoordenada(
            UIApplication uiApplication, PuntoReferencia referencia, double? x, double? y, double? z)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            List<Element> elementos = Seleccion(uiApplication);
            if (elementos.Count == 0)
                return "No hay elementos seleccionados.";

            XYZ actual = PuntoDe(elementos[0], referencia);
            if (actual == null)
                return "El primer elemento no tiene ese punto de referencia.";

            ForgeTypeId unidad = UnidadLongitud(document);
            XYZ destino = new XYZ(
                x.HasValue ? UnitUtils.ConvertToInternalUnits(x.Value, unidad) : actual.X,
                y.HasValue ? UnitUtils.ConvertToInternalUnits(y.Value, unidad) : actual.Y,
                z.HasValue ? UnitUtils.ConvertToInternalUnits(z.Value, unidad) : actual.Z);

            XYZ vector = destino - actual;
            if (vector.IsZeroLength())
                return "Ya está en esa coordenada.";

            Mover(document, elementos, vector, "Mover a coordenada");
            return elementos.Count + " elementos movidos a la coordenada.";
        }

        /// <summary>
        /// Fija los extremos del eje recto de un único elemento (tubería, conducto, viga, muro...).
        /// Un valor null deja esa coordenada como está.
        /// </summary>
        internal static string FijarExtremos(UIApplication uiApplication, double?[] inicio, double?[] fin)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            List<Element> elementos = Seleccion(uiApplication);
            if (elementos.Count != 1)
                return "Seleccioná un solo elemento para fijar sus extremos.";

            Element elemento = elementos[0];
            LocationCurve ubicacion = elemento.Location as LocationCurve;
            Line eje = EjeRecto(elemento);
            if (ubicacion == null || eje == null)
                return "El elemento no tiene un eje recto (por ejemplo, es un arco o una familia de punto).";

            ForgeTypeId unidad = UnidadLongitud(document);
            XYZ p0 = Combinar(eje.GetEndPoint(0), inicio, unidad);
            XYZ p1 = Combinar(eje.GetEndPoint(1), fin, unidad);

            if (p0.DistanceTo(p1) < document.Application.ShortCurveTolerance)
                return "Los extremos quedan demasiado cerca.";

            using (Transaction transaccion = new Transaction(document, "Fijar extremos"))
            {
                transaccion.Start();
                ubicacion.Curve = Line.CreateBound(p0, p1);
                transaccion.Commit();
            }

            return "Extremos aplicados.";
        }

        /// <summary>Rota cada elemento alrededor de un eje vertical que pasa por su propio punto de referencia.</summary>
        internal static string Rotar(UIApplication uiApplication, PuntoReferencia referencia, double grados)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            List<Element> elementos = Seleccion(uiApplication);
            if (elementos.Count == 0)
                return "No hay elementos seleccionados.";
            if (Math.Abs(grados) < 1e-9)
                return "El ángulo es cero.";

            double radianes = grados * Math.PI / 180.0;
            int rotados = 0;
            List<string> fallidos = new List<string>();

            using (Transaction transaccion = new Transaction(document, "Rotar elementos"))
            {
                transaccion.Start();
                foreach (Element elemento in elementos)
                {
                    XYZ centro = PuntoDe(elemento, referencia);
                    if (centro == null || elemento.Pinned)
                    {
                        fallidos.Add(elemento.Name + (elemento.Pinned ? " (fijado)" : ""));
                        continue;
                    }

                    try
                    {
                        Line eje = Line.CreateBound(centro, centro + XYZ.BasisZ);
                        ElementTransformUtils.RotateElement(document, elemento.Id, eje, radianes);
                        rotados++;
                    }
                    catch (Exception)
                    {
                        fallidos.Add(elemento.Name);
                    }
                }
                transaccion.Commit();
            }

            return rotados + " elementos rotados."
                + (fallidos.Count > 0 ? " No se pudieron rotar: " + String.Join(", ", fallidos.Take(5)) + (fallidos.Count > 5 ? "..." : "") : "");
        }

        // ----- Utilidades -----

        private static void Mover(Document document, List<Element> elementos, XYZ vector, string nombre)
        {
            List<Element> fijados = elementos.Where(e => e.Pinned).ToList();
            if (fijados.Count > 0)
                throw new InvalidOperationException(
                    "Hay elementos fijados (pin). Desfijalos antes de moverlos: "
                    + String.Join(", ", fijados.Take(5).Select(e => e.Name)));

            using (Transaction transaccion = new Transaction(document, nombre))
            {
                transaccion.Start();
                ElementTransformUtils.MoveElements(document, elementos.Select(e => e.Id).ToList(), vector);
                transaccion.Commit();
            }
        }

        private static List<Element> Seleccion(UIApplication uiApplication)
        {
            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            return uiDocument.Selection.GetElementIds()
                .Select(id => uiDocument.Document.GetElement(id))
                .Where(e => e != null)
                .ToList();
        }

        private static XYZ PuntoDe(Element elemento, PuntoReferencia referencia)
        {
            if (referencia == PuntoReferencia.CentroCaja)
            {
                BoundingBoxXYZ caja = elemento.get_BoundingBox(null);
                return caja == null ? null : (caja.Transform.OfPoint(caja.Min) + caja.Transform.OfPoint(caja.Max)) / 2;
            }

            LocationPoint punto = elemento.Location as LocationPoint;
            if (punto != null)
                return punto.Point;

            LocationCurve curva = elemento.Location as LocationCurve;
            if (curva != null && curva.Curve != null && curva.Curve.IsBound)
                return referencia == PuntoReferencia.PuntoMedio ? curva.Curve.Evaluate(0.5, true) : curva.Curve.GetEndPoint(0);

            return null;
        }

        private static Line EjeRecto(Element elemento)
        {
            LocationCurve curva = elemento.Location as LocationCurve;
            return curva != null ? curva.Curve as Line : null;
        }

        private static XYZ Combinar(XYZ actual, double?[] nuevo, ForgeTypeId unidad)
        {
            Func<int, double, double> valor = (i, porDefecto) =>
                nuevo != null && nuevo.Length > i && nuevo[i].HasValue
                    ? UnitUtils.ConvertToInternalUnits(nuevo[i].Value, unidad)
                    : porDefecto;
            return new XYZ(valor(0, actual.X), valor(1, actual.Y), valor(2, actual.Z));
        }

        private static double[] AProyecto(XYZ p, ForgeTypeId unidad)
        {
            return new[]
            {
                UnitUtils.ConvertFromInternalUnits(p.X, unidad),
                UnitUtils.ConvertFromInternalUnits(p.Y, unidad),
                UnitUtils.ConvertFromInternalUnits(p.Z, unidad)
            };
        }

        /// <summary>El panel 5 trabaja siempre en milímetros, sin importar las unidades del proyecto.</summary>
        private static ForgeTypeId UnidadLongitud(Document document)
        {
            return UnitTypeId.Millimeters;
        }
    }
}
