using System.Collections.Generic;

namespace CintaDeOpciones_Revit._004_ExternalEvents
{
    /// <summary>Datos simples que el WPF puede mostrar sin retener objetos Revit.</summary>
    internal sealed class ConfiguracionSistemaEstructural
    {
        internal IList<OpcionTipoEstructural> TiposColumnas { get; set; }
        internal IList<OpcionTipoEstructural> TiposVigas { get; set; }
        internal IList<OpcionTipoEstructural> TiposSuelos { get; set; }
        internal IList<OpcionTipoEstructural> TiposCimientos { get; set; }
    }

    /// <summary>Identificador estable y texto visible de un FamilySymbol cargado.</summary>
    internal sealed class OpcionTipoEstructural
    {
        internal string UniqueId { get; set; }
        internal string NombreVisible { get; set; }

        public override string ToString()
        {
            return NombreVisible;
        }
    }
}
