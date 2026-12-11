using Autodesk.Revit.DB;
using System;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Unidades fijas de todo el complemento, sin importar cómo esté configurado el proyecto:
    /// longitudes en mm, áreas en m² y volúmenes en m³. Para otras magnitudes (ángulos,
    /// caudales, etc.) se usa la unidad del proyecto.
    /// </summary>
    internal static class UnidadesAddin
    {
        /// <summary>Unidad en la que el complemento muestra un valor de esta especialidad.</summary>
        internal static ForgeTypeId UnidadPara(Document document, ForgeTypeId spec)
        {
            // IsValidUnit cubre todas las especialidades de longitud (diámetros de tubería,
            // tamaños de conducto, etc.), no solo SpecTypeId.Length.
            if (UnitUtils.IsValidUnit(spec, UnitTypeId.Millimeters))
                return UnitTypeId.Millimeters;
            if (UnitUtils.IsValidUnit(spec, UnitTypeId.SquareMeters))
                return UnitTypeId.SquareMeters;
            if (UnitUtils.IsValidUnit(spec, UnitTypeId.CubicMeters))
                return UnitTypeId.CubicMeters;
            return document.GetUnits().GetFormatOptions(spec).GetUnitTypeId();
        }

        /// <summary>Símbolo corto de la unidad (mm, m², m³) o su nombre si es otra.</summary>
        internal static string Simbolo(ForgeTypeId unidad)
        {
            if (unidad.Equals(UnitTypeId.Millimeters))
                return "mm";
            if (unidad.Equals(UnitTypeId.SquareMeters))
                return "m²";
            if (unidad.Equals(UnitTypeId.CubicMeters))
                return "m³";
            return LabelUtils.GetLabelForUnit(unidad);
        }

        /// <summary>
        /// Convierte un parámetro Double a las unidades del complemento.
        /// Devuelve false si el parámetro no es una magnitud medible.
        /// </summary>
        internal static bool TryConvertir(Document document, Parameter parametro, out double valor, out string simbolo)
        {
            valor = parametro.AsDouble();
            simbolo = "";
            try
            {
                ForgeTypeId spec = parametro.Definition.GetDataType();
                if (spec == null || !UnitUtils.IsMeasurableSpec(spec))
                    return false;

                ForgeTypeId unidad = UnidadPara(document, spec);
                valor = UnitUtils.ConvertFromInternalUnits(parametro.AsDouble(), unidad);
                simbolo = Simbolo(unidad);
                return true;
            }
            catch (Exception)
            {
                // Si Revit no informa la especialidad del parámetro se deja el valor interno.
                valor = parametro.AsDouble();
                simbolo = "";
                return false;
            }
        }
    }
}
