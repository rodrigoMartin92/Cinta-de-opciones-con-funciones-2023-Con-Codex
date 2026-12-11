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
    /// Opcionalmente, un contorno cerrado de líneas dibujadas define la forma
    /// del edificio (muros y suelos) y recorta la estructura de la rejilla.
    /// </summary>
    internal static class CreadorSistemaEstructural
    {
        private const double ToleranciaEjes = 0.999;
        private const double ToleranciaDuplicados = 0.001;
        private const int MaximoCruces = 500;
        private const int MaximoPisos = 50;
        // Largo máximo de cada tramo recto de muro cortina sobre un arco.
        private const double LargoTramoMuroCortinaMm = 1000.0;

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
                    Niveles = new List<OpcionTipoEstructural>(),
                    TiposColumnas = new List<OpcionTipoEstructural>(),
                    TiposVigas = new List<OpcionTipoEstructural>(),
                    TiposSuelos = new List<OpcionTipoEstructural>(),
                    TiposCimientos = new List<OpcionTipoEstructural>(),
                    TiposMuros = new List<OpcionTipoEstructural>()
                });
                return;
            }
            callback(new ConfiguracionSistemaEstructural
            {
                Niveles = GetLevelOptions(document),
                TiposColumnas = GetTypeOptions(document, BuiltInCategory.OST_StructuralColumns),
                TiposVigas = GetTypeOptions(document, BuiltInCategory.OST_StructuralFraming),
                TiposSuelos = GetFloorTypeOptions(document),
                TiposCimientos = GetTypeOptions(document, BuiltInCategory.OST_StructuralFoundation),
                TiposMuros = GetWallTypeOptions(document)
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
                || (request.CrearCimientos && (request.DescensoCimientoMm <= 0
                    || Double.IsNaN(request.DescensoCimientoMm)
                    || Double.IsInfinity(request.DescensoCimientoMm))))
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "Ingresa entre 1 y " + MaximoPisos + " alturas positivas y, si creas cimientos, un descenso mayor que cero.");
                return;
            }

            Level baseLevel = document.GetElement(request.NivelBaseUniqueId) as Level;
            if (baseLevel == null)
            {
                TaskDialog.Show("Sistema estructural", "El nivel inicial ya no existe. Actualiza la lista y vuelve a elegirlo.");
                return;
            }

            // Acumula los incrementos verticales; el nivel escogido actúa como
            // origen y su elevación existente se conserva.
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
            double baseElevationMm = UnitUtils.ConvertFromInternalUnits(
                baseLevel.Elevation, UnitTypeId.Millimeters);
            double finalElevationMm = baseElevationMm + totalHeightMm;
            if (Double.IsInfinity(finalElevationMm))
            {
                TaskDialog.Show("Sistema estructural", "La cota final supera el rango numérico permitido.");
                return;
            }

            FamilySymbol columnType = ResolveType(
                document, request.TipoColumnaUniqueId, BuiltInCategory.OST_StructuralColumns);
            FamilySymbol beamType = ResolveType(
                document, request.TipoVigaUniqueId, BuiltInCategory.OST_StructuralFraming);
            FloorType floorType = ResolveFloorType(document, request.TipoSueloUniqueId);
            FamilySymbol foundationType = request.CrearCimientos
                ? ResolveType(document, request.TipoCimientoUniqueId, BuiltInCategory.OST_StructuralFoundation)
                : null;
            WallType wallType = ResolveWallType(document, request.TipoMuroUniqueId);
            if (columnType == null || beamType == null || floorType == null
                || (request.CrearCimientos && foundationType == null) || wallType == null)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    "No se pudieron resolver todos los tipos seleccionados. Actualiza la lista y vuelve a intentarlo.");
                return;
            }

            // La preselección puede mezclar rejillas con cualquier otro elemento.
            // Solo se conservan las rejillas; si no hay ninguna, se pide una selección filtrada.
            List<Element> preselection = uiDocument.Selection.GetElementIds()
                .Select(id => document.GetElement(id))
                .Where(element => element != null)
                .ToList();
            List<Grid> selectedGrids = preselection.OfType<Grid>().ToList();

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

            // Con contorno, las líneas dibujadas definen la forma del edificio.
            // Se aceptan las preseleccionadas o se piden después de las rejillas.
            IList<BordeContorno> contour = null;
            if (request.UsarContorno)
            {
                LineaContornoSelectionFilter contourFilter = new LineaContornoSelectionFilter();
                List<Curve> contourLines = preselection
                    .Where(element => contourFilter.AllowElement(element))
                    .Select(element => ((CurveElement)element).GeometryCurve)
                    .ToList();

                if (contourLines.Count == 0)
                {
                    try
                    {
                        IList<Reference> pickedLines = uiDocument.Selection.PickObjects(
                            ObjectType.Element,
                            contourFilter,
                            "Selecciona las líneas rectas y arcos que forman el contorno del edificio y pulsa Finalizar.");

                        contourLines = pickedLines
                            .Select(reference => document.GetElement(reference.ElementId))
                            .Where(element => contourFilter.AllowElement(element))
                            .Select(element => ((CurveElement)element).GeometryCurve)
                            .ToList();
                    }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                    {
                        return;
                    }
                }

                try
                {
                    contour = GeometriaContorno.CrearContornoCerrado(contourLines);
                }
                catch (InvalidOperationException ex)
                {
                    TaskDialog.Show("Sistema estructural", ex.Message);
                    return;
                }
            }

            PlantaEstructural plan = contour == null
                ? GeometriaContorno.CrearPlantaRectangular(verticalGridPositions, horizontalGridPositions)
                : GeometriaContorno.CrearPlantaConContorno(contour, verticalGridPositions, horizontalGridPositions);

            int columnCount = plan.Columnas.Count;
            if (columnCount > MaximoCruces)
            {
                TaskDialog.Show(
                    "Sistema estructural",
                    String.Format(
                        "Se necesitan {0} columnas por piso. Reduce la cantidad a {1} o menos antes de crear el sistema.",
                        columnCount,
                        MaximoCruces));
                return;
            }

            int beamsPerLevel = plan.Vigas.Count;
            int floorCount = request.AlturasPisosMm.Count;
            int totalColumnCount = columnCount * floorCount;
            int supportColumnCount = request.CrearCimientos ? columnCount : 0;
            int totalBeamCount = beamsPerLevel * (floorCount + 1);
            // Un muro cortina sobre un arco sale como un único paño plano si el
            // tipo no tiene rejilla. Para aparentar la curva, cada arco se
            // divide en muros rectos de como máximo LargoTramoMuroCortinaMm.
            double curvedWallSegmentLength = wallType.Kind == WallKind.Curtain
                ? UnitUtils.ConvertToInternalUnits(LargoTramoMuroCortinaMm, UnitTypeId.Millimeters)
                : 0.0;
            int wallsPerFloor = contour == null
                ? 4
                : GeometriaContorno.CrearCurvasMuros(contour, 0.0, curvedWallSegmentLength).Count;
            int totalWallCount = floorCount * wallsPerFloor;
            int footingCount = request.CrearCimientos ? columnCount : 0;
            int floorsPerLevel = contour == null
                ? (verticalGridPositions.Count - 1) * (horizontalGridPositions.Count - 1)
                : 1;
            int levelsWithFloor = floorCount + (request.CrearSueloNivelBase ? 1 : 0);
            int totalFloorCount = floorsPerLevel * levelsWithFloor;
            string foundationSummary = request.CrearCimientos
                ? footingCount + ", descenso " + request.DescensoCimientoMm.ToString("0.###", CultureInfo.CurrentCulture) + " mm"
                : "No se crearán cimientos";
            string baseFloorSummary = request.CrearSueloNivelBase
                ? "incluye el nivel inicial"
                : "omite el nivel inicial";
            string foundationTypeSummary = request.CrearCimientos
                ? foundationType.FamilyName + " - " + foundationType.Name
                : "No se usará";
            string floorHeightsSummary = String.Join(
                ", ", request.AlturasPisosMm.Select(height => height.ToString("0.###", CultureInfo.CurrentCulture)));
            TaskDialog confirmation = new TaskDialog("Crear sistema estructural");
            confirmation.MainInstruction = contour == null
                ? String.Format(
                    "Se crearán elementos estructurales usando {0} rejillas seleccionadas.", selectedGrids.Count)
                : String.Format(
                    "Se crearán elementos estructurales usando {0} rejillas y un contorno de {1} lados.",
                    selectedGrids.Count,
                    contour.Count);
            confirmation.MainContent = String.Format(
                "Nivel inicial: {1} ({2} mm).{0}Alturas por piso (mm): {3}{0}Pisos: {4}; niveles nuevos: {5}; cota final: {6} mm.{0}Columnas entre niveles: {7}{0}Columnas de apoyo a cimientos: {8}{0}Vigas: {9} ({10} por nivel).{0}Suelos: {11} ({12} por nivel; {13}).{0}Muros perimetrales: {14} ({23} por piso).{0}Cimientos: {15}.{0}Tipo de columna: {16} - {17}{0}Tipo de viga: {18} - {19}{0}Tipo de suelo: {20}{0}Tipo de cimiento: {21}{0}Tipo de muro: {22}{0}{0}Se usarán los mismos tipos estructurales en todos los pisos.",
                Environment.NewLine,
                baseLevel.Name,
                baseElevationMm.ToString("0.###", CultureInfo.CurrentCulture),
                floorHeightsSummary,
                floorCount,
                floorCount,
                finalElevationMm.ToString("0.###", CultureInfo.CurrentCulture),
                totalColumnCount,
                supportColumnCount,
                totalBeamCount,
                beamsPerLevel,
                totalFloorCount,
                floorsPerLevel,
                baseFloorSummary,
                totalWallCount,
                foundationSummary,
                columnType.FamilyName,
                columnType.Name,
                beamType.FamilyName,
                beamType.Name,
                floorType.Name,
                foundationTypeSummary,
                wallType.Name,
                wallsPerFloor);
            confirmation.CommonButtons = TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No;
            confirmation.DefaultButton = TaskDialogResult.No;
            if (confirmation.Show() != TaskDialogResult.Yes)
                return;

            int columnsCreated = 0;
            int supportColumnsCreated = 0;
            int beamsCreated = 0;
            int floorsCreated = 0;
            int wallsCreated = 0;
            int foundationsCreated = 0;
            List<Level> structuralLevels = new List<Level>();
            List<FamilyInstance> baseColumns = new List<FamilyInstance>();

            using (Transaction transaction = new Transaction(document, "Crear niveles y sistema estructural multinivel"))
            {
                transaction.Start();
                try
                {
                    // El nivel seleccionado ya existe y funciona como base.
                    // Solo se crean niveles nuevos por encima de él.
                    structuralLevels.Add(baseLevel);
                    for (int levelIndex = 1; levelIndex <= floorCount; levelIndex++)
                    {
                        double relativeElevationMm = cumulativeElevationsMm[levelIndex];
                        double elevationMm = baseElevationMm + relativeElevationMm;
                        double elevation = baseLevel.Elevation + UnitUtils.ConvertToInternalUnits(
                            relativeElevationMm, UnitTypeId.Millimeters);
                        Level level = Level.Create(document, elevation);
                        string preferredName = String.Format(
                            CultureInfo.CurrentCulture,
                            "Estructura - {0} - Piso {1} ({2} mm)",
                            baseLevel.Name,
                            levelIndex,
                            elevationMm.ToString("0.###", CultureInfo.CurrentCulture));
                        level.Name = GetUniqueLevelName(document, preferredName);
                        structuralLevels.Add(level);
                    }

                    if (!columnType.IsActive)
                        columnType.Activate();
                    if (!beamType.IsActive)
                        beamType.Activate();
                    if (request.CrearCimientos && !foundationType.IsActive)
                        foundationType.Activate();
                    document.Regenerate();

                    // Cada tramo entre niveles consecutivos recibe una columna
                    // en cada cruce de rejillas.
                    for (int floorIndex = 0; floorIndex < floorCount; floorIndex++)
                    {
                        Level lowerLevel = structuralLevels[floorIndex];
                        Level upperLevel = structuralLevels[floorIndex + 1];
                        foreach (XYZ planPoint in plan.Columnas)
                        {
                            XYZ basePoint = new XYZ(planPoint.X, planPoint.Y, lowerLevel.Elevation);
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

                    // Las vigas ocupan todos los niveles, incluido el nivel base.
                    foreach (Level level in structuralLevels)
                    {
                        beamsCreated += CrearVigasEnNivel(document, beamType, level, plan.Vigas);
                    }

                    // Sin contorno, la huella se calcula con las caras exteriores de
                    // las columnas de esquina y los ejes interiores dividen cada
                    // contorno en un suelo independiente por módulo.
                    // Con contorno, cada nivel recibe un solo suelo con esa forma.
                    ColumnFootprint footprint = null;
                    List<double> floorBoundariesX = null;
                    List<double> floorBoundariesY = null;
                    if (contour == null)
                    {
                        document.Regenerate();
                        footprint = GetOuterColumnFootprint(baseColumns);
                        floorBoundariesX = CreateFloorCellBoundaries(
                            verticalGridPositions, footprint.MinX, footprint.MaxX);
                        floorBoundariesY = CreateFloorCellBoundaries(
                            horizontalGridPositions, footprint.MinY, footprint.MaxY);
                    }

                    for (int levelIndex = 0; levelIndex < structuralLevels.Count; levelIndex++)
                    {
                        if (levelIndex == 0 && !request.CrearSueloNivelBase)
                            continue;

                        Level floorLevel = structuralLevels[levelIndex];
                        if (contour != null)
                        {
                            Floor contourFloor = Floor.Create(
                                document,
                                GeometriaContorno.CrearPerfilSuelo(contour, floorLevel.Elevation),
                                floorType.Id,
                                floorLevel.Id,
                                true,
                                null,
                                0.0);
                            if (contourFloor == null)
                                throw new InvalidOperationException("Revit no pudo crear el suelo del contorno.");
                            floorsCreated++;
                            continue;
                        }

                        for (int xIndex = 0; xIndex < floorBoundariesX.Count - 1; xIndex++)
                        {
                            for (int yIndex = 0; yIndex < floorBoundariesY.Count - 1; yIndex++)
                            {
                                IList<CurveLoop> profile = CreateFloorProfile(
                                    floorBoundariesX[xIndex],
                                    floorBoundariesY[yIndex],
                                    floorBoundariesX[xIndex + 1],
                                    floorBoundariesY[yIndex + 1],
                                    floorLevel.Elevation);
                                Floor floor = Floor.Create(
                                    document, profile, floorType.Id, floorLevel.Id, true, null, 0.0);
                                if (floor == null)
                                    throw new InvalidOperationException("Revit no pudo crear un suelo de módulo.");
                                floorsCreated++;
                            }
                        }
                    }

                    // Los muros cierran el perímetro de cada piso: cuatro sobre la
                    // huella rectangular o uno por cada lado del contorno dibujado.
                    for (int floorIndex = 0; floorIndex < floorCount; floorIndex++)
                    {
                        Level lowerLevel = structuralLevels[floorIndex];
                        Level upperLevel = structuralLevels[floorIndex + 1];
                        double wallHeight = upperLevel.Elevation - lowerLevel.Elevation;

                        IList<Curve> baselines = contour == null
                            ? CreatePerimeterLines(footprint, lowerLevel.Elevation).Cast<Curve>().ToList()
                            : GeometriaContorno.CrearCurvasMuros(
                                contour, lowerLevel.Elevation, curvedWallSegmentLength);
                        foreach (Curve baseline in baselines)
                        {
                            Wall wall = Wall.Create(
                                document,
                                baseline,
                                wallType.Id,
                                lowerLevel.Id,
                                wallHeight,
                                0.0,
                                false,
                                false);
                            if (wall == null)
                                throw new InvalidOperationException("Revit no pudo crear un muro perimetral.");
                            wallsCreated++;
                        }
                    }

                    if (request.CrearCimientos)
                    {
                        // Un cimiento aislado se coloca debajo de cada columna base.
                        double foundationDrop = UnitUtils.ConvertToInternalUnits(
                            request.DescensoCimientoMm, UnitTypeId.Millimeters);
                        List<FamilyInstance> foundations = new List<FamilyInstance>();

                        // Coloca primero los cimientos para obtener su cara superior.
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

                        // Una sola columna corta conecta cada columna base con
                        // la cara superior del cimiento correspondiente.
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
                    "Nivel inicial usado: {0}{10}Niveles nuevos: {1}{10}Pisos estructurales: {2}{10}Columnas entre niveles: {3}{10}Columnas de apoyo: {4}{10}Vigas: {5}{10}Suelos: {6}{10}Muros: {7}{10}Cimientos: {8}{10}{10}Hasta {9}.",
                    baseLevel.Name,
                    floorCount,
                    floorCount,
                    columnsCreated,
                    supportColumnsCreated,
                    beamsCreated,
                    floorsCreated,
                    wallsCreated,
                    foundationsCreated,
                    structuralLevels[structuralLevels.Count - 1].Name,
                    Environment.NewLine));
        }

        /// <summary>
        /// Crea una viga por cada tramo calculado en planta, referenciada al
        /// nivel indicado.
        /// </summary>
        private static int CrearVigasEnNivel(
            Document document,
            FamilySymbol beamType,
            Level level,
            IEnumerable<TramoPlanta> beamSegments)
        {
            int created = 0;
            foreach (TramoPlanta segment in beamSegments)
            {
                FamilyInstance beam = document.Create.NewFamilyInstance(
                    segment.CrearCurva(level.Elevation), beamType, level, StructuralType.Beam);
                if (beam == null)
                    throw new InvalidOperationException("Revit no pudo crear una viga.");
                created++;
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

        /// <summary>Lista niveles ordenados por elevación para el ComboBox inicial.</summary>
        private static IList<OpcionTipoEstructural> GetLevelOptions(Document document)
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(level => level.Elevation)
                .Select(level => new OpcionTipoEstructural
                {
                    UniqueId = level.UniqueId,
                    NombreVisible = String.Format(
                        CultureInfo.CurrentCulture,
                        "{0} ({1} mm)",
                        level.Name,
                        UnitUtils.ConvertFromInternalUnits(level.Elevation, UnitTypeId.Millimeters)
                            .ToString("0.###", CultureInfo.CurrentCulture))
                })
                .ToList();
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
        /// Lista tipos de muro básicos y muros cortina. Primero los básicos y
        /// después los cortina, con un prefijo para distinguirlos en el ComboBox.
        /// </summary>
        private static IList<OpcionTipoEstructural> GetWallTypeOptions(Document document)
        {
            return new FilteredElementCollector(document)
                .OfClass(typeof(WallType))
                .Cast<WallType>()
                .Where(IsSupportedWallKind)
                .OrderBy(wallType => wallType.Kind == WallKind.Curtain ? 1 : 0)
                .ThenBy(wallType => wallType.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(wallType => new OpcionTipoEstructural
                {
                    UniqueId = wallType.UniqueId,
                    NombreVisible = wallType.Kind == WallKind.Curtain
                        ? "Muro cortina: " + wallType.Name
                        : wallType.Name
                })
                .ToList();
        }

        private static bool IsSupportedWallKind(WallType wallType)
        {
            return wallType.Kind == WallKind.Basic || wallType.Kind == WallKind.Curtain;
        }

        /// <summary>Recupera el tipo de muro (básico o cortina) seleccionado en el panel.</summary>
        private static WallType ResolveWallType(Document document, string uniqueId)
        {
            if (String.IsNullOrWhiteSpace(uniqueId))
                return null;

            WallType wallType = document.GetElement(uniqueId) as WallType;
            return wallType != null && IsSupportedWallKind(wallType) ? wallType : null;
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

        /// <summary>
        /// Crea los límites de los módulos: cara exterior de columnas al inicio/fin
        /// y líneas de rejilla interiores como separaciones entre suelos.
        /// </summary>
        private static List<double> CreateFloorCellBoundaries(
            IList<double> gridPositions,
            double exteriorMinimum,
            double exteriorMaximum)
        {
            List<double> boundaries = new List<double> { exteriorMinimum };
            for (int index = 1; index < gridPositions.Count - 1; index++)
            {
                double interiorGrid = gridPositions[index];
                if (interiorGrid > boundaries[boundaries.Count - 1] + ToleranciaDuplicados
                    && interiorGrid < exteriorMaximum - ToleranciaDuplicados)
                {
                    boundaries.Add(interiorGrid);
                }
            }

            if (exteriorMaximum <= boundaries[boundaries.Count - 1] + ToleranciaDuplicados)
            {
                throw new InvalidOperationException(
                    "Las rejillas no definen módulos de suelo con ancho suficiente.");
            }

            boundaries.Add(exteriorMaximum);
            return boundaries;
        }

        /// <summary>Crea un perfil rectangular horizontal para un módulo de suelo.</summary>
        private static IList<CurveLoop> CreateFloorProfile(
            double minX,
            double minY,
            double maxX,
            double maxY,
            double elevation)
        {
            XYZ lowerLeft = new XYZ(minX, minY, elevation);
            XYZ lowerRight = new XYZ(maxX, minY, elevation);
            XYZ upperRight = new XYZ(maxX, maxY, elevation);
            XYZ upperLeft = new XYZ(minX, maxY, elevation);

            CurveLoop boundary = new CurveLoop();
            boundary.Append(Line.CreateBound(lowerLeft, lowerRight));
            boundary.Append(Line.CreateBound(lowerRight, upperRight));
            boundary.Append(Line.CreateBound(upperRight, upperLeft));
            boundary.Append(Line.CreateBound(upperLeft, lowerLeft));
            return new List<CurveLoop> { boundary };
        }

        /// <summary>Construye las cuatro líneas horizontales del perímetro de la huella.</summary>
        private static IList<Line> CreatePerimeterLines(ColumnFootprint footprint, double elevation)
        {
            XYZ lowerLeft = new XYZ(footprint.MinX, footprint.MinY, elevation);
            XYZ lowerRight = new XYZ(footprint.MaxX, footprint.MinY, elevation);
            XYZ upperRight = new XYZ(footprint.MaxX, footprint.MaxY, elevation);
            XYZ upperLeft = new XYZ(footprint.MinX, footprint.MaxY, elevation);

            return new List<Line>
            {
                Line.CreateBound(lowerLeft, lowerRight),
                Line.CreateBound(lowerRight, upperRight),
                Line.CreateBound(upperRight, upperLeft),
                Line.CreateBound(upperLeft, lowerLeft)
            };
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
