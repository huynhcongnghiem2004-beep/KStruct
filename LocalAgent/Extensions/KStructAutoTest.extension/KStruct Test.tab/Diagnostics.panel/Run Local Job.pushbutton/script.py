# -*- coding: utf-8 -*-
"""Explicitly launched, read-only, allowlisted local job runner for Revit 2024."""
import os
import json
import re
import traceback
from datetime import datetime
from System import Object
from pyrevit import revit, DB, forms

ROOT = r"C:\KStructAgent"
JOBS = os.path.join(ROOT, "Jobs")
RESULTS = os.path.join(ROOT, "TestResults")
ALLOWED = ("document_identity", "free_end_geometry", "column_selection")
doc = revit.doc
uidoc = revit.uidoc

def utc():
    return datetime.utcnow().isoformat() + "Z"

def run_job(job):
    report = {"schema": 2, "job_id": job["job_id"], "started_utc": utc(),
              "results": [], "runner": "KStruct AutoTest V2", "read_only": True}
    def add(test, status, detail):
        report["results"].append({"test": test, "status": status, "detail": detail})
    try:
        if doc is None or uidoc is None:
            raise ValueError("No active document")
        report["revit_version"] = str(doc.Application.VersionNumber)
        if report["revit_version"] != "2024" or doc.IsFamilyDocument:
            raise ValueError("Requires a Revit 2024 project document")
        selected = [doc.GetElement(eid) for eid in uidoc.Selection.GetElementIds()]
        tags = [e for e in selected if isinstance(e, DB.IndependentTag)
                and e.Category and e.Category.Id.Value == int(DB.BuiltInCategory.OST_RebarTags)]
        for test in job["tests"]:
            if test == "column_selection":
                columns = [e for e in selected if isinstance(e, DB.FamilyInstance)
                           and e.Category and e.Category.Id.Value == int(DB.BuiltInCategory.OST_StructuralColumns)]
                add(test, "PASS" if columns else "SKIP",
                    {"selected_columns": [str(e.Id.Value) for e in columns],
                     "scope": "selection filter only; does not invoke WPF"})
                continue
            if not tags:
                add(test, "SKIP", "Select existing rebar tags before running.")
                continue
            for tag in tags:
                name = test + ":" + str(tag.Id.Value)
                try:
                    if test == "document_identity":
                        same = doc.Equals(tag.Document)
                        add(name, "PASS" if same else "FAIL",
                            {"equals": bool(same), "reference_equals": bool(Object.ReferenceEquals(doc, tag.Document))})
                    else:
                        view = doc.GetElement(tag.OwnerViewId)
                        if not isinstance(view, DB.View) or not tag.HasLeader or tag.LeaderEndCondition != DB.LeaderEndCondition.Free:
                            add(name, "SKIP", "No Free End leader in a valid view")
                            continue
                        refs = list(tag.GetTaggedReferences())
                        if not refs:
                            add(name, "SKIP", "No tagged references")
                        for i, ref in enumerate(refs):
                            case = name + ":" + str(i)
                            try:
                                a = tag.GetLeaderEnd(ref)
                                h = tag.TagHeadPosition
                                right = view.RightDirection.Normalize()
                                up = view.UpDirection.Normalize()
                                if tag.HasLeaderElbow(ref):
                                    b = tag.GetLeaderElbow(ref)
                                    du = abs((b-a).DotProduct(right))
                                    dv = abs((h-b).DotProduct(up))
                                    nonzero = abs((b-a).DotProduct(up)) > 1e-6 and abs((h-b).DotProduct(right)) > 1e-6
                                    add(case, "PASS" if du <= 1e-6 and dv <= 1e-6 and nonzero else "FAIL",
                                        {"layout": "orthogonal", "first_horizontal_error_ft": du, "last_vertical_error_ft": dv})
                                else:
                                    dv = abs((h-a).DotProduct(up))
                                    length = abs((h-a).DotProduct(right))
                                    add(case, "PASS" if dv <= 1e-6 and length > 1e-6 else "FAIL",
                                        {"layout": "horizontal", "vertical_error_ft": dv})
                            except Exception as ex:
                                add(case, "ERROR", str(ex))
                except Exception as ex:
                    add(name, "ERROR", str(ex))
    except Exception:
        add("runner", "ERROR", traceback.format_exc())
    statuses = [r["status"] for r in report["results"]]
    report["status"] = "ERROR" if "ERROR" in statuses else "FAIL" if "FAIL" in statuses else "SKIP" if not statuses or all(s == "SKIP" for s in statuses) else "PARTIAL" if "SKIP" in statuses else "PASS"
    report["finished_utc"] = utc()
    return report

def main():
    for folder in (JOBS, RESULTS):
        if not os.path.isdir(folder):
            os.makedirs(folder)
    names = sorted(n for n in os.listdir(JOBS) if re.match(r"^[A-Za-z0-9_-]{1,64}\.json$", n))
    if not names:
        forms.alert("No pending local jobs.", title="KStruct AutoTest V2")
        return
    name = forms.SelectFromList.show(names, title="Choose local test job", multiselect=False)
    if not name:
        return
    path = os.path.join(JOBS, name)
    try:
        if os.path.getsize(path) > 16384:
            raise ValueError("Job too large")
        with open(path, "r") as f:
            job = json.load(f)
        if not isinstance(job, dict) or set(job.keys()) != set(("schema", "job_id", "tests")):
            raise ValueError("Invalid job fields")
        if job["schema"] != 2 or job["job_id"] != name[:-5]:
            raise ValueError("Invalid schema or job id")
        tests = job["tests"]
        if not isinstance(tests, list) or not tests or len(tests) > len(ALLOWED) or any(t not in ALLOWED for t in tests) or len(set(tests)) != len(tests):
            raise ValueError("Invalid or unsupported tests")
    except Exception as ex:
        forms.alert("Rejected job: " + str(ex), title="KStruct AutoTest V2")
        return
    if not forms.alert("Run read-only tests on the current selection?\n" + "\n".join(tests), yes=True, no=True, title="KStruct AutoTest V2"):
        return
    running = path + ".running"
    if os.path.exists(running):
        forms.alert("Job already claimed.", title="KStruct AutoTest V2")
        return
    os.rename(path, running)
    report = run_job(job)
    out = os.path.join(RESULTS, job["job_id"] + "-" + datetime.utcnow().strftime("%Y%m%d-%H%M%S-%f") + ".json")
    with open(out + ".tmp", "w") as f:
        json.dump(report, f, indent=2)
    os.rename(out + ".tmp", out)
    os.rename(running, running + ".done-" + datetime.utcnow().strftime("%Y%m%d-%H%M%S-%f"))
    forms.alert(report["status"] + "\n" + out, title="KStruct AutoTest V2")

main()
