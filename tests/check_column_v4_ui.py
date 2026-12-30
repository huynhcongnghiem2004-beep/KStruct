#!/usr/bin/env python3
"""Static safety checks for the KStruct Column V4 WPF 3-tab DataGrid layout.

Run from repository root: python tests/check_column_v4_ui.py
Does not replace a Windows/MSBuild or Revit 2024 runtime test.
"""
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
XAML = ROOT / "Modules/KStruct.Column/ColumnRebarPro/V3/ColumnRebarV3Window.xaml"
CS = ROOT / "Modules/KStruct.Column/ColumnRebarPro/V3/ColumnRebarV3Window.xaml.cs"
ns = {"w": "http://schemas.microsoft.com/winfx/2006/xaml/presentation"}
xns = "{http://schemas.microsoft.com/winfx/2006/xaml}Name"


def main():
    tree = ET.parse(XAML)
    root = tree.getroot()
    text = XAML.read_text(encoding="utf-8")
    code = CS.read_text(encoding="utf-8")

    main = next(t for t in root.iter(f"{{{ns['w']}}}TabControl") if t.get(xns) == "MainTabs")
    tabs = [t.attrib.get("Header", "") for t in main.findall("w:TabItem", ns)]
    expected = [
        "1. THÉP DỌC & ĐAI",
        "2. NEO & NỐI TẦNG",
        "3. BẢN VẼ TRIỂN KHAI",
    ]
    assert tabs == expected, f"Unexpected tab order: {tabs}"

    names = [e.attrib[xns] for e in root.iter() if xns in e.attrib]
    assert len(names) == len(set(names)), "Duplicate WPF x:Name"
    for required_name in (
        "FloorList", "DeploymentHost", "OverwriteCheck",
        "SectionCanvas", "LongSectionCanvas", "AnchorageElevationCanvas",
        "FoundationCanvas", "SpliceDetailCanvas", "RoofDetailCanvas", "DrawingPreviewCanvas",
    ):
        assert required_name in names, f"Missing required WPF control: {required_name}"

    floor_grid = next(
        (e for e in root.iter(f"{{{ns['w']}}}DataGrid") if e.get(xns) == "FloorList"),
        None,
    )
    assert floor_grid is not None, "FloorList must be a multi-floor editable DataGrid"
    assert floor_grid.attrib.get("SelectionMode") == "Extended", "FloorList must support multi-row selection"

    for key in ("KStructNavy", "KStructEarth", "KStructCream"):
        assert key in text, f"Missing color resource: {key}"

    # WPF BrushConverter does not accept the SVG-style token "None".
    invalid_brushes = re.findall(
        r'\b(?:Fill|Stroke|Background|Foreground|BorderBrush)="None"', text)
    assert not invalid_brushes, "Invalid WPF Brush value None; use Transparent"
    for brush in re.findall(
        r'\b(?:Fill|Stroke|Background|Foreground|BorderBrush)="(#[^"]+)"', text):
        assert re.fullmatch(r"#[0-9A-Fa-f]{3,4}|#[0-9A-Fa-f]{6}|#[0-9A-Fa-f]{8}", brush), (
            f"Invalid hexadecimal WPF brush: {brush}")

    # Dynamic previews must stay connected to the renderer.
    dynamic = (ROOT / "Modules/KStruct.Column/ColumnRebarPro/V3/V4DynamicPreviews.cs").read_text(encoding="utf-8")
    for canvas in ("SpliceDetailCanvas", "RoofDetailCanvas", "DrawingPreviewCanvas"):
        assert canvas in dynamic, f"Preview not connected to renderer: {canvas}"
    for required in (
        "DrawSpliceDynamicPreview()",
        "DrawRoofDynamicPreview()",
        "DrawDrawingDynamicPreview()",
    ):
        assert required in dynamic, f"Missing preview draw method: {required}"
    assert "DrawV4DynamicPreviews();" in code
    assert 'SizeChanged="DynamicPreview_SizeChanged"' in text
    assert "Preview-only WPF drawings" in dynamic

    handlers = set(re.findall(
        r'\b(?:Click|Checked|Unchecked|SelectionChanged|LostFocus|SizeChanged)="([A-Za-z_]\w*)"',
        text))
    missing = sorted(h for h in handlers if not re.search(r'\b' + re.escape(h) + r'\s*\(', code))
    assert not missing, f"XAML handlers missing from code-behind: {missing}"
    print("PASS: 3-tab DataGrid layout, unique names, previews, palette, and handler references verified.")
    print("NOT VERIFIED: .NET compilation, actual Revit transactions, geometry, visual parity, V5 integration")


if __name__ == "__main__":
    try:
        main()
    except (AssertionError, ET.ParseError, OSError) as exc:
        print(f"FAIL: {exc}", file=sys.stderr)
        sys.exit(1)
