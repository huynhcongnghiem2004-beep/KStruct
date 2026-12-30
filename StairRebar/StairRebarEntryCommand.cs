using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    [Transaction(TransactionMode.Manual)]
    public sealed class StairRebarEntryCommand : IExternalCommand
    {
        private sealed class StairElementFilter : ISelectionFilter
        {
            public bool AllowElement(Element element)
            {
                if (element == null || element.Category == null) return false;
                if (element is Stairs || element is StairsRun || element is StairsLanding) return true;
                long catId = element.Category.Id.Value;
                return catId == (long)BuiltInCategory.OST_Floors
                    || catId == (long)BuiltInCategory.OST_GenericModel;
            }

            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument uiDoc = data.Application.ActiveUIDocument;
            if (uiDoc == null) return Result.Failed;
            Document doc = uiDoc.Document;

            List<Element> selected = ResolveInitialSelections(uiDoc);
            if (selected.Count == 0)
            {
                try
                {
                    Reference picked = uiDoc.Selection.PickObject(
                        ObjectType.Element,
                        new StairElementFilter(),
                        "Chọn cầu thang (Model In-Place Floors, Sàn nghiêng, Monolithic Stair hoặc quét chọn nhiều tấm trước khi chạy lệnh)");
                    Element el = doc.GetElement(picked);
                    if (el != null) selected.Add(el);
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return Result.Cancelled;
                }
            }

            if (selected.Count == 0) return Result.Cancelled;

            StairExtractionResult extraction = RevitStairSolidExtractor.Extract(doc, selected);
            if (extraction.HostElements.Count == 0 || extraction.SystemModel == null || extraction.SystemModel.TotalComponentCount == 0)
            {
                TaskDialog.Show("KStruct - Cốt thép cầu thang",
                    extraction.Note ?? "Không nhận diện được vế thang, chiếu nghỉ, bản Zig-Zag hoặc thang cong BTCT từ đối tượng đã chọn.");
                return Result.Cancelled;
            }

            var barChoices = new FilteredElementCollector(doc)
                .OfClass(typeof(RebarBarType))
                .Cast<RebarBarType>()
                .Select(t =>
                {
                    Parameter p = t.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER);
                    double mm = p != null && p.HasValue
                        ? UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.Millimeters)
                        : 0;
                    return new StairBarTypeChoice(t, mm);
                })
                .Where(c => c.DiameterMm > 0)
                .OrderBy(c => c.DiameterMm)
                .ThenBy(c => c.Type.Name)
                .ToList();

            if (barChoices.Count == 0)
            {
                TaskDialog.Show("KStruct - Cốt thép cầu thang", "Dự án chưa có RebarBarType nào.");
                return Result.Cancelled;
            }

            var dialog = new StairRebarWindow(
                data.Application.MainWindowHandle,
                extraction.HostElement.Name,
                extraction.Note,
                extraction.SystemModel,
                barChoices);

            if (dialog.ShowDialog() != true || dialog.DialogOutput == null)
                return Result.Cancelled;

            StairDialogResult output = dialog.DialogOutput;
            var sysToPlan = FilterSystemModel(extraction.SystemModel, output);

            var planner = new StairRebarPlanner();
            StairSystemRebarPlan sysPlan = planner.BuildSystemPlan(sysToPlan, output.Options);

            ViewFamilyType detailType = output.CreateDetailSections
                ? StairDetailSectionService.FindDefaultDetailViewType(doc)
                : null;
            View viewTemplate = output.CreateDetailSections
                ? StairDetailSectionService.FindDefaultStairViewTemplate(doc)
                : null;

            StairRebarBuildSummary res;
            int totalSections = 0;
            int totalDims = 0;
            int totalSpots = 0;
            int totalTags = 0;
            var createdViews = new List<string>();
            var warnings = new List<string>();

            using (var tx = new Transaction(doc, "KStruct - Cốt thép cầu thang 3D & Mặt cắt"))
            {
                tx.Start();

                res = RevitStairRebarBuilder.BuildSystemRebar(
                    doc,
                    extraction.HostElements,
                    sysPlan,
                    output.MainBarType,
                    output.TopHatBarType,
                    output.DistBarType,
                    output.StepBarType,
                    output.StringerMainBarType ?? output.MainBarType,
                    output.DistBarType,
                    uiDoc.ActiveView);

                warnings.AddRange(res.Warnings);

                if (output.CreateDetailSections && detailType != null)
                {
                    var hostMap = extraction.HostElements.ToDictionary(h => h.Id.Value, h => h);
                    foreach (var flight in sysToPlan.Flights)
                    {
                        Element hostForFlight = hostMap.TryGetValue(flight.HostElementIdValue, out var hf) ? hf : extraction.HostElement;
                        StairDetailSectionResult secRes = StairDetailSectionService.CreateFlightDetailSection(
                            doc,
                            hostForFlight,
                            flight,
                            detailType,
                            viewTemplate);

                        if (secRes.SectionView != null)
                        {
                            totalSections++;
                            createdViews.Add(secRes.SectionView.Name);
                        }
                        totalDims += secRes.DimensionsCreated;
                        totalSpots += secRes.SpotElevationsCreated;
                        totalTags += secRes.TagsCreated;
                        warnings.AddRange(secRes.Warnings);
                    }
                }

                tx.Commit();
            }

            string summary = $"Đã tạo {res.CreatedRebarSets} nhóm Rebar ({res.CreatedFreeFormSets} nhóm FreeForm/Biến thiên) cho hệ thang trên '{extraction.HostElement.Name}'.";
            if (res.DeletedOldRebars > 0)
                summary += $"\nĐã thay thế {res.DeletedOldRebars} nhóm thép cũ của cầu thang.";
            if (totalSections > 0)
                summary += $"\nĐã tạo {totalSections} mặt cắt Detail ({string.Join(", ", createdViews)}): {totalDims} Dim, {totalSpots} Cao độ, {totalTags} Tag thép.";
            if (warnings.Count > 0)
                summary += "\n\nLưu ý:\n- " + string.Join("\n- ", warnings.Distinct().Take(6));

            TaskDialog.Show("KStruct - Cốt thép cầu thang", summary);
            return Result.Succeeded;
        }

        private static StairSystemModel FilterSystemModel(StairSystemModel source, StairDialogResult output)
        {
            if (output.ApplyAllFlights)
                return source;

            var filtered = new StairSystemModel();
            filtered.HostElementIds.AddRange(source.HostElementIds);
            filtered.Supports.AddRange(source.Supports);
            filtered.Meshes.AddRange(source.Meshes);
            filtered.Flights.AddRange(source.Flights.Where(f => f.FlightIndex == output.SelectedFlightIndex));
            filtered.ZigZagFlights.AddRange(source.ZigZagFlights);
            filtered.CurvedFlights.AddRange(source.CurvedFlights);
            return filtered;
        }

        private static List<Element> ResolveInitialSelections(UIDocument uiDoc)
        {
            var filter = new StairElementFilter();
            var list = new List<Element>();
            foreach (ElementId id in uiDoc.Selection.GetElementIds())
            {
                Element el = uiDoc.Document.GetElement(id);
                if (filter.AllowElement(el))
                    list.Add(el);
            }
            return list;
        }
    }
}
