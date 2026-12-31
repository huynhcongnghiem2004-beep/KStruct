from pathlib import Path

root = Path(__file__).resolve().parents[1]
layout = (root / 'Modules/KStruct.Column/ColumnRebarPro/V3/V3DrawingLayout.cs').read_text(encoding='utf-8-sig')
stack = layout.split('private List<ElementId> BuildStack(', 1)[1].split('private void InspectCompleteSheetLayout(', 1)[0]
for forbidden in ('View3D', 'CreateIsometric', 'ThreeDimensional', 'rebar3D'):
    assert forbidden not in stack, forbidden
for required in ('Section(doc,overview,"Long"', 'Section(doc,w,"Cross"', 'sections.Add(cross)', 'PlaceStack(doc,sheet,longitudinal,sections)', 'V4SheetOwnership.Stamp(doc, sheet, works)'):
    assert required in stack, required
assert 'CreateIsometric' in (root / 'Modules/KStruct.Column/ColumnRebarPro/V3/V3AnchorModelView.cs').read_text(encoding='utf-8-sig')
print('PASS: column sheets use 2D sections; independent anchor preview retained')
