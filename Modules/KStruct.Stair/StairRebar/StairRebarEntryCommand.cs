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

            Element selected = ResolveInitialSelection(uiDoc);
            StairExtractionResult extraction = selected != null ? RevitStairSolidExtractor.Extract(doc, selected) : null;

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
                extraction?.HostElement?.Name ?? "Chọn hình dạng & cấu hình trước",
                extraction?.Note,
                extraction?.Flights ?? new List<StairFlightGeometry>(),
                barChoices);

            if (dialog.ShowDialog() != true || dialog.DialogOutput == null)
                return Result.Cancelled;

            if (extraction == null || extraction.HostElement == null || extraction.Flights.Count == 0)
            {
                try
                {
                    Reference picked = uiDoc.Selection.PickObject(
                        ObjectType.Element,
                        new StairElementFilter(),
                        "Chọn cầu thang (Model In-Place Floors, Sàn nghiêng hoặc Monolithic Stair)");
                    selected = doc.GetElement(picked);
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return Result.Cancelled;
                }

                if (selected == null) return Result.Cancelled;
                extraction = RevitStairSolidExtractor.Extract(doc, selected);
                if (extraction.HostElement == null || extraction.Flights.Count == 0)
                {
                    TaskDialog.Show("KStruct - Cốt thép cầu thang",
                        extraction.Note ?? "Không nhận diện được vế thang BTCT có mặt đáy nghiêng từ đối tượng đã chọn.");
                    return Result.Cancelled;
                }
            }

            StairDialogResult output = dialog.DialogOutput;
            var targetFlights = output.ApplyAllFlights
                ? extraction.Flights
                : extraction.Flights.Where(f => f.FlightIndex == output.SelectedFlightIndex).ToList();

            var planner = new StairRebarPlanner();
            int totalCreated = 0;
            int totalDeleted = 0;
            int totalSections = 0;
            int totalDims = 0;
            int totalSpots = 0;
            int totalTags = 0;
            var createdViews = new List<string>();
            var warnings = new List<string>();

            ViewFamilyType detailType = output.CreateDetailSections
                ? StairDetailSectionService.FindDefaultDetailViewType(doc)
                : null;
            View viewTemplate = output.CreateDetailSections
                ? StairDetailSectionService.FindDefaultStairViewTemplate(doc)
                : null;

            using (var tx = new Transaction(doc, "KStruct - Cốt thép cầu thang 3D & Mặt cắt"))
            {
                tx.Start();
                foreach (var flight in targetFlights)
                {
                    StairFlightRebarPlan plan = planner.BuildPlan(flight, output.Options);
                    StairRebarBuildSummary res = RevitStairRebarBuilder.BuildFlightRebar(
                        doc,
                        extraction.HostElement,
                        plan,
                        output.MainBarType,
                        output.TopHatBarType,
                        output.DistBarType,
                        output.StepBarType,
                        uiDoc.ActiveView);

                    totalCreated += res.CreatedRebarSets;
                    totalDeleted += res.DeletedOldRebars;
                    warnings.AddRange(res.Warnings);

                    if (output.CreateDetailSections && detailType != null)
                    {
                        StairDetailSectionResult secRes = StairDetailSectionService.CreateFlightDetailSection(
                            doc,
                            extraction.HostElement,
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

                for (int i = 0; i < targetFlights.Count - 1; i++)
                {
                    StairFlightRebarPlan transPlan = planner.BuildTransitionPlan(targetFlights[i], targetFlights[i + 1], output.Options);
                    if (transPlan == null) continue;
                    StairRebarBuildSummary transRes = RevitStairRebarBuilder.BuildFlightRebar(
                        doc,
                        extraction.HostElement,
                        transPlan,
                        output.MainBarType,
                        output.TopHatBarType,
                        output.DistBarType,
                        output.StepBarType,
                        uiDoc.ActiveView);

                    totalCreated += transRes.CreatedRebarSets;
                    totalDeleted += transRes.DeletedOldRebars;
                    warnings.AddRange(transRes.Warnings);
                }

                tx.Commit();
            }

            string summary = $"Đã tạo {totalCreated} nhóm Rebar Set cho {targetFlights.Count} vế thang trên '{extraction.HostElement.Name}'.";
            if (totalDeleted > 0)
                summary += $"\nĐã thay thế {totalDeleted} nhóm thép cũ của các vế tương ứng.";
            if (totalSections > 0)
                summary += $"\nĐã tạo {totalSections} mặt cắt Detail ({string.Join(", ", createdViews)}): {totalDims} Dim, {totalSpots} Cao độ, {totalTags} Tag thép.";
            if (warnings.Count > 0)
                summary += "\n\nLưu ý:\n- " + string.Join("\n- ", warnings.Distinct().Take(6));

            TaskDialog.Show("KStruct - Cốt thép cầu thang", summary);
            return Result.Succeeded;
        }

        private static Element ResolveInitialSelection(UIDocument uiDoc)
        {
            var filter = new StairElementFilter();
            foreach (ElementId id in uiDoc.Selection.GetElementIds())
            {
                Element el = uiDoc.Document.GetElement(id);
                if (filter.AllowElement(el))
                    return el;
            }
            return null;
        }
    }
}
