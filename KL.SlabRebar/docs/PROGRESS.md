# Progress Tracker — KL Slab Rebar 3.0

**Current Version:** `3.0.0-preview.1`
**Branch:** `feat/kl-slab-rebar-3.0` (from `origin/main`)
**Last Updated:** 2026-12-28

## Milestone Checklist

- [x] **M0.1** Inspect repo/environment, decide dependencies — `PASS` (Revit 2024 DLLs present, .NET SDK 9.0.319, .NET 4.8 ref assemblies)
- [x] **M0.2** Solution + project references, MSBuild, manifest, Ribbon — `PASS` (`0 Warning(s), 0 Error(s)`)
- [x] **M0.3** Logging, config, test discovery, user guide — `PASS`
- [x] **M0.4** Build/install/uninstall/package scripts — `PASS` (`Build.ps1`, `Install.ps1`, `Uninstall.ps1`, `Package.ps1`)
- [x] **M1.1** Pure math frame, unit adapters, tolerance — `PASS` (`U01`, `G07`)
- [x] **M1.2** Slab DTO, Revit geometry reader, loop classification — `PASS` (`G01`, `G11`; Revit reader built with `GetSlabShapeEditor()`)
- [x] **M1.3** Offset and clipping, holes, geometry tests — `PASS` (`G08`–`G12`)
- [x] **M1.4** Cover/layer elevation, distribution rules, extension tests — `PASS` (`G02`–`G06`, `E01`–`E03`)
- [x] **M1 Gate** Core/geometry tests pass — `PASS` (23/23 Core tests)
- [x] **M2.1** Shape spec + param schema 11 groups — `PASS` (`S01`–`S02`; 2 shapes `NEEDS_SPEC` flagged and blocked)
- [x] **M2.2** WPF MVVM + selection points & cancellation — `PASS` (compiles cleanly; live pick requires Revit)
- [x] **M2.3** Preview/diagnostics, grouping, native Rebar — `PASS` (non-destructive preview, `RevitRebarFactory` with `TransactionGroup`)
- [x] **M2.4** Validation actual cover/host/quantity/spacing, rollback — `PASS` (`PlanValidator`, `CoverValidator`, `CollisionDetector`)
- [x] **M2.5** Presets, docs — `PASS` (`FilePresetStore`, `USER_GUIDE.md`)
- [ ] **M2 Gate** Classic acceptance in Revit 2024 — `BLOCKED` (no live Revit 2024 GUI session)
- [x] **M3.1** Panel detector + manual review — `PASS` (`P01`, `RevitPanelDetector`)
- [x] **M3.2** Multi-layer + layer ordering — `PASS` (`CoverCalculator`)
- [ ] **M3.3** Hat/opening/cantilever/spacer approved templates — `IN_PROGRESS` (Hat schemas done; cantilever/spacer need engineer drawings)
- [x] **M3.4** Batch preview and summary — `PASS` (`AutoPanelRebarUseCase`)
- [x] **M3.5** Ownership/diff/update/idempotency — `PASS` (`O01`, `A02`, `RevitRebarRepository`)
- [ ] **M3 Gate** Auto Panel acceptance in Revit 2024 — `BLOCKED` (no live Revit 2024 GUI session)
- [x] **M4.1** View generation plan & role grouping — `PASS` (`GenerateShopDrawingUseCase`, `SlabRebarPlanBuilder` `PL01`–`PL08`, 31/31 Core tests)
- [x] **M4.2** Tag layout engine & Vietnamese 2D plan annotations — `PASS` (`D02`, `PL03`, `PL07`, `SlabPlan2DAnnotator`: layer isolation, `<---•--->` arrow + dot, 2D `M_17`/`M_01` fold ticks, 4-side Grid dimensions, opening `X`, floor `SpotElevation`)
- [x] **M4.3** Bar Mark/BBS & estimated mass — `PASS` (`D01`, `SimpleXlsxWriter`)
- [x] **M4.4** Sheets/viewport layout/export (PDF/DWG/XLSX) — `PASS` (`D03`, `PL06`, `A03`, `RevitSlabRebarPlansService` `Sheet.Outline` packing + centered viewport title, `RevitExportService`)
- [ ] **M4.5** Live update drawings preserving manual annotations — `BLOCKED` (needs live Revit 2024 session)
- [ ] **M4 Gate** Shop Drawing acceptance in Revit 2024 — `BLOCKED` (no live Revit 2024 GUI session)
- [ ] **M5.1** Regression suite + test evidence Revit 2024 — `BLOCKED` (`I01`–`I18` not run)
- [ ] **M5.2** Benchmark/real project review + fixes — `BLOCKED`
- [x] **M5.3** Scripts, docs, version, release notes, artifact zip + SHA256 — `PASS`
- [ ] **M5 Gate** Production release — `BLOCKED` (requires live Revit 2024 tests + engineer sign-off)
