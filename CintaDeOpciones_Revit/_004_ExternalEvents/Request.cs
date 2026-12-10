using System;
using System.Collections.Generic;

namespace CintaDeOpciones_Revit._004_ExternalEvents
{
    /// <summary>Acciones que los paneles WPF pueden solicitar a Revit.</summary>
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
        CrearRejillaModular = 10,
        CrearSistemaEstructural = 11,
        CargarConfiguracionSistemaEstructural = 12
    }

    /// <summary>
    /// Paquete inmutable que transporta una acción y, cuando hace falta, sus datos.
    /// Las entradas de nivel se copian en WPF y se resuelven como objetos Revit en Execute.
    /// </summary>
    internal sealed class PendingRequest
    {
        internal RequestId Id { get; private set; }
        internal double SeparacionXmm { get; private set; }
        internal int ModulosX { get; private set; }
        internal double SeparacionYmm { get; private set; }
        internal int ModulosY { get; private set; }
        internal string NivelInferior { get; private set; }
        internal string NivelSuperior { get; private set; }
        internal string TipoColumnaUniqueId { get; private set; }
        internal string TipoVigaUniqueId { get; private set; }
        internal Action<ConfiguracionSistemaEstructural> CallbackConfiguracion { get; private set; }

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

        internal PendingRequest(
            string nivelInferior,
            string nivelSuperior,
            string tipoColumnaUniqueId,
            string tipoVigaUniqueId)
        {
            Id = RequestId.CrearSistemaEstructural;
            NivelInferior = nivelInferior;
            NivelSuperior = nivelSuperior;
            TipoColumnaUniqueId = tipoColumnaUniqueId;
            TipoVigaUniqueId = tipoVigaUniqueId;
        }

        internal PendingRequest(Action<ConfiguracionSistemaEstructural> callbackConfiguracion)
        {
            if (callbackConfiguracion == null)
                throw new ArgumentNullException("callbackConfiguracion");

            Id = RequestId.CargarConfiguracionSistemaEstructural;
            CallbackConfiguracion = callbackConfiguracion;
        }
    }
}
