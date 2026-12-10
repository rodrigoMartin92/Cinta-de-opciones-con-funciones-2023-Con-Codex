namespace CintaDeOpciones_Revit._004_ExternalEvents
{
    /// <summary>
    /// Identifica las acciones que los paneles WPF pueden solicitar.
    /// </summary>
    internal enum RequestId
    {
        None = 0,
        MostrarResumenDocumento = 1,
        MostrarCategoriasConInstancias = 2,
        MostrarAlmacenamientoSeleccion = 3,
        MostrarResumenCategorias = 4,
        MostrarElementosCortables = 5,
        MostrarElementosEnOrigen = 6,
        MostrarDialogoDePrueba = 7,
        AcotarColumnasAutomaticamente = 8,
        EtiquetarColumnas = 9,
        CrearRejillaModular = 10
    }

    /// <summary>
    /// Solicitud inmutable que viaja desde WPF hasta RequestHandler.
    /// Transporta valores simples; el acceso al modelo ocurre dentro de Revit.
    /// </summary>
    internal sealed class PendingRequest
    {
        internal RequestId Id { get; private set; }
        internal double SeparacionXmm { get; private set; }
        internal int ModulosX { get; private set; }
        internal double SeparacionYmm { get; private set; }
        internal int ModulosY { get; private set; }

        internal PendingRequest(RequestId id)
        {
            Id = id;
        }

        internal PendingRequest(double separacionXmm, int modulosX, double separacionYmm, int modulosY)
        {
            Id = RequestId.CrearRejillaModular;
            SeparacionXmm = separacionXmm;
            ModulosX = modulosX;
            SeparacionYmm = separacionYmm;
            ModulosY = modulosY;
        }
    }
}
