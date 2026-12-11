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

            List<string> problemas = Mover(document, elementos, vector, "Mover por desplazamiento");
            return Resumen(elementos.Count - problemas.Count, "movidos", problemas, "No se pudieron mover como pediste");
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

            List<string> problemas = Mover(document, elementos, vector, "Mover a coordenada");
            return Resumen(elementos.Count - problemas.Count, "movidos a la coordenada", problemas, "No se pudieron mover como pediste");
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

            if (elemento.Pinned)
                throw new InvalidOperationException(elemento.Name + " está fijado (pin). Desfijalo antes de cambiar sus extremos.");
            if (elemento is Wall && Math.Abs(p0.Z - p1.Z) > 1e-6)
                throw new InvalidOperationException(
                    elemento.Name + ": el eje de un muro tiene que ser horizontal. Usá la misma Z en el inicio y el fin (la altura del muro se cambia con sus restricciones).");

            using (Transaction transaccion = new Transaction(document, "Fijar extremos"))
            {
                transaccion.Start();
                ubicacion.Curve = Line.CreateBound(p0, p1);
                document.Regenerate();

                // Revit puede ajustar los extremos (uniones, restricciones): se comprueba el resultado.
                Line resultado = EjeRecto(elemento);
                if (resultado == null
                    || !resultado.GetEndPoint(0).IsAlmostEqualTo(p0, Tolerancia)
                    || !resultado.GetEndPoint(1).IsAlmostEqualTo(p1, Tolerancia))
                {
                    transaccion.Commit();
                    string problema = elemento.Name + ": Revit ajustó los extremos (por uniones o restricciones del elemento). Quedaron en "
                        + Texto(resultado != null ? resultado.GetEndPoint(0) : null) + " → " + Texto(resultado != null ? resultado.GetEndPoint(1) : null) + ".";
                    AvisosRevit.Mostrar("Fijar extremos", "Los extremos no quedaron exactamente donde pediste", problema);
                    return problema;
                }
                transaccion.Commit();
            }

            return "Extremos aplicados.";
        }

        /// <summary>
        /// Rota cada elemento alrededor de un eje que pasa por su propio punto de referencia.
        /// Plano XY = eje vertical (lo de siempre). YZ y XZ inclinan el elemento: solo funciona
        /// con elementos que admiten inclinarse; los demás se informan y quedan como estaban.
        /// </summary>
        internal static string Rotar(UIApplication uiApplication, PuntoReferencia referencia, double grados, PlanoRotacion plano)
        {
            Document document = uiApplication.ActiveUIDocument.Document;
            List<Element> elementos = Seleccion(uiApplication);
            if (elementos.Count == 0)
                return "No hay elementos seleccionados.";
            if (Math.Abs(grados) < 1e-9)
                return "El ángulo es cero.";

            double radianes = grados * Math.PI / 180.0;
            XYZ direccionEje = PlanosRotacion.Eje(plano);
            int rotados = 0;
            List<string> fallidos = new List<string>();

            using (Transaction transaccion = new Transaction(document, "Rotar elementos (" + plano + ")"))
            {
                transaccion.Start();
                foreach (Element elemento in elementos)
                {
                    XYZ centro = PuntoDe(elemento, referencia);
                    if (centro == null || elemento.Pinned)
                    {
                        fallidos.Add(elemento.Name + (elemento.Pinned ? " (fijado)" : " (sin punto de referencia)"));
                        continue;
                    }

                    string motivo;
                    if (plano == PlanoRotacion.XY)
                        motivo = RotarHorizontal(document, elemento, centro, radianes);
                    else
                        motivo = Inclinar(document, elemento, centro, direccionEje, radianes);

                    if (motivo == null)
                        rotados++;
                    else
                        fallidos.Add(elemento.Name + " (" + motivo + ")");
                }
                transaccion.Commit();
            }

            return Resumen(rotados, "rotados en el plano " + plano, fallidos, "No se pudieron rotar en el plano " + plano);
        }

        /// <summary>Giro alrededor del eje vertical. Devuelve null si salió bien, o el motivo del fallo.</summary>
        private static string RotarHorizontal(Document document, Element elemento, XYZ centro, double radianes)
        {
            try
            {
                Line eje = Line.CreateBound(centro, centro + XYZ.BasisZ);
                ElementTransformUtils.RotateElement(document, elemento.Id, eje, radianes);
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        /// <summary>
        /// Giro alrededor de un eje horizontal (X o Y). Cada elemento se prueba en una
        /// subtransacción: si Revit no lo admite, se deshace solo ese elemento.
        /// Devuelve null si salió bien, o el motivo del fallo.
        /// </summary>
        private static string Inclinar(Document document, Element elemento, XYZ centro, XYZ direccionEje, double radianes)
        {
            if (elemento is Wall)
                return "los muros no se pueden inclinar";
            if (elemento is Floor || elemento is RoofBase || elemento is CeilingAndFloor)
                return "los elementos por boceto no se pueden inclinar así";

            Transform giro = Transform.CreateRotationAtPoint(direccionEje, radianes, centro);

            using (SubTransaction sub = new SubTransaction(document))
            {
                sub.Start();
                try
                {
                    LocationCurve curva = elemento.Location as LocationCurve;
                    FamilyInstance instancia = elemento as FamilyInstance;

                    if (curva != null && curva.Curve != null)
                    {
                        // Elementos con eje (tuberías, conductos, vigas...): se gira el eje.
                        curva.Curve = curva.Curve.CreateTransformed(giro);
                    }
                    else
                    {
                        XYZ ejeZAntes = instancia != null ? instancia.GetTransform().BasisZ : null;
                        ElementTransformUtils.RotateElement(document, elemento.Id, Line.CreateBound(centro, centro + direccionEje), radianes);
                        document.Regenerate();

                        // Revit a veces ignora la inclinación sin avisar: se comprueba en las familias.
                        if (instancia != null && !instancia.GetTransform().BasisZ.IsAlmostEqualTo(giro.OfVector(ejeZAntes), 1e-4))
                        {
                            sub.RollBack();
                            return "esta familia no admite inclinarse";
                        }
                    }

                    document.Regenerate();
                    sub.Commit();
                    return null;
                }
                catch (Exception ex)
                {
                    if (sub.HasStarted())
                        sub.RollBack();
                    return ex.Message;
                }
            }
        }

        // ----- Utilidades -----

        // 0,5 mm: diferencia aceptada al comprobar si Revit hizo lo que se pidió.
        private const double Tolerancia = 0.5 / 304.8;

        /// <summary>
        /// Mueve los elementos y devuelve los que Revit no movió como se pidió (con el motivo).
        /// Por ejemplo, una puerta no sube en Z porque depende de su muro, y un elemento
        /// alojado puede quedar restringido a su anfitrión.
        /// </summary>
        private static List<string> Mover(Document document, List<Element> elementos, XYZ vector, string nombre)
        {
            List<Element> fijados = elementos.Where(e => e.Pinned).ToList();
            if (fijados.Count > 0)
                throw new InvalidOperationException(
                    "Hay elementos fijados (pin). Desfijalos antes de moverlos: "
                    + String.Join(", ", fijados.Take(5).Select(e => e.Name)));

            Dictionary<ElementId, XYZ> antes = new Dictionary<ElementId, XYZ>();
            foreach (Element elemento in elementos)
                antes[elemento.Id] = PuntoDe(elemento, PuntoReferencia.Ubicacion) ?? PuntoDe(elemento, PuntoReferencia.CentroCaja);

            List<string> problemas = new List<string>();
            using (Transaction transaccion = new Transaction(document, nombre))
            {
                transaccion.Start();
                ElementTransformUtils.MoveElements(document, elementos.Select(e => e.Id).ToList(), vector);
                document.Regenerate();

                foreach (Element elemento in elementos)
                {
                    XYZ inicial = antes[elemento.Id];
                    XYZ final = PuntoDe(elemento, PuntoReferencia.Ubicacion) ?? PuntoDe(elemento, PuntoReferencia.CentroCaja);
                    if (inicial == null || final == null)
                        continue;

                    XYZ real = final - inicial;
                    if (!real.IsAlmostEqualTo(vector, Tolerancia))
                        problemas.Add(elemento.Name + " [" + elemento.Id.IntegerValue + "]: " + DescribirDiferencia(vector, real) + MotivoProbable(elemento));
                }
                transaccion.Commit();
            }
            return problemas;
        }

        /// <summary>Dice en qué ejes el elemento no se movió como se pidió.</summary>
        private static string DescribirDiferencia(XYZ pedido, XYZ real)
        {
            string[] ejes = { "X", "Y", "Z" };
            List<string> partes = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                if (Math.Abs(pedido[i] - real[i]) > Tolerancia)
                    partes.Add("en " + ejes[i] + " se pidió " + Texto(pedido[i]) + " mm y se movió " + Texto(real[i]) + " mm");
            }
            return "no se puede mover en esa dirección (" + String.Join("; ", partes) + ").";
        }

        private static string MotivoProbable(Element elemento)
        {
            FamilyInstance instancia = elemento as FamilyInstance;
            if (instancia != null && instancia.Host != null)
                return " Está alojado en " + instancia.Host.Name + " y solo se mueve sobre su anfitrión.";
            if (elemento is Wall)
                return " Un muro depende de sus restricciones de nivel para la altura.";
            return "";
        }

        /// <summary>Arma el mensaje del panel y, si hubo problemas, los muestra en un cartel de Revit.</summary>
        private static string Resumen(int hechos, string verbo, List<string> problemas, string tituloProblemas)
        {
            string mensaje = hechos + " elementos " + verbo + ".";
            if (problemas.Count == 0)
                return mensaje;

            AvisosRevit.Mostrar("Ubicación precisa", tituloProblemas + " (" + problemas.Count + ")", problemas);
            return mensaje + " " + problemas.Count + " con problemas (detalle en el cartel).";
        }

        private static string Texto(double pies)
        {
            return UnitUtils.ConvertFromInternalUnits(pies, UnitTypeId.Millimeters).ToString("0.#", CultureInfo.InvariantCulture);
        }

        private static string Texto(XYZ p)
        {
            return p == null ? "?" : "(" + Texto(p.X) + ", " + Texto(p.Y) + ", " + Texto(p.Z) + ")";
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
