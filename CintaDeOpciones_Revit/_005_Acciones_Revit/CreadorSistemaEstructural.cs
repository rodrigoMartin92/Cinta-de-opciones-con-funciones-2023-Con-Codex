using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CintaDeOpciones_Revit._004_ExternalEvents;

namespace CintaDeOpciones_Revit._005_Acciones_Revit
{
    /// <summary>
    /// Genera un pórtico estructural de varios niveles a partir de rejillas rectas
    /// alineadas a X/Y que estén visibles en la vista de planta activa.
    /// </summary>
    internal static class CreadorSistemaEstructural
    {
        private const double ToleranciaEjes = 0.999;
        private const double ToleranciaDuplicados = 0.001;
        private const int MaximoCruces = 500;
        private const int MaximoPisos = 50;

        /// <summary>
        /// Recoge los tipos cargados de columnas y vigas. Se llama desde
        /// ExternalEvent, nunca directamente desde WPF.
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
                    TiposColumnas = new List<OpcionTipoEstructural>(),
                    TiposVigas = new List<OpcionTipoEstructural>(),
                    TiposSuelos = new List<OpcionTipoEstructural>(),
                    TiposCimientos = new List<OpcionTipoEstructural>()
                });
                return;
            }
            callback(new ConfiguracionSistemaEstructural
            {
                TiposColumnas = GetTypeOptions(document, BuiltInCategory.OST_StructuralColumns),
                TiposVigas = GetTypeOptions(document, BuiltInCategory.OST_StructuralFraming),
                TiposSuelos = GetFloorTypeOptions(document),
                TiposCimientos = GetTypeOptions(document, BuiltInCategory.OST_StructuralFoundation)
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

            if (request.AlturasPisosMm == null
                || request.AlturasPisosMm.Count < 1
                || request.AlturasPisosMm.Count > MaximoPisos
                || request.AlturasPisosMm.Any(height => height <= 0
                    || Double.IsNaN(height)
                    || Double.IsInfinity(height))
                || request.DescensoCimientoMm <= 0
                || Double.IsNaN(request.DescensoCimientoMm)
                || Double.IsInfinity(request.DescensoCimientoMm))
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "Ingresa entre 1 y " + MaximoPisos + " alturas positivas y un descenso de cimiento mayor que cero.");
                return;
            }

            // Calcula cotas absolutas acumuladas desde el nivel base (0 mm).
            // La secuencia se conserva tal como la ingresó el usuario.
            List<double> cumulativeElevationsMm = new List<double> { 0.0 };
            double totalHeightMm = 0.0;
            foreach (double floorHeightMm in request.AlturasPisosMm)
            {
                totalHeightMm += floorHeightMm;
                if (Double.IsInfinity(totalHeightMm))
                {
                    TaskDialog.Show("Sistema estructural", "La suma de las alturas supera el rango numérico permitido.");
                    return;
                }
                cumulativeElevationsMm.Add(totalHeightMm);
            }

            FamilySymbol columnType = ResolveType(
                document, request.TipoColumnaUniqueId, BuiltInCategory.OST_StructuralColumns);
            FamilySymbol beamType = ResolveType(
                document, request.TipoVigaUniqueId, BuiltInCategory.OST_StructuralFraming);
            FloorType floorType = ResolveFloorType(document, request.TipoSueloUniqueId);
            FamilySymbol foundationType = ResolveType(
                document, request.TipoCimientoUniqueId, BuiltInCategory.OST_StructuralFoundation);
            if (columnType == null || beamType == null || floorType == null || foundationType == null)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "No se pudieron resolver todos los tipos seleccionados. Actualiza la lista y vuelve a intentarlo.");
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
            int floorCount = request.AlturasPisosMm.Count;
            int totalColumnCount = columnCount * floorCount;
            int supportColumnCount = columnCount;
            int totalBeamCount = beamsPerLevel * (floorCount + 1);
            int footingCount = columnCount;
            string floorHeightsSummary = String.Join(
                ", ", request.AlturasPisosMm.Select(height => height.ToString("0.###", CultureInfo.CurrentCulture)));
            TaskDialog confirmation = new TaskDialog("Crear sistema estructural");
            confirmation.MainInstruction = String.Format(
                "Se crearán columnas y vigas usando {0} rejillas seleccionadas.", selectedGrids.Count);
            confirmation.MainContent = String.Format(
                "Alturas por piso (mm): {1}{0}Pisos: {2}; niveles nuevos: {3}, desde 0 hasta {4} mm.{0}Columnas entre niveles: {5}{0}Columnas de apoyo a cimientos: {6}{0}Vigas: {7} ({8} por nivel).{0}Suelos: {9} (uno en cada nivel, incluido el 0).{0}Cimientos: {10}, con descenso de {11} mm desde el nivel base.{0}Tipo de columna: {12} - {13}{0}Tipo de viga: {14} - {15}{0}Tipo de suelo: {16}{0}Tipo de cimiento: {17} - {18}{0}{0}Se usarán los mismos tipos estructurales en todos los pisos.",
                Environment.NewLine,
                floorHeightsSummary,
                floorCount,
                floorCount + 1,
                totalHeightMm.ToString("0.###", CultureInfo.CurrentCulture),
                totalColumnCount,
                supportColumnCount,
                totalBeamCount,
                beamsPerLevel,
                floorCount + 1,
                footingCount,
                request.DescensoCimientoMm.ToString("0.###", CultureInfo.CurrentCulture),
                columnType.FamilyName,
                columnType.Name,
                beamType.FamilyName,
                beamType.Name,
                floorType.Name,
                foundationType.FamilyName,
                foundationType.Name);
            confirmation.CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No;
            confirmation.DefaultButton = TaskDialogResult.No;
            if (confirmation.Show() != TaskDialogResult.Yes)
                return;

            int columnsCreated = 0;
            int supportColumnsCreated = 0;
            int beamsCreated = 0;
            int floorsCreated = 0;
            int foundationsCreated = 0;
            List<Level> structuralLevels = new List<Level>();
            List<FamilyInstance> baseColumns = new List<FamilyInstance>();

            using (Transaction transaction = new Transaction(document, "Crear niveles y sistema estructural multinivel"))
            {
                transaction.Start();
                try
                {
                    // Niveles, columnas y vigas pertenecen a la misma transacción.
                    // Si falla una creación, Revit revierte el sistema completo.
                    for (int levelIndex = 0; levelIndex <= floorCount; levelIndex++)
                    {
                        double elevationMm = cumulativeElevationsMm[levelIndex];
                        double elevation = UnitUtils.ConvertToInternalUnits(
                            elevationMm, UnitTypeId.Millimeters);
                        Level level = Level.Create(document, elevation);
                        string preferredName = String.Format(
                            CultureInfo.CurrentCulture,
                            "Estructura - Nivel {0} ({1} mm)",
                            levelIndex,
                            elevationMm.ToString("0.###", CultureInfo.CurrentCulture));
                        level.Name = GetUniqueLevelName(document, preferredName);
                        structuralLevels.Add(level);
                    }

                    if (!columnType.IsActive)
                        columnType.Activate();
                    if (!beamType.IsActive)
                        beamType.Activate();
                    if (!foundationType.IsActive)
                        foundationType.Activate();
                    document.Regenerate();

                    // Cada tramo entre niveles consecutivos recibe una columna
                    // en cada cruce de rejillas.
                    for (int floorIndex = 0; floorIndex < floorCount; floorIndex++)
                    {
                        Level lowerLevel = structuralLevels[floorIndex];
                        Level upperLevel = structuralLevels[floorIndex + 1];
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
                                if (floorIndex == 0)
                                    baseColumns.Add(column);
                                columnsCreated++;
                            }
                        }
                    }

                    // Las vigas ocupan todos los niveles, incluido el nivel base.
                    foreach (Level level in structuralLevels)
                    {
                        beamsCreated += CrearVigasEnNivel(
                            document, beamType, level, verticalGridPositions, horizontalGridPositions);
                    }

                    // La huella se calcula con las caras exteriores de las
                    // columnas de esquina y se repite también en el nivel base.
                    document.Regenerate();
                    ColumnFootprint footprint = GetOuterColumnFootprint(baseColumns);
                    foreach (Level floorLevel in structuralLevels)
                    {
                        IList<CurveLoop> profile = CreateFloorProfile(footprint, floorLevel.Elevation);
                        Floor floor = Floor.Create(
                            document, profile, floorType.Id, floorLevel.Id, true, null, 0.0);
                        if (floor == null)
                            throw new InvalidOperationException("Revit no pudo crear un suelo.");
                        floorsCreated++;
                    }

                    // Un cimiento aislado se coloca debajo de cada columna del nivel base.
                    double foundationDrop = UnitUtils.ConvertToInternalUnits(
                        request.DescensoCimientoMm, UnitTypeId.Millimeters);
                    Level baseLevel = structuralLevels[0];
                    List<FamilyInstance> foundations = new List<FamilyInstance>();

                    // Coloca primero los cimientos para obtener la cota de su
                    // cara superior y hacer que cada columna de apoyo llegue allí.
                    foreach (FamilyInstance baseColumn in baseColumns)
                    {
                        LocationPoint location = baseColumn.Location as LocationPoint;
                        if (location == null)
                            throw new InvalidOperationException("No se pudo obtener el punto de inserción de una columna base.");

                        XYZ supportPoint = new XYZ(location.Point.X, location.Point.Y, baseLevel.Elevation);
                        FamilyInstance supportColumn = document.Create.NewFamilyInstance(
                            supportPoint, columnType, baseLevel, StructuralType.Column);
                        if (supportColumn == null)
                            throw new InvalidOperationException("Revit no pudo crear una columna de apoyo de cimiento.");

                        SetRequiredLevel(supportColumn, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, baseLevel.Id);
                        SetRequiredLevel(supportColumn, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, baseLevel.Id);
                        SetRequiredOffset(
                            supportColumn, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM, -foundationDrop);
                        SetRequiredOffset(
                            supportColumn, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, 0.0);
                        supportColumnsCreated++;
                    }

                    foreach (FamilyInstance baseColumn in baseColumns)
                    {
                        LocationPoint location = baseColumn.Location as LocationPoint;
                        if (location == null)
                            throw new InvalidOperationException("No se pudo obtener el punto de inserción de una columna base.");

                        FamilyInstance foundation = document.Create.NewFamilyInstance(
                            new XYZ(location.Point.X, location.Point.Y, baseLevel.Elevation),
                            foundationType,
                            baseLevel,
                            StructuralType.Footing);
                        if (foundation == null)
                            throw new InvalidOperationException("Revit no pudo crear un cimiento.");

                        ElementTransformUtils.MoveElement(
                            document, foundation.Id, new XYZ(0.0, 0.0, -foundationDrop));
                        foundations.Add(foundation);
                        foundationsCreated++;
                    }

                    document.Regenerate();

                    // Una columna corta conecta la base de cada columna principal
                    // con la cara superior del cimiento correspondiente.
                    for (int index = 0; index < baseColumns.Count; index++)
                    {
                        FamilyInstance baseColumn = baseColumns[index];
                        FamilyInstance foundation = foundations[index];
                        LocationPoint location = baseColumn.Location as LocationPoint;
                        if (location == null)
                            throw new InvalidOperationException("No se pudo obtener el punto de inserción de una columna base.");

                        BoundingBoxXYZ foundationBox = foundation.get_BoundingBox(null);
                        if (foundationBox == null)
                            throw new InvalidOperationException("No se pudo calcular la cara superior del cimiento.");

                        double foundationTop = GetBoundingBoxMaximumZ(foundationBox);
                        if (foundationTop >= baseLevel.Elevation - 1e-6)
                        {
                            throw new InvalidOperationException(
                                "El cimiento llega hasta el nivel base o lo supera. Aumenta el descenso para dejar espacio a la columna de apoyo.");
                        }

                        XYZ supportPoint = new XYZ(location.Point.X, location.Point.Y, baseLevel.Elevation);
                        FamilyInstance supportColumn = document.Create.NewFamilyInstance(
                            supportPoint, columnType, baseLevel, StructuralType.Column);
                        if (supportColumn == null)
                            throw new InvalidOperationException("Revit no pudo crear una columna de apoyo de cimiento.");

                        SetRequiredLevel(supportColumn, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, baseLevel.Id);
                        SetRequiredOffset(
                            supportColumn,
                            BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM,
                            foundationTop - baseLevel.Elevation);
                        SetRequiredLevel(supportColumn, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, baseLevel.Id);
                        SetRequiredOffset(
                            supportColumn, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, 0.0);
                        supportColumnsCreated++;
                    }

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
                    "Niveles creados: {0}{9}Pisos estructurales: {1}{9}Columnas entre niveles: {2}{9}Columnas de apoyo: {3}{9}Vigas: {4}{9}Suelos: {5}{9}Cimientos: {6}{9}{9}Desde {7} hasta {8}.",
                    structuralLevels.Count,
                    floorCount,
                    columnsCreated,
                    supportColumnsCreated,
                    beamsCreated,
                    floorsCreated,
                    foundationsCreated,
                    structuralLevels[0].Name,
                    structuralLevels[structuralLevels.Count - 1].Name,
                    Environment.NewLine));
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

        /// <summary>
        /// Genera nombres no repetidos para que los niveles nuevos se distingan
        /// de los que ya existan en el proyecto.
        /// </summary>
        private static string GetUniqueLevelName(Document document, string preferredName)
        {
            HashSet<string> existingNames = new HashSet<string>(
                new FilteredElementCollector(document)
                    .OfClass(typeof(Level))
                    .Cast<Level>()
                    .Select(level => level.Name),
                StringComparer.CurrentCultureIgnoreCase);

            if (!existingNames.Contains(preferredName))
                return preferredName;

            int suffix = 2;
            string candidate;
            do
            {
                candidate = preferredName + " (" + suffix + ")";
                suffix++;
            }
            while (existingNames.Contains(candidate));

            return candidate;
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

        /// <summary>Devuelve los tipos de suelo normales, excluyendo losas de cimentación.</summary>
        private static IList<OpcionTipoEstructural> GetFloorTypeOptions(Document document)
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(FloorType))
                .Cast<FloorType>()
                .Where(floorType => !floorType.IsFoundationSlab)
                .OrderBy(floorType => floorType.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(floorType => new OpcionTipoEstructural
                {
                    UniqueId = floorType.UniqueId,
                    NombreVisible = floorType.Name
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

        /// <summary>Recupera el tipo de suelo elegido y comprueba que siga en el documento.</summary>
        private static FloorType ResolveFloorType(Document document, string uniqueId)
        {
            if (String.IsNullOrWhiteSpace(uniqueId))
                return null;

            FloorType floorType = document.GetElement(uniqueId) as FloorType;
            return floorType != null && !floorType.IsFoundationSlab ? floorType : null;
        }

        /// <summary>
        /// Calcula la envolvente XY de las cajas geométricas de las columnas
        /// inferiores, para que los suelos cubran hasta sus caras exteriores.
        /// </summary>
        private static ColumnFootprint GetOuterColumnFootprint(IList<FamilyInstance> columns)
        {
            double minX = Double.PositiveInfinity;
            double minY = Double.PositiveInfinity;
            double maxX = Double.NegativeInfinity;
            double maxY = Double.NegativeInfinity;

            foreach (FamilyInstance column in columns)
            {
                BoundingBoxXYZ box = column.get_BoundingBox(null);
                if (box == null)
                    throw new InvalidOperationException("No se pudo calcular la envolvente exterior de las columnas.");

                for (int xIndex = 0; xIndex < 2; xIndex++)
                for (int yIndex = 0; yIndex < 2; yIndex++)
                for (int zIndex = 0; zIndex < 2; zIndex++)
                {
                    XYZ localPoint = new XYZ(
                        xIndex == 0 ? box.Min.X : box.Max.X,
                        yIndex == 0 ? box.Min.Y : box.Max.Y,
                        zIndex == 0 ? box.Min.Z : box.Max.Z);
                    XYZ point = box.Transform.OfPoint(localPoint);
                    minX = Math.Min(minX, point.X);
                    minY = Math.Min(minY, point.Y);
                    maxX = Math.Max(maxX, point.X);
                    maxY = Math.Max(maxY, point.Y);
                }
            }

            if (columns.Count == 0 || maxX <= minX || maxY <= minY)
                throw new InvalidOperationException("Las columnas no definen una huella rectangular válida para los suelos.");

            return new ColumnFootprint(minX, minY, maxX, maxY);
        }

        /// <summary>Obtiene la máxima cota Z global de una caja transformada.</summary>
        private static double GetBoundingBoxMaximumZ(BoundingBoxXYZ box)
        {
            double maximumZ = Double.NegativeInfinity;
            for (int xIndex = 0; xIndex < 2; xIndex++)
            for (int yIndex = 0; yIndex < 2; yIndex++)
            for (int zIndex = 0; zIndex < 2; zIndex++)
            {
                XYZ localPoint = new XYZ(
                    xIndex == 0 ? box.Min.X : box.Max.X,
                    yIndex == 0 ? box.Min.Y : box.Max.Y,
                    zIndex == 0 ? box.Min.Z : box.Max.Z);
                maximumZ = Math.Max(maximumZ, box.Transform.OfPoint(localPoint).Z);
            }

            return maximumZ;
        }

        /// <summary>Crea un perfil rectangular horizontal a la cota indicada.</summary>
        private static IList<CurveLoop> CreateFloorProfile(ColumnFootprint footprint, double elevation)
        {
            XYZ lowerLeft = new XYZ(footprint.MinX, footprint.MinY, elevation);
            XYZ lowerRight = new XYZ(footprint.MaxX, footprint.MinY, elevation);
            XYZ upperRight = new XYZ(footprint.MaxX, footprint.MaxY, elevation);
            XYZ upperLeft = new XYZ(footprint.MinX, footprint.MaxY, elevation);

            CurveLoop boundary = new CurveLoop();
            boundary.Append(Line.CreateBound(lowerLeft, lowerRight));
            boundary.Append(Line.CreateBound(lowerRight, upperRight));
            boundary.Append(Line.CreateBound(upperRight, upperLeft));
            boundary.Append(Line.CreateBound(upperLeft, lowerLeft));
            return new List<CurveLoop> { boundary };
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

        /// <summary>Extremos globales de la huella rectangular de las columnas.</summary>
        private sealed class ColumnFootprint
        {
            internal double MinX { get; private set; }
            internal double MinY { get; private set; }
            internal double MaxX { get; private set; }
            internal double MaxY { get; private set; }

            internal ColumnFootprint(double minX, double minY, double maxX, double maxY)
            {
                MinX = minX;
                MinY = minY;
                MaxX = maxX;
                MaxY = maxY;
            }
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

        /// <summary>Establece un desfase obligatorio y falla si la familia no lo admite.</summary>
        private static void SetRequiredOffset(
            FamilyInstance instance,
            BuiltInParameter parameterId,
            double offset)
        {
            Parameter parameter = instance.get_Parameter(parameterId);
            if (parameter == null || parameter.IsReadOnly || !parameter.Set(offset))
            {
                throw new InvalidOperationException(
                    "El tipo de columna no permite ajustar sus desfases para conectarlo con el cimiento.");
            }
        }
    }
}
