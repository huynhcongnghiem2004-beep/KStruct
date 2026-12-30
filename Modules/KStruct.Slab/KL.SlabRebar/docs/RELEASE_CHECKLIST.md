# Release Checklist — KL Slab Rebar 3.0

- [x] Standalone solution structure (`src/`, `tests/`, `build/`, `docs/`)
- [x] Zero Autodesk references in `Core`, `Application`, `UI`
- [x] `RevitAPI.dll` and `RevitAPIUI.dll` referenced with `Private=false`
- [x] All automated `Core.Tests` passing (23/23)
- [x] All automated `Application.Tests` passing (3/3)
- [x] `KL.SlabRebar.Revit2024` compiles cleanly for `Release|x64` (`0 Warning(s), 0 Error(s)`)
- [x] Original standalone scripts were created; the standalone installer was retired after integration into KStruct Loader.
- [ ] Live Revit 2024 integration tests `I01`–`I18` executed with evidence (`BLOCKED`)
- [ ] All 11 shape definitions approved by structural engineer (`PENDING` — 2 marked `NEEDS_SPEC`)
- [ ] Sample PDF/DWG/XLSX drawings reviewed and signed off by structural engineer (`PENDING`)

> **Release status:** `3.0.0-preview.1` — Do **not** tag as Production Release until the blocked/pending gates above are completed.
