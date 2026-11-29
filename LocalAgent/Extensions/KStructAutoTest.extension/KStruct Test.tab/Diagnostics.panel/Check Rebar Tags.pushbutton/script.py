# -*- coding: utf-8 -*-
"""Read-only Revit runtime diagnostics for selected rebar tags."""
import os
import json
import traceback
from datetime import datetime
from System import Object
from pyrevit import revit, DB, forms

doc = revit.doc
uidoc = revit.uidoc
root = r"C:\KStructAgent\TestResults"
report = {"schema": 1, "test": "rebar-tag-readonly", "utc": datetime.utcnow().isoformat() + "Z", "results": []}
def add(name, status, detail):
    report["results"].append({"test": name, "status": status, "detail": detail})

def run():
    if doc is None or uidoc is None:
        add("active_document", "SKIP", "Open a disposable Revit model.")
        return
    report["revit_version"] = str(doc.Application.VersionNumber)
    if report["revit_version"] != "2024":
        add("version", "SKIP", "Requires Revit 2024.")
        return
    tags = []
    for eid in uidoc.Selection.GetElementIds():
        el = doc.GetElement(eid)
        if isinstance(el, DB.IndependentTag) and el.Category and el.Category.Id.Value == int(DB.BuiltInCategory.OST_RebarTags):
            tags.append(el)
    if not tags:
        add("selection", "SKIP", "Select at least one existing rebar tag.")
        return
    for tag in tags:
        label = str(tag.Id.Value)
        try:
            same = doc.Equals(tag.Document)
            add(label + ":document_identity", "PASS" if same else "FAIL",
                {"equals": bool(same), "reference_equals": bool(Object.ReferenceEquals(doc, tag.Document))})
            view = doc.GetElement(tag.OwnerViewId)
            if not isinstance(view, DB.View) or not tag.HasLeader or tag.LeaderEndCondition != DB.LeaderEndCondition.Free:
                add(label + ":leader", "SKIP", "Not a Free End leader in a valid view.")
                continue
            for i, ref in enumerate(tag.GetTaggedReferences()):
                name = label + ":leader:" + str(i)
                try:
                    a = tag.GetLeaderEnd(ref)
                    h = tag.TagHeadPosition
                    right = view.RightDirection.Normalize()
                    up = view.UpDirection.Normalize()
                    tol = 1e-6
                    if tag.HasLeaderElbow(ref):
                        b = tag.GetLeaderElbow(ref)
                        du = abs((b-a).DotProduct(right))
                        dv = abs((h-b).DotProduct(up))
                        ok = du <= tol and dv <= tol
                        add(name, "PASS" if ok else "FAIL", {"layout": "orthogonal", "first_horizontal_error_ft": du, "last_vertical_error_ft": dv})
                    else:
                        dv = abs((h-a).DotProduct(up))
                        add(name, "PASS" if dv <= tol else "FAIL", {"layout": "straight_horizontal", "vertical_error_ft": dv})
                except Exception as ex:
                    add(name, "ERROR", str(ex))
        except Exception as ex:
            add(label, "ERROR", str(ex))

try:
    run()
except Exception:
    add("runner", "ERROR", traceback.format_exc())
if not os.path.isdir(root):
    os.makedirs(root)
path = os.path.join(root, "rebar-tag-" + datetime.utcnow().strftime("%Y%m%d-%H%M%S-%f") + ".json")
with open(path, "w") as f:
    json.dump(report, f, indent=2)
forms.alert("Diagnostic saved:\n" + path, title="KStruct AutoTest")
