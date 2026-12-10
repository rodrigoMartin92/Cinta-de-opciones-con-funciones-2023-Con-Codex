namespace CintaDeOpciones_Revit._004_ExternalEvents
{
    /// <summary>
    /// Identifica las operaciones que los controles WPF pueden solicitar.
    /// El enum transporta la intención; la lógica se ejecuta en RequestHandler.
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
        EtiquetarColumnas = 9
    }
}
