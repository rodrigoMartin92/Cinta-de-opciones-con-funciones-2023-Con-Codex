using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Linq;
using CintaDeOpciones_Revit._004_ExternalEvents;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Genera un pórtico estructural de un nivel a partir de rejillas rectas
    /// alineadas a X/Y que estén visibles en la vista de planta activa.
    /// </summary>
    internal static class CreadorSistemaEstructural
    {
        private const double ToleranciaEjes = 0.999;
        private const double ToleranciaDuplicados = 0.001;
        private const int MaximoCruces = 500;

        /// <summary>
        /// Recoge los niveles del documento activo y los devuelve ordenados por
        /// elevación. Se llama desde ExternalEvent, nunca directamente desde WPF.
        /// </summary>
        internal static void CargarConfiguracion(
            UIApplication uiApplication,
            Action<ConfiguracionSistemaEstructural> callback)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");
            if (callback == null)
                throw new ArgumentNullException("callback");

            Document document = uiApplication.ActiveUIDocument.Document;
            if (document.IsFamilyDocument)
            {
                callback(new ConfiguracionSistemaEstructural
                {
                    Niveles = new List<string>(),
                    TiposColumnas = new List<OpcionTipoEstructural>(),
                    TiposVigas = new List<OpcionTipoEstructural>()
                });
                return;
            }
            IList<string> levels = new FilteredElementCollector(document)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(level => level.Elevation)
                .Select(level => level.Name)
                .ToList();

            callback(new ConfiguracionSistemaEstructural
            {
                Niveles = levels,
                TiposColumnas = GetTypeOptions(document, BuiltInCategory.OST_StructuralColumns),
                TiposVigas = GetTypeOptions(document, BuiltInCategory.OST_StructuralFraming)
            });
        }

        internal static void Ejecutar(UIApplication uiApplication, PendingRequest request)
        {
            if (uiApplication == null)
                throw new ArgumentNullException("uiApplication");
            if (request == null)
                throw new ArgumentNullException("request");

            UIDocument uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument == null)
            {
                TaskDialog.Show("Sistema estructural", "No hay un documento activo.");
                return;
            }

            Document document = uiDocument.Document;
            if (document.IsFamilyDocument)
            {
                TaskDialog.Show("Sistema estructural", "Esta herramienta necesita un documento de proyecto.");
                return;
            }

            ViewPlan view = document.ActiveView as ViewPlan;
            if (view == null)
            {
                TaskDialog.Show("Sistema estructural", "Activa una vista de planta que muestre las rejillas.");
                return;
            }

            Level lowerLevel = FindLevel(document, request.NivelInferior);
            Level upperLevel = FindLevel(document, request.NivelSuperior);
            if (lowerLevel == null || upperLevel == null)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "No se encontraron ambos niveles. Escribe sus nombres exactos como aparecen en el Navegador de proyectos.");
                return;
            }

            if (upperLevel.Elevation <= lowerLevel.Elevation)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "El nivel superior debe estar a una elevación mayor que el nivel inferior.");
                return;
            }

            FamilySymbol columnType = ResolveType(
                document, request.TipoColumnaUniqueId, BuiltInCategory.OST_StructuralColumns);
            FamilySymbol beamType = ResolveType(
                document, request.TipoVigaUniqueId, BuiltInCategory.OST_StructuralFraming);
            if (columnType == null || beamType == null)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "No se pudieron resolver los tipos seleccionados. Actualiza la lista y vuelve a intentarlo.");
                return;
            }

            // La preselección puede mezclar rejillas con cualquier otro elemento.
            // Solo se conservan las rejillas; si no hay ninguna, se pide una selección filtrada.
            List<Grid> selectedGrids = uiDocument.Selection.GetElementIds()
                .Select(id => document.GetElement(id))
                .OfType<Grid>()
                .ToList();

            if (selectedGrids.Count == 0)
            {
                try
                {
                    IList<Reference> pickedReferences = uiDocument.Selection.PickObjects(
                        ObjectType.Element,
                        new GridOnlySelectionFilter(),
                        "Selecciona las rejillas que definirán la estructura y pulsa Finalizar.");

                    selectedGrids = pickedReferences
                        .Select(reference => document.GetElement(reference.ElementId))
                        .OfType<Grid>()
                        .ToList();
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return;
                }
            }

            List<double> verticalGridPositions = GetGridPositions(selectedGrids, true);
            List<double> horizontalGridPositions = GetGridPositions(selectedGrids, false);
            if (verticalGridPositions.Count < 2 || horizontalGridPositions.Count < 2)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "Entre las rejillas seleccionadas se necesitan al menos dos líneas rectas en cada dirección, paralelas a los ejes X/Y.");
                return;
            }

            int columnCount = verticalGridPositions.Count * horizontalGridPositions.Count;
            if (columnCount > MaximoCruces)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    String.Format(
                        "La vista tiene {0} cruces de rejilla. Reduce la cantidad a {1} o menos antes de crear el sistema.",
                        columnCount,
                        MaximoCruces));
                return;
            }

            int beamsPerLevel =
                verticalGridPositions.Count * (horizontalGridPositions.Count - 1)
                + horizontalGridPositions.Count * (verticalGridPositions.Count - 1);
            int beamCount = beamsPerLevel * 2;

            TaskDialog confirmation = new TaskDialog("Crear sistema estructural");
            confirmation.MainInstruction = String.Format(
                "Se crearán columnas y vigas usando {0} rejillas seleccionadas.", selectedGrids.Count);
            confirmation.MainContent = String.Format(
                "Niveles: {0} a {1}{2}Columnas: {3}{2}Vigas inferiores: {4}{2}Vigas superiores: {5}{2}Tipo de columna: {6} - {7}{2}Tipo de viga: {8} - {9}{2}{2}Las columnas conectarán los niveles y habrá vigas en ambos extremos.",
                lowerLevel.Name,
                upperLevel.Name,
                Environment.NewLine,
                columnCount,
                beamsPerLevel,
                beamsPerLevel,
                columnType.FamilyName,
                columnType.Name,
                beamType.FamilyName,
                beamType.Name);
            confirmation.CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No;
            confirmation.DefaultButton = TaskDialogResult.No;
            if (confirmation.Show() != TaskDialogResult.Yes)
                return;

            int columnsCreated = 0;
            int beamsCreated = 0;

            using (Transaction transaction = new Transaction(document, "Crear sistema estructural de un nivel"))
            {
                transaction.Start();
                try
                {
                    if (!columnType.IsActive)
                        columnType.Activate();
                    if (!beamType.IsActive)
                        beamType.Activate();
                    document.Regenerate();

                    // Coloca una columna por cada cruce. El punto usa la elevación
                    // del nivel inferior y el parámetro Top Level define su altura.
                    foreach (double x in verticalGridPositions)
                    {
                        foreach (double y in horizontalGridPositions)
                        {
                            XYZ basePoint = new XYZ(x, y, lowerLevel.Elevation);
                            FamilyInstance column = document.Create.NewFamilyInstance(
                                basePoint, columnType, lowerLevel, StructuralType.Column);

                            if (column == null)
                                throw new InvalidOperationException("Revit no pudo crear una columna.");

                            SetRequiredLevel(column, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, lowerLevel.Id);
                            SetRequiredLevel(column, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, upperLevel.Id);
                            SetOptionalOffset(column, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM);
                            SetOptionalOffset(column, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM);
                            columnsCreated++;
                        }
                    }

                    // El entramado se repite junto a las columnas, en ambos niveles.
                    beamsCreated += CrearVigasEnNivel(
                        document, beamType, lowerLevel, verticalGridPositions, horizontalGridPositions);
                    beamsCreated += CrearVigasEnNivel(
                        document, beamType, upperLevel, verticalGridPositions, horizontalGridPositions);

                    transaction.Commit();
                }
                catch
                {
                    transaction.RollBack();
                    throw;
                }
            }

            TaskDialog.Show(
                "Sistema estructural creado",
                String.Format(
                    "Columnas creadas: {0}{1}Vigas creadas: {2}{1}{1}Hay vigas en {3} y {4}. No se crearon suelos ni cimientos.",
                    columnsCreated,
                    Environment.NewLine,
                    beamsCreated,
                    lowerLevel.Name,
                    upperLevel.Name));
        }

        /// <summary>
        /// Crea vigas entre cruces vecinos de las dos familias de rejillas,
        /// referenciándolas al nivel indicado.
        /// </summary>
        private static int CrearVigasEnNivel(
            Document document,
            FamilySymbol beamType,
            Level level,
            IList<double> verticalGridPositions,
            IList<double> horizontalGridPositions)
        {
            int created = 0;

            foreach (double y in horizontalGridPositions)
            {
                for (int index = 0; index < verticalGridPositions.Count - 1; index++)
                {
                    XYZ start = new XYZ(verticalGridPositions[index], y, level.Elevation);
                    XYZ end = new XYZ(verticalGridPositions[index + 1], y, level.Elevation);
                    FamilyInstance beam = document.Create.NewFamilyInstance(
                        Line.CreateBound(start, end), beamType, level, StructuralType.Beam);
                    if (beam == null)
                        throw new InvalidOperationException("Revit no pudo crear una viga.");
                    created++;
                }
            }

            foreach (double x in verticalGridPositions)
            {
                for (int index = 0; index < horizontalGridPositions.Count - 1; index++)
                {
                    XYZ start = new XYZ(x, horizontalGridPositions[index], level.Elevation);
                    XYZ end = new XYZ(x, horizontalGridPositions[index + 1], level.Elevation);
                    FamilyInstance beam = document.Create.NewFamilyInstance(
                        Line.CreateBound(start, end), beamType, level, StructuralType.Beam);
                    if (beam == null)
                        throw new InvalidOperationException("Revit no pudo crear una viga.");
                    created++;
                }
            }

            return created;
        }

        /// <summary>Busca un nivel por nombre, ignorando mayúsculas y espacios externos.</summary>
        private static Level FindLevel(Document document, string levelName)
        {
            if (String.IsNullOrWhiteSpace(levelName))
                return null;

            string requestedName = levelName.Trim();
            return new FilteredElementCollector(document)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .FirstOrDefault(level => String.Equals(
                    level.Name, requestedName, StringComparison.CurrentCultureIgnoreCase));
        }

        /// <summary>
        /// Prepara opciones simples para el WPF, ordenadas por familia y tipo.
        /// </summary>
        private static IList<OpcionTipoEstructural> GetTypeOptions(Document document, BuiltInCategory category)
        {
            return new FilteredElementCollector(document)
                .OfCategory(category)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .OrderBy(symbol => symbol.FamilyName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(symbol => symbol.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(symbol => new OpcionTipoEstructural
                {
                    UniqueId = symbol.UniqueId,
                    NombreVisible = symbol.FamilyName + " : " + symbol.Name
                })
                .ToList();
        }

        /// <summary>Recupera y valida en el documento el tipo elegido en el ComboBox.</summary>
        private static FamilySymbol ResolveType(Document document, string uniqueId, BuiltInCategory category)
        {
            if (String.IsNullOrWhiteSpace(uniqueId))
                return null;

            FamilySymbol symbol = document.GetElement(uniqueId) as FamilySymbol;
            if (symbol == null || symbol.Category == null
                || symbol.Category.Id.IntegerValue != (int)category)
                return null;

            return symbol;
        }

        /// <summary>
        /// Devuelve las coordenadas de las rejillas seleccionadas paralelas a X
        /// (horizontal) o Y (vertical). Curvas y otras orientaciones se omiten.
        /// </summary>
        private static List<double> GetGridPositions(IEnumerable<Grid> grids, bool vertical)
        {
            List<double> positions = new List<double>();
            foreach (Grid grid in grids)
            {
                Line line = grid.Curve as Line;
                if (line == null)
                    continue;

                XYZ direction = line.Direction.Normalize();
                double parallelX = Math.Abs(direction.DotProduct(XYZ.BasisX));
                double parallelY = Math.Abs(direction.DotProduct(XYZ.BasisY));

                if (vertical && parallelY >= ToleranciaEjes)
                    positions.Add(line.Origin.X);
                else if (!vertical && parallelX >= ToleranciaEjes)
                    positions.Add(line.Origin.Y);
            }

            positions.Sort();
            List<double> uniquePositions = new List<double>();
            foreach (double position in positions)
            {
                if (uniquePositions.Count == 0
                    || Math.Abs(position - uniquePositions[uniquePositions.Count - 1]) > ToleranciaDuplicados)
                {
                    uniquePositions.Add(position);
                }
            }

            return uniquePositions;
        }

        /// <summary>Filtro de selección interactiva: solo acepta elementos Grid.</summary>
        private sealed class GridOnlySelectionFilter : ISelectionFilter
        {
            public bool AllowElement(Element element)
            {
                return element is Grid;
            }

            public bool AllowReference(Reference reference, XYZ position)
            {
                return false;
            }
        }

        /// <summary>Asigna un parámetro de nivel y falla claramente si la familia no lo admite.</summary>
        private static void SetRequiredLevel(FamilyInstance instance, BuiltInParameter parameterId, ElementId levelId)
        {
            Parameter parameter = instance.get_Parameter(parameterId);
            if (parameter == null || parameter.IsReadOnly || !parameter.Set(levelId))
            {
                throw new InvalidOperationException(
                    "La familia de columna no permite asignar los niveles base/superior requeridos.");
            }
        }

        /// <summary>Coloca a cero el desfase de nivel cuando la familia ofrece ese parámetro.</summary>
        private static void SetOptionalOffset(FamilyInstance instance, BuiltInParameter parameterId)
        {
            Parameter parameter = instance.get_Parameter(parameterId);
            if (parameter != null && !parameter.IsReadOnly)
                parameter.Set(0.0);
        }
    }
}
