# -*- coding: utf-8 -*-
"""Reproduce a compatible single-reference Free End tag using a picked anchor."""
import os
import json
import math
from pyrevit import revit, DB, forms
from Autodesk.Revit.UI.Selection import ObjectType
from Autodesk.Revit.Exceptions import OperationCanceledException

def offset(view, values):
    if len(values) != 3 or any(math.isnan(float(x)) or math.isinf(float(x)) for x in values):
        raise ValueError("Invalid paper offset")
    if abs(values[2]) > 0.001:
        raise ValueError("Out-of-plane template not supported")
    return (view.RightDirection.Normalize()*float(values[0]) +
            view.UpDirection.Normalize()*float(values[1]))*(view.Scale/304.8)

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
    ui = revit.uidoc
    if doc is None or ui is None or doc.IsFamilyDocument or str(doc.Application.VersionNumber) != "2024":
        forms.alert("Open a Revit 2024 project.")
        return
    path = forms.pick_file(file_ext="json", init_dir=r"C:\KStructAgent\TestResults")
    if not path:
        return
    tx = None
    try:
        with open(path,"r") as f:
            report = json.load(f)
        if report.get("kind") != "kstruct-tag-template" or report.get("schema") != 1:
            raise ValueError("Invalid template")
        candidates = [t for t in report["tags"] if t["has_leader"] and t["end_condition"] == "Free"
                      and t["orientation"] == "Horizontal" and len(t["references"]) == 1
                      and t["references"][0].get("leader_visible") is not False and "head_offset_paper_mm" in t["references"][0]
                      and t["references"][0].get("linked_element_id") == "-1"]
        if not candidates:
            raise ValueError("No supported template. Captured tags: {0}; capture errors: {1}. Requires one local reference, Horizontal, Free End and valid head offsets.".format(len(report.get("tags", [])), len(report.get("errors", []))))
        labels = ["{0} | {1} | {2}".format(t["tag_id"],t["family"],t["type"]) for t in candidates]
        label = forms.SelectFromList.show(labels,multiselect=False,title="Choose tag template")
        if not label:
            return
        t = candidates[labels.index(label)]
        row = t["references"][0]
        symbols = [s for s in DB.FilteredElementCollector(doc).OfClass(DB.FamilySymbol).OfCategory(DB.BuiltInCategory.OST_RebarTags)
                   if s.FamilyName == t["family"] and type_name(s) == t["type"]]
        if len(symbols) != 1:
            raise ValueError("Load the exact tag family/type first")
        view = doc.ActiveView
        if view.IsTemplate or str(view.ViewType) != t["view"]["type"] or view.Scale <= 0:
            raise ValueError("Use a compatible view type")
        ref = ui.Selection.PickObject(ObjectType.Element, "Select a local single rebar element")
        bar = doc.GetElement(ref.ElementId)
        if not isinstance(bar, DB.Structure.Rebar) or ref.LinkedElementId != DB.ElementId.InvalidElementId:
            raise ValueError("Only local Rebar supported")
        if bar.NumberOfBarPositions != 1:
            raise ValueError("Rebar sets require a bar-specific reference; not supported in V1")
        anchor = ui.Selection.PickPoint("Pick the intended Free End anchor on the bar")
        normal = view.ViewDirection.Normalize()
        anchor = anchor-normal*(anchor-view.Origin).DotProduct(normal)
        head = anchor + offset(view,row["head_offset_paper_mm"])
        elbow = anchor + offset(view,row["elbow_offset_paper_mm"]) if row.get("has_elbow") else None
        tx = DB.Transaction(doc,"KStruct Reproduce Tag Template")
        tx.Start()
        symbol = symbols[0]
        if not symbol.IsActive:
            symbol.Activate()
            doc.Regenerate()
        tag = DB.IndependentTag.Create(doc,symbol.Id,view.Id,DB.Reference(bar),True,DB.TagOrientation.Horizontal,anchor)
        if tag is None or not tag.CanLeaderEndConditionBeAssigned(DB.LeaderEndCondition.Free):
            raise ValueError("Tag does not support Free End")
        tag.LeaderEndCondition = DB.LeaderEndCondition.Free
        refs = list(tag.GetTaggedReferences())
        if len(refs) != 1 or refs[0].ElementId != bar.Id:
            raise ValueError("Unexpected created reference")
        r = refs[0]
        tag.SetLeaderEnd(r,anchor)
        tag.TagHeadPosition = head
        doc.Regenerate()
        if elbow is not None:
            tag.SetLeaderElbow(r,elbow)
        tag.SetLeaderEnd(r,anchor)
        tag.TagHeadPosition = head
        doc.Regenerate()
        tol = 0.001*view.Scale/304.8
        if tag.GetLeaderEnd(r).DistanceTo(anchor)>tol or tag.TagHeadPosition.DistanceTo(head)>tol:
            raise ValueError("End/head geometry mismatch")
        if bool(tag.HasLeaderElbow(r)) != bool(row.get("has_elbow")):
            raise ValueError("Elbow topology mismatch")
        if elbow is not None and tag.GetLeaderElbow(r).DistanceTo(elbow)>tol:
            raise ValueError("Elbow geometry mismatch")
        if tx.Commit() != DB.TransactionStatus.Committed:
            raise ValueError("Revit did not commit tag")
        forms.alert("Tag created and geometry checked: "+str(tag.Id.Value),title="KStruct Tag Template")
    except OperationCanceledException:
        if tx is not None and tx.GetStatus() == DB.TransactionStatus.Started:
            tx.RollBack()
    except Exception as ex:
        if tx is not None and tx.GetStatus() == DB.TransactionStatus.Started:
            tx.RollBack()
        forms.alert(str(ex),title="KStruct Tag Template")
main()
