# Revit 2024 Integration Test Suite (I01–I18)

**Status:** `BLOCKED` — Automated CLI session has no running Revit 2024 GUI instance.

Run these tests manually on Windows with Autodesk Revit 2024 and record actual element IDs, screenshots, build hash, and PASS/FAIL results in `docs/TEST_MATRIX.md`:

- **I01**: Launch Revit 2024 through the KStruct Loader entry point; verify the Slab module registers its commands without a separate KL.SlabRebar `.addin`.
- **I02**: Pick Floor/points, cancel mid-command, select invalid host, confirm preview leaves no permanent elements.
- **I03**: Rectangular slab, `MaxSpacing` & `NumberWithSpacing`, verify Quantity, shape, type, orientation, actual cover in section view.
- **I04**: L-shape, single hole, multiple holes, angled edge; verify no bars bridge openings or violate cover.
- **I05**: Each approved shape, bend/hook, EL1/EL2 extensions.
- **I06**: Dual-direction layers (`BottomX/Y`, `TopX/Y`); inspect clear gap and collisions in section view.
- **I07**: Transaction rollback on cancel/error; Ctrl+Z undo leaves model clean.
- **I08**: Unsupported non-planar / shape-edited slab blocked with clear message.
- **I09**: AutoPanel multi-bay floor, manual split/merge/skip overrides.
- **I10**: Idempotent rerun: zero duplicates; geometry/config change triggers expected diff.
- **I11**: Manual rebar & annotations preserved during updates.
- **I12**: Multi-role plans, view templates, presentation modes without altering Quantity.
- **I13**: Native tag/dim referencing real Rebar; review overlap warnings.
- **I14**: Section/detail views, sheet layout with zero clipping and unique sheet numbers.
- **I15**: BBS matches native Revit quantities without double counting.
- **I16**: PDF, DWG, XLSX export files exist and open cleanly.
- **I17**: Drawing update avoids duplicates; close/reopen `.rvt` retains ExtensibleStorage metadata.
- **I18**: Real project copy test, performance measurement, engineer sign-off.
