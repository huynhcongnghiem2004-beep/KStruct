# Test Matrix — KL Slab Rebar 3.0

## Automated Pure Core & Application Tests (Release, .NET 9.0.319)

**Result:** Core **23 PASSED / 0 FAILED** | Application **3 PASSED / 0 FAILED**

| ID | Case | Status | Evidence |
|---|---|---|---|
| G01 | Rectangle 5000×4000, side cover 25, d=12 → inset 31, len 4938, spread 3938 | PASS | `KL.SlabRebar.Core.Tests` |
| G02 | MaxSpacing W=3938, a=200 → N=21, actual 196.9 mm | PASS | `KL.SlabRebar.Core.Tests` |
| G03 | NumberWithSpacing W=3938, a=200 → N=20, Wset=3800, remainder 138 mm | PASS | `KL.SlabRebar.Core.Tests` |
| G04 | W=0, a≤0, duplicate points → single/invalid, no divide-by-zero | PASS | `KL.SlabRebar.Core.Tests` |
| G05 | W exact multiple of a; floating boundary | PASS | `KL.SlabRebar.Core.Tests` |
| G06 | Slab H=150, d12, cover 25 → bottom 31 mm, top 119 mm from bottom | PASS | `KL.SlabRebar.Core.Tests` |
| G07 | Reversed u/v, rotated angle | PASS | `KL.SlabRebar.Core.Tests` |
| G08 | L-shape concave polygon clipping | PASS | `KL.SlabRebar.Core.Tests` |
| G09 | Opening cuts scanline into 2 segments with cover | PASS | `KL.SlabRebar.Core.Tests` |
| G10 | Multiple holes, tangent, sliver handling | PASS | `KL.SlabRebar.Core.Tests` |
| G11 | Offset collapse & self-intersecting loop diagnostics | PASS | `KL.SlabRebar.Core.Tests` (2 bugs caught & fixed) |
| G12 | Arc-based boundary tessellation within tolerance | PASS | `KL.SlabRebar.Core.Tests` |
| E01 | Span 4000/5000, L/4 → EL 1000/1250 | PASS | `KL.SlabRebar.Core.Tests` |
| E02 | Span 4000/5000, L/5 → EL 800/1000 | PASS | `KL.SlabRebar.Core.Tests` |
| E03 | Rounding policy/step & explicit mode | PASS | `KL.SlabRebar.Core.Tests` |
| S01 | Shape catalog (11 keys), curve gen & reversal | PASS | `KL.SlabRebar.Core.Tests` |
| S02 | Missing/invalid shape params & `NEEDS_SPEC` rejected | PASS | `KL.SlabRebar.Core.Tests` |
| U01 | mm ↔ feet round-trip within tolerance | PASS | `KL.SlabRebar.Core.Tests` |
| O01 | Ownership hash & idempotent diff preserving manual bars | PASS | `KL.SlabRebar.Core.Tests` |
| P01 | Grid panel detection & T-junction | PASS | `KL.SlabRebar.Core.Tests` |
| D01 | BBS grouping, varying-length, mass estimate | PASS | `KL.SlabRebar.Core.Tests` |
| D02 | Tag layout non-overlap & ReviewRequired | PASS | `KL.SlabRebar.Core.Tests` |
| D03 | Sheet packing no overlap | PASS | `KL.SlabRebar.Core.Tests` |
| PL11 | `GridDimensionPlanner` 4×3 grid → 8 chains (2-tier, 4 sides) & `RequiredCropMarginMm(50) == 1350` | PASS | `KL.SlabRebar.Core.Tests` |
| PL12 | `GridDimensionPlanner` filters far/duplicate/out-of-extent grids & 2-grid tier-1 only | PASS | `KL.SlabRebar.Core.Tests` |
| PL13 | `GridDimensionPlanner` respects `AllFourSides = false` (Bottom + Left only) | PASS | `KL.SlabRebar.Core.Tests` |
| PL14 | `GridDimensionPlanner` captures outer building grids & anchors outside grid bounds | PASS | `KL.SlabRebar.Core.Tests` |
| PL15 | `SlabLongSectionPlanner` detects long-edge cut axis aligned with project grids | PASS | `KL.SlabRebar.Core.Tests` |
| PL16 | `SlabLongSectionPlanner` dimensions stepped slab transitions (`giật cấp`) & coplanar deduplication | PASS | `KL.SlabRebar.Core.Tests` |
| PL17 | `SlabLongSectionPlanner` plans 2-tier section grid dims & per-step Spot Elevations | PASS | `KL.SlabRebar.Core.Tests` |
| PL18 | `SlabLongSectionPlanner` plans 90° L-leader (`10×Scale`) rebar tags dodging grids & steps | PASS | `KL.SlabRebar.Core.Tests` |
| A01 | DrawSlabRebarUseCase end-to-end (in-memory adapters) | PASS | `KL.SlabRebar.Application.Tests` |
| A02 | AutoPanelRebarUseCase idempotency & manual preservation | PASS | `KL.SlabRebar.Application.Tests` |
| A03 | GenerateShopDrawingUseCase BBS + real `.xlsx` export | PASS | `KL.SlabRebar.Application.Tests` |

## Revit 2024 Integration Tests (Manual / Live Session Required)

| ID | Case | Status | Reason |
|---|---|---|---|
| I01–I18 | Live Revit 2024 integration suite | BLOCKED | Revit 2024 GUI is not running in this automated session. Run checklist in `tests/KL.SlabRebar.Revit2024.Integration/README.md`. |
