# Design Decisions & Open Questions

## Decisions

| ID | Decision | Rationale |
|---|---|---|
| D01 | Place standalone solution under `Modules/KStruct.Slab/KL.SlabRebar/` inside `KStruct` repo on branch `feat/kl-slab-rebar-3.0`. | Respects existing KStruct codebase and CI checks while avoiding a nested git repository. |
| D02 | Zero external NuGet dependencies for `Core`, `Application`, `Tests`, and `.xlsx` export. | Ensures deterministic, offline, fast builds/tests and zero unverified third-party license risk. `.xlsx` uses standard OOXML via `System.IO.Compression.ZipArchive`. |
| D03 | Default extension rounding policy is `Nearest` with configurable `RoundingStepMm` (default 50 mm). | Matches spec recommendation for preview/demo; marked for engineer confirmation before structural release. |
| D04 | Clear cover uses `ModelDiameterMm` (fallback `NominalDiameterMm` only when model diameter not set). | Prevents understated cover from nominal vs deformed bar OD difference. |
| D05 | `ClipToSlab = false` still validates containment/cover against host envelope. | Spec section 4.2 explicitly prohibits placing unvalidated bars outside host. |
| D06 | Shapes without approved engineer drawings are marked `NEEDS_SPEC` (`IsApproved = false`) and flagged in UI/validation. | Spec section 4.7 forbids silently treating placeholder curves as approved structural shapes. |
| D07 | Steel mass calculation uses configurable `DensityKgPerM3` (default `7850 kg/m³`) and explicitly tags mass as estimated. | Spec section 7.3 prohibits assuming material density without documenting the assumption. |
| D08 | Pure Core polygon offset handles convex/concave polygons with robust edge-intersection miter limiting and collapse detection. | For arbitrary curved/self-intersecting production slabs, add a pinned licensed clipper (e.g., Clipper2) after architectural review. |

## Open Questions (Pending Engineer / User Confirmation)

1. Revit 2024 exact build number and project unit system?
2. Approved drawings for all 11 Classic shapes (exact L1/L2, EL1/EL2, bend radii, hook orientations)?
3. Company families for rebar tag, title block, view templates, and shared parameters?
4. Bar Mark numbering convention, rounding step, and `D/a` label format (max design spacing vs actual spacing)?
5. Support policy for sloped/variable-thickness slabs and anchorage across beams/columns?
6. Approved test `.rvt` fixtures and acceptance criteria for Gate 1.0/2.0/3.0?
7. Final UI branding colors and default language (currently VI default, EN switchable).
