# Architecture — KL Slab Rebar 3.0

## Layers

1. **KL.SlabRebar.Core** (`netstandard2.0`, zero Autodesk dependency)
   - `Units/`: `UnitConverter` (mm ↔ feet via exact `0.3048 m/ft`), `ToleranceConfig`.
   - `Models/`: Immutable/validated DTOs (`SlabGeometryDto`, `BarSpec`, `LayoutRegion`, `RebarPlan`, `OwnershipMetadata`, `ReviewResult`, `PanelDto`, `ShopDrawingDto`, `BbsRow`).
   - `Geometry/`: `LocalFrame`, `Polygon2D`, `BoundaryProcessor` (outer/hole nesting, CCW/CW normalization, self-intersection check), `CurveClipper` (Cohen-Sutherland/scanline interval clipping against outer minus holes), `CoverCalculator` (clear cover + model diameter + multi-layer elevation), `PanelDetector` (planar grid/support subdivision).
   - `Shapes/`: `ShapeCatalog` (11 keys, `NEEDS_SPEC` markers where engineer sign-off is pending), `ShapeFactory`, `ExtensionCalculator` (`L/k` with `Nearest`/`Ceil`/`Floor` rounding).
   - `Distribution/`: `DistributionEngine` (`MaxSpacing`, `NumberWithSpacing`, anchor `Start`/`Center`/`End`).
   - `Ownership/`: `OwnershipHasher` (SHA-256 config/geometry hashes), `OwnershipDiffEngine` (idempotent diff preserving manual bars).
   - `Validation/`: `CoverValidator`, `CollisionDetector`, `PlanValidator`.
   - `Documentation/`: `BbsCalculator`, `TagLayoutEngine` (deterministic non-overlapping offsets in paper mm scaled to view), `SheetPacker`.

2. **KL.SlabRebar.Application** (`netstandard2.0`, zero Autodesk dependency)
   - `Ports/`: Interfaces (`ISlabGeometryReader`, `IBoundaryProcessor`, `ICurveClipper`, `IShapeFactory`, `IDistributionEngine`, `ICoverValidator`, `IRebarFactory`, `IRebarRepository`, `IPanelDetector`, `IPreviewService`, `IDrawingService`, `IExportService`, `IPluginLogger`, `IPresetStore`).
   - `UseCases/`: `DrawSlabRebarUseCase`, `AutoPanelRebarUseCase`, `ReviewRebarUseCase`, `GenerateShopDrawingUseCase`.
   - `Services/`: `JsonPresetStore`, `FilePluginLogger`, `PluginConfig`.

3. **KL.SlabRebar.UI** (`net48`, WPF + MVVM)
   - `Themes/KLTheme.xaml`: Original dark/light-neutral engineering theme for KL STRUCTURE.
   - `Controls/ShapeGalleryPreview.cs`: Original programmatic vector diagrams.
   - `ViewModels/` & `Views/`: `SlabRebar`, `PanelManager`, `Review`, `ShopDrawing`, `Settings`.
   - No Autodesk references; communicates strictly via view models and async callbacks.

4. **KL.SlabRebar.Revit2024** (`net48`, x64)
   - References `RevitAPI.dll` and `RevitAPIUI.dll` with `Private=false`.
   - `App.cs`: Registers Ribbon tab `KL STRUCTURE`.
   - `Commands/ExternalEventRunner.cs`: Marshals modeless WPF actions into valid Revit API context.
   - Adapters implementing Application ports: `RevitSlabGeometryReader`, `RevitRebarFactory`, `RevitRebarRepository`, `RevitPreviewService`, `RevitPanelDetector`, `RevitDrawingService`, `RevitExportService`.

## Coordinate & Unit Boundary

- Internal Revit API units (feet) are converted **exclusively** inside `KL.SlabRebar.Revit2024` using `UnitUtils.ConvertFromInternalUnits` / `ConvertToInternalUnits` (matching `UnitConverter` constants verified by test `U01`).
- `Core`, `Application`, and `UI` operate exclusively in **mm**, **m**, **mm²**, **kg**.

## Ownership & Safety

- Fixed ExtensibleStorage schema GUID: `8F2D6B4A-1C3E-4A9B-9E71-3F5D2A8C6001` (v1).
- Every plugin-created Rebar stores `PluginManaged`, `PluginVersion`, `HostUid`, `PanelId`, `Role`, `LogicalGroupId`, `ConfigHash`, `GeometryHash`, `GenerationRunId`.
- Elements without verified ownership are **never** modified or deleted.
