# Progress — KL Slab Rebar Plans ("Bản vẽ thép sàn")

**Note:** `KL_Slab_Rebar_Plans_AI_AGENT_PROMPT.md` was not present in `d:\SDK_HD\KStruct`. Implementation covers every requirement supplied directly in the user prompt and integrates into `KL.SlabRebar 3.0` (`ShopDrawingCommand` / ribbon button `Bản vẽ thép sàn`).

- [x] **P0** Audit existing repo, reference BIMSpeed public docs, confirm Shop Drawing integration point
- [x] **P1** `SlabRebarClassifier` + DTOs (Bottom / Top / Hat / Opening / Unclassified; read-only, zero geometry change)
- [x] **P2** `SlabRebarPlanBuilder` (per-level/layer views, `TagLayoutEngine`, `SheetPacker`, idempotent ownership keys)
- [x] **P3** WPF MVVM UI (`SlabRebarPlansViewModel`, `SlabRebarPlansWindow.xaml`) — KL STRUCTURE branding, Preview, Progress, Cancel
- [x] **P4** `RevitSlabRebarPlansService` (View Template, Scale, Crop, View Range, `Rebar.SetPresentationMode`, Tag/MRA, Sheets, preserve manual annotations, `TransactionGroup` rollback/undo)
- [x] **P5** Wired into `ShopDrawingCommand` + renamed ribbon button to `Bản vẽ thép sàn`
- [x] **P6** Automated tests `PL01`–`PL04`, solution & `KStruct.dll` Debug build (live Revit 2024 GUI verification pending)
- [x] **P7** Automatic grid dimensions (`GridDimensionPlanner`, `new Reference(grid)`, slab-extent filtering, auto crop expansion, annotation crop off, warnings) with unit tests `PL11`–`PL13`
