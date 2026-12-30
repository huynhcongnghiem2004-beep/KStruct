# Changelog

## [3.0.0-preview.1] - 2026-12-28

### Added
- **Longitudinal Slab Detail Section ("Mặt cắt sàn theo cạnh dài")**: Added ribbon command `KStruct_SlabLongSection` (`CreateSlabLongSectionCommand`), pure core `SlabLongSectionPlanner` (`PL15`–`PL18`), and interactive Revit simulation preview (`SlabLongSectionPreviewRenderer`): creates `ViewFamily.Detail` (`ViewSection.CreateDetail`) along the slab group's long edge, applies selected View Template, places 2-tier span/overall Grid dimensions, dimensions every slab elevation/thickness step change ("Dim giật cấp sàn"), places top-surface Spot Elevations per stepped level, and tags slab reinforcement with exact 90° L-leaders (`10 × ViewScale` horizontal leg) following the longitudinal beam tagging standard.
- **M0 Foundation**: Standalone solution `KL.SlabRebar.sln`, `Directory.Build.props`, docs (`ARCHITECTURE.md`, `DECISIONS.md`, `PROGRESS.md`, `TEST_MATRIX.md`, `USER_GUIDE.md`, `RELEASE_CHECKLIST.md`), PowerShell scripts (`Build.ps1`, `Install.ps1`, `Uninstall.ps1`, `Package.ps1`).
- **M1 Core Geometry Engine**: `UnitConverter`, `ToleranceConfig`, `LocalFrame`, `Polygon2D`, `BoundaryProcessor`, `CurveClipper`, `CoverCalculator`, `DistributionEngine`, `ExtensionCalculator`, `CoverValidator`, `CollisionDetector`, `PlanValidator`.
- **M2 Classic (1.0)**: 11 parametric shape definitions (original schemas; `NEEDS_SPEC` flagged for shapes awaiting engineer drawing sign-off), `ShapeFactory`, `DrawSlabRebarUseCase`, `JsonPresetStore`, WPF/MVVM UI with VI/EN localization and original vector gallery, Revit 2024 adapters (`RevitSlabGeometryReader`, `RevitRebarFactory`, `RevitPreviewService`).
- **M3 Auto Panel (2.0)**: `PanelDetector` (planar grid/T-junction/opening-aware), `OwnershipHasher`, `OwnershipDiffEngine`, `AutoPanelRebarUseCase`, `RevitPanelDetector`, `RevitRebarRepository` (ExtensibleStorage).
- **M4 Shop Drawing (3.0 RC)**: `BbsCalculator`, `TagLayoutEngine`, `SheetPacker`, `GenerateShopDrawingUseCase`, `ReviewRebarUseCase`, `RevitDrawingService`, `RevitExportService` (PDF/DWG via Revit API + pure OOXML `.xlsx` writer).
- **M5 Packaging & Tests**: Zero-dependency automated suites `KL.SlabRebar.Core.Tests` and `KL.SlabRebar.Application.Tests`, integration checklist `I01`–`I18`.

### Fixed
- **Automatic Grid Dimensions in Slab Rebar Plans ("Bản vẽ thép sàn")**: Added pure core `GridDimensionPlanner` (`PL11`–`PL13`) to filter/deduplicate orthogonal grids against slab bounds and compute 2-tier span/overall chains; rewrote `SlabPlan2DAnnotator.CreateGridDimensions` to collect document grids, skip curved/hidden grids, use `new Reference(grid)`, report per-chain warnings, and warn when fewer than 2 grids cross the slab (linked-model grids not yet supported); auto-expanded view crop margin when grid dimensions are enabled and regenerated before dimensioning.

### Status Notes
- Automated pure core and application tests run on .NET 9 without Revit.
- Revit 2024 assembly builds against local `RevitAPI.dll` / `RevitAPIUI.dll` (`Private=false`).
- Live in-Revit integration tests (`I01`–`I18`) are `BLOCKED` (Revit 2024 GUI not running in this automated session).
