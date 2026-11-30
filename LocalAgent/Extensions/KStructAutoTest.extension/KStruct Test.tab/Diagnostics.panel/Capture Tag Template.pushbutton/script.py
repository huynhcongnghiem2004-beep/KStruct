# -*- coding: utf-8 -*-
"""Capture selected Rebar Tags without modifying the project."""
import os
import json
import traceback
from datetime import datetime
from pyrevit import revit, DB, forms

def xyz(p):
    return [p.X, p.Y, p.Z]

def paper(view, p, origin):
    d = p-origin
    return [d.DotProduct(axis.Normalize())*304.8/view.Scale
            for axis in (view.RightDirection, view.UpDirection, view.ViewDirection)]

def capture(doc, tag):
    view = doc.GetElement(tag.OwnerViewId)
    symbol = doc.GetElement(tag.GetTypeId())
    h = tag.TagHeadPosition
    item = {"tag_id": str(tag.Id.Value), "family": symbol.FamilyName,
            "type": type_name(symbol), "type_id": str(symbol.Id.Value),
            "orientation": str(tag.TagOrientation), "has_leader": bool(tag.HasLeader),
            "end_condition": str(tag.LeaderEndCondition) if tag.HasLeader else None,
            "view": {"id": str(view.Id.Value), "type": str(view.ViewType),
                     "scale": view.Scale, "origin_ft": xyz(view.Origin),
                     "right": xyz(view.RightDirection), "up": xyz(view.UpDirection),
                     "normal": xyz(view.ViewDirection)},
            "head_ft": xyz(h), "references": []}
    for ref in tag.GetTaggedReferences():
        row = {"element_id": str(ref.ElementId.Value),
               "linked_element_id": str(ref.LinkedElementId.Value)}
        try:
            row["stable_reference"] = ref.ConvertToStableRepresentation(doc)
        except Exception as ex:
            row["reference_error"] = str(ex)
        if tag.HasLeader:
            try:
                try:
                    row["leader_visible"] = bool(tag.IsLeaderVisible(ref))
                except Exception as ex:
                    row["visibility_error"] = str(ex)
                row["has_elbow"] = bool(tag.HasLeaderElbow(ref))
                if row["has_elbow"]:
                    b = tag.GetLeaderElbow(ref)
                    row["elbow_ft"] = xyz(b)
                if tag.LeaderEndCondition == DB.LeaderEndCondition.Free:
                    a = tag.GetLeaderEnd(ref)
                    row["end_ft"] = xyz(a)
                    row["head_offset_paper_mm"] = paper(view,h,a)
                    if row["has_elbow"]:
                        row["elbow_offset_paper_mm"] = paper(view,b,a)
            except Exception as ex:
                row["geometry_error"] = str(ex)
        item["references"].append(row)
    return item

def type_name(symbol):
    # IronPython may not expose the inherited Element.Name getter on ElementType.
    p = symbol.get_Parameter(DB.BuiltInParameter.SYMBOL_NAME_PARAM)
    if p is not None:
        value = p.AsString()
        if value:
            return value
    return DB.Element.Name.GetValue(symbol)


def main():
    doc = revit.doc
    if doc is None or str(doc.Application.VersionNumber) != "2024" or doc.IsFamilyDocument:
        forms.alert("Open a Revit 2024 project.")
        return
    tags = [doc.GetElement(i) for i in revit.uidoc.Selection.GetElementIds()]
    tags = [t for t in tags if isinstance(t, DB.IndependentTag) and t.Category
            and t.Category.Id.Value == int(DB.BuiltInCategory.OST_RebarTags)]
    if not tags:
        forms.alert("Select existing Rebar Tags first.")
        return
    report = {"schema": 1, "kind": "kstruct-tag-template", "revit_version": "2024",
              "units": {"xyz": "internal feet", "offsets": "paper millimetres"},
              "tags": [], "errors": []}
    for t in tags:
        try:
            report["tags"].append(capture(doc,t))
        except Exception as ex:
            report["errors"].append({"tag_id": str(t.Id.Value), "error": str(ex), "traceback": traceback.format_exc()})
    root = r"C:\KStructAgent\TestResults"
    if not os.path.isdir(root):
        os.makedirs(root)
    path = os.path.join(root, "tag-template-" + datetime.utcnow().strftime("%Y%m%d-%H%M%S-%f") + ".json")
    with open(path, "w") as f:
        json.dump(report,f,indent=2)
    forms.alert("Captured: {0}; errors: {1}\n{2}".format(len(report["tags"]),len(report["errors"]),path),
                title="KStruct Tag Template")
main()
