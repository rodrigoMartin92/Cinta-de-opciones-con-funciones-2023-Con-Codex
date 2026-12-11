using Autodesk.Revit.UI;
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
        CargarConfiguracionSistemaEstructural = 12,
        EjecutarAccion = 13
    }

    /// <summary>
    /// Paquete inmutable que transporta una acción y, cuando hace falta, sus datos.
    /// Las alturas se copian como datos y se convierten en cotas dentro de Revit.
    /// </summary>
    internal sealed class PendingRequest
    {
        internal RequestId Id { get; private set; }
        internal IList<double> SeparacionesXmm { get; private set; }
        internal IList<double> SeparacionesYmm { get; private set; }
        internal IList<double> AlturasPisosMm { get; private set; }
        internal string TipoColumnaUniqueId { get; private set; }
        internal string TipoVigaUniqueId { get; private set; }
        internal string TipoSueloUniqueId { get; private set; }
        internal string TipoCimientoUniqueId { get; private set; }
        internal string TipoMuroUniqueId { get; private set; }
        internal double DescensoCimientoMm { get; private set; }
        internal string NivelBaseUniqueId { get; private set; }
        internal bool CrearCimientos { get; private set; }
        internal bool CrearSueloNivelBase { get; private set; }
        internal bool UsarContorno { get; private set; }
        internal Action<ConfiguracionSistemaEstructural> CallbackConfiguracion { get; private set; }
        internal Action<UIApplication> Accion { get; private set; }

        internal PendingRequest(RequestId id)
        {
            Id = id;
        }

        internal PendingRequest(IList<double> separacionesXmm, IList<double> separacionesYmm)
        {
            if (separacionesXmm == null)
                throw new ArgumentNullException("separacionesXmm");
            if (separacionesYmm == null)
                throw new ArgumentNullException("separacionesYmm");

            Id = RequestId.CrearRejillaModular;
            // Copia las listas para que la UI no pueda modificarlas después
            // de haber encolado la solicitud.
            SeparacionesXmm = new List<double>(separacionesXmm);
            SeparacionesYmm = new List<double>(separacionesYmm);
        }

        internal PendingRequest(
            IList<double> alturasPisosMm,
            string tipoColumnaUniqueId,
            string tipoVigaUniqueId,
            string tipoSueloUniqueId,
            string tipoCimientoUniqueId,
            string tipoMuroUniqueId,
            double descensoCimientoMm,
            string nivelBaseUniqueId,
            bool crearCimientos,
            bool crearSueloNivelBase,
            bool usarContorno)
        {
            if (alturasPisosMm == null)
                throw new ArgumentNullException("alturasPisosMm");

            Id = RequestId.CrearSistemaEstructural;
            // Cada entrada describe la altura de un piso, en el orden solicitado.
            AlturasPisosMm = new List<double>(alturasPisosMm);
            TipoColumnaUniqueId = tipoColumnaUniqueId;
            TipoVigaUniqueId = tipoVigaUniqueId;
            TipoSueloUniqueId = tipoSueloUniqueId;
            TipoCimientoUniqueId = tipoCimientoUniqueId;
            TipoMuroUniqueId = tipoMuroUniqueId;
            DescensoCimientoMm = descensoCimientoMm;
            NivelBaseUniqueId = nivelBaseUniqueId;
            CrearCimientos = crearCimientos;
            CrearSueloNivelBase = crearSueloNivelBase;
            UsarContorno = usarContorno;
        }

        internal PendingRequest(Action<ConfiguracionSistemaEstructural> callbackConfiguracion)
        {
            if (callbackConfiguracion == null)
                throw new ArgumentNullException("callbackConfiguracion");

            Id = RequestId.CargarConfiguracionSistemaEstructural;
            CallbackConfiguracion = callbackConfiguracion;
        }

        /// <summary>
        /// Solicitud genérica: ejecuta el código indicado dentro del contexto de Revit.
        /// La usa el Panel 2 (selección avanzada) para leer el modelo y seleccionar.
        /// </summary>
        internal PendingRequest(RequestId id, Action<UIApplication> accion)
        {
            if (id != RequestId.EjecutarAccion)
                throw new ArgumentException("Este constructor solo admite RequestId.EjecutarAccion.", "id");
            if (accion == null)
                throw new ArgumentNullException("accion");

            Id = id;
            Accion = accion;
        }
    }
}
