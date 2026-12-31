using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class CreateSlabRebarDocsCommand : IExternalCommand
    {
        // Cấu hình khớp với template & Shared Parameter của add-in
        private const string LayerParamName = "KStruct_Layer";
        private const string BotViewSuffix = " - MB THEP SAN LOP DUOI";
        private const string TopViewSuffix = " - MB THEP SAN LOP TREN";
        private const string FilterHideTop = "KS_HIDE_SLAB_TOP";
        private const string FilterHideBot = "KS_HIDE_SLAB_BOT";
        private const string PreferredTagFamily = ""; // Để trống nếu lấy Tag Rebar mặc định đầu tiên
        private const int TargetScale = 50;

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            Document doc = uidoc.Document;

            if (!(doc.ActiveView is ViewPlan sourcePlan) ||
                (sourcePlan.ViewType != ViewType.EngineeringPlan && sourcePlan.ViewType != ViewType.FloorPlan) ||
                sourcePlan.GenLevel == null)
            {
                TaskDialog.Show("KStruct", "Vui lòng mở mặt bằng kết cấu (Floor Plan / Structural Plan) của tầng cần xuất hồ sơ thép sàn.");
                return Result.Cancelled;
            }

            // 1. Lọc nhanh danh sách thép sàn thuộc tầng hiện hành
            List<Rebar> slabRebars = GetSlabRebarsOnLevel(doc, sourcePlan.GenLevel.Id);
            if (slabRebars.Count == 0)
            {
                TaskDialog.Show("KStruct", $"Không tìm thấy Rebar sàn nào có tham số '{LayerParamName}' bắt đầu bằng 'SLAB_' ở tầng này.");
                return Result.Cancelled;
            }

            Parameter sampleParam = slabRebars.First().LookupParameter(LayerParamName);
            if (sampleParam == null)
            {
                TaskDialog.Show("KStruct", $"Không tìm thấy Shared Parameter '{LayerParamName}' trên Rebar.");
                return Result.Failed;
            }
            ElementId layerParamId = sampleParam.Id;

            FamilySymbol tagSymbol = GetRebarTagSymbol(doc, PreferredTagFamily);
            if (tagSymbol == null)
            {
                TaskDialog.Show("KStruct", "File chưa load Family Rebar Tag nào.");
                return Result.Failed;
            }

            // Dùng TransactionGroup để người dùng Undo toàn bộ bằng 1 lần Ctrl+Z
            using (TransactionGroup tg = new TransactionGroup(doc, "KStruct - Tạo hồ sơ thép sàn"))
            {
                tg.Start();

                try
                {
                    ViewPlan botView = null;
                    ViewPlan topView = null;

                    // Bước 1: Tạo View & Filter ẩn/hiện
                    using (Transaction tx = new Transaction(doc, "Tạo View và Filter thép sàn"))
                    {
                        tx.Start();

                        ParameterFilterElement hideTopFilter = GetOrCreateRebarFilter(doc, FilterHideTop, layerParamId, "TOP");
                        ParameterFilterElement hideBotFilter = GetOrCreateRebarFilter(doc, FilterHideBot, layerParamId, "BOT");

                        string baseName = sourcePlan.GenLevel.Name;
                        botView = GetOrCreateDuplicatePlan(doc, sourcePlan, baseName + BotViewSuffix);
                        topView = GetOrCreateDuplicatePlan(doc, sourcePlan, baseName + TopViewSuffix);

                        ConfigurePlanView(botView, hideTopFilter.Id);
                        ConfigurePlanView(topView, hideBotFilter.Id);

                        tx.Commit();
                    }

                    // Bước 2: Chỉnh PresentationMode, vẽ đường rải và đặt Tag
                    using (Transaction tx = new Transaction(doc, "Ghi chú thép sàn 2D"))
                    {
                        tx.Start();

                        if (!tagSymbol.IsActive) tagSymbol.Activate();

                        foreach (Rebar rebar in slabRebars)
                        {
                            string layerVal = rebar.LookupParameter(LayerParamName)?.AsString() ?? string.Empty;
                            bool isBot = layerVal.Contains("BOT");
                            bool isTop = layerVal.Contains("TOP");

                            if (isBot)
                                AnnotateRebarInPlan(doc, botView, rebar, tagSymbol);
                            if (isTop)
                                AnnotateRebarInPlan(doc, topView, rebar, tagSymbol);
                        }

                        tx.Commit();
                    }

                    // Bước 3: Tạo bảng thống kê & dàn lên Sheet (nếu có TitleBlock)
                    using (Transaction tx = new Transaction(doc, "Tạo bảng thống kê và Sheet thép sàn"))
                    {
                        tx.Start();

                        ViewSchedule schedule = CreateOrGetSlabSchedule(doc, $"THONG KE THEP SAN - {sourcePlan.GenLevel.Name}");
                        CreateSlabSheetIfPossible(doc, sourcePlan.GenLevel.Name, botView, topView, schedule);

                        tx.Commit();
                    }

                    tg.Assimilate();
                    uidoc.ActiveView = botView;
                    return Result.Succeeded;
                }
                catch (Exception ex)
                {
                    tg.RollBack();
                    message = ex.Message;
                    return Result.Failed;
                }
            }
        }

        private List<Rebar> GetSlabRebarsOnLevel(Document doc, ElementId levelId)
        {
            HashSet<ElementId> floorIds = new HashSet<ElementId>(
                new FilteredElementCollector(doc)
                    .OfClass(typeof(Floor))
                    .WhereElementIsNotElementType()
                    .Where(f => f.LevelId == levelId)
                    .Select(f => f.Id));

            if (floorIds.Count == 0) return new List<Rebar>();

            return new FilteredElementCollector(doc)
                .OfClass(typeof(Rebar))
                .WhereElementIsNotElementType()
                .Cast<Rebar>()
                .Where(r =>
                {
                    if (!floorIds.Contains(r.GetHostId())) return false;
                    string layer = r.LookupParameter(LayerParamName)?.AsString();
                    return !string.IsNullOrEmpty(layer) && layer.StartsWith("SLAB_", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();
        }

        private ParameterFilterElement GetOrCreateRebarFilter(Document doc, string filterName, ElementId paramId, string keyword)
        {
            ParameterFilterElement existing = new FilteredElementCollector(doc)
                .OfClass(typeof(ParameterFilterElement))
                .Cast<ParameterFilterElement>()
                .FirstOrDefault(f => f.Name.Equals(filterName, StringComparison.OrdinalIgnoreCase));

            if (existing != null) return existing;

            List<ElementId> categories = new List<ElementId> { new ElementId(BuiltInCategory.OST_Rebar) };
            // Revit 2022+: CreateContainsRule(paramId, value)
            FilterRule rule = ParameterFilterRuleFactory.CreateContainsRule(paramId, keyword);
            ElementParameterFilter elemFilter = new ElementParameterFilter(rule);

            return ParameterFilterElement.Create(doc, filterName, categories, elemFilter);
        }

        private ViewPlan GetOrCreateDuplicatePlan(Document doc, ViewPlan source, string viewName)
        {
            ViewPlan existing = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .FirstOrDefault(v => !v.IsTemplate && v.Name.Equals(viewName, StringComparison.OrdinalIgnoreCase));

            if (existing != null) return existing;

            ElementId newId = source.Duplicate(ViewDuplicateOption.Duplicate);
            ViewPlan dupView = doc.GetElement(newId) as ViewPlan;
            dupView.Name = viewName;
            return dupView;
        }

        private void ConfigurePlanView(ViewPlan view, ElementId filterIdToHide)
        {
            view.Scale = TargetScale;
            view.DetailLevel = ViewDetailLevel.Medium;

            if (!view.IsFilterApplied(filterIdToHide))
                view.AddFilter(filterIdToHide);

            view.SetFilterVisibility(filterIdToHide, false);
        }

        private void AnnotateRebarInPlan(Document doc, ViewPlan view, Rebar rebar, FamilySymbol tagSymbol)
        {
            int count = rebar.NumberOfBarPositions;
            if (count > 1)
                rebar.SetPresentationMode(view, RebarPresentationMode.Middle);

            rebar.SetUnobscuredInView(view, true);

            if (rebar.IsRebarFreeForm()) return;

            RebarShapeDrivenAccessor accessor = rebar.GetShapeDrivenAccessor();
            if (accessor == null) return;

            // Lấy thanh dài nhất ở vị trí index 0 (tránh chọn nhầm đoạn bẻ mỏ ngắn)
            IList<Curve> baseCurves = rebar.GetCenterlineCurves(false, false, false, MultiplanarOption.IncludeOnlyPlanarCurves, 0);
            Curve mainCurve = baseCurves?.OrderByDescending(c => c.Length).FirstOrDefault();
            if (mainCurve == null) return;

            int midIdx = count / 2;
            Transform midTf = count > 1 ? accessor.GetBarPositionTransform(midIdx) : Transform.Identity;
            Curve midCurve = mainCurve.CreateTransformed(midTf);

            XYZ midPt = midCurve.Evaluate(0.5, true);
            XYZ dir = midCurve.ComputeDerivatives(0.5, true).BasisX.Normalize();
            double viewZ = view.GenLevel != null ? view.GenLevel.Elevation : view.Origin.Z;

            // Vẽ đường rải thép 2D (DetailLine) cho Rebar Set
            if (count > 1)
            {
                XYZ firstPt = mainCurve.Evaluate(0.5, true);
                Transform lastTf = accessor.GetBarPositionTransform(count - 1);
                XYZ lastPt = mainCurve.CreateTransformed(lastTf).Evaluate(0.5, true);

                XYZ pStart = new XYZ(firstPt.X, firstPt.Y, viewZ);
                XYZ pEnd = new XYZ(lastPt.X, lastPt.Y, viewZ);

                if (pStart.DistanceTo(pEnd) > doc.Application.ShortCurveTolerance)
                {
                    doc.Create.NewDetailCurve(view, Line.CreateBound(pStart, pEnd));
                }
            }

            // Đặt Tag tại trung điểm thanh đại diện (lệch vuông góc 4mm trên giấy in)
            double offsetFt = UnitUtils.ConvertToInternalUnits(4.0 * view.Scale, UnitTypeId.Millimeters);
            XYZ perp = new XYZ(-dir.Y, dir.X, 0).Normalize();
            XYZ tagHeadPt = new XYZ(midPt.X, midPt.Y, viewZ) + perp * offsetFt;

            TagOrientation orientation = Math.Abs(dir.Y) > Math.Abs(dir.X)
                ? TagOrientation.Vertical
                : TagOrientation.Horizontal;

            Reference rebarRef = new Reference(rebar);
            IndependentTag tag = IndependentTag.Create(
                doc,
                tagSymbol.Id,
                view.Id,
                rebarRef,
                true,
                orientation,
                tagHeadPt);

            // Cố định điểm bám LeaderEnd (Revit 2022+)
            tag.LeaderEndCondition = LeaderEndCondition.Free;
            tag.SetLeaderEnd(rebarRef, new XYZ(midPt.X, midPt.Y, viewZ));
        }

        private FamilySymbol GetRebarTagSymbol(Document doc, string familyNameFilter)
        {
            IEnumerable<FamilySymbol> symbols = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_RebarTags)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>();

            if (!string.IsNullOrEmpty(familyNameFilter))
            {
                FamilySymbol match = symbols.FirstOrDefault(s =>
                    s.FamilyName.Contains(familyNameFilter) || s.Name.Contains(familyNameFilter));
                if (match != null) return match;
            }
            return symbols.FirstOrDefault();
        }

        private ViewSchedule CreateOrGetSlabSchedule(Document doc, string scheduleName)
        {
            ViewSchedule existing = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .FirstOrDefault(s => s.Name.Equals(scheduleName, StringComparison.OrdinalIgnoreCase));

            if (existing != null) return existing;

            ViewSchedule schedule = ViewSchedule.CreateSchedule(doc, new ElementId(BuiltInCategory.OST_Rebar));
            schedule.Name = scheduleName;

            ScheduleDefinition def = schedule.Definition;
            BuiltInParameter[] targetParams =
            {
                BuiltInParameter.REBAR_NUMBER,
                BuiltInParameter.NUMBER_PARTITION_PARAM,
                BuiltInParameter.REBAR_ELEM_QUANTITY_OF_BARS,
                BuiltInParameter.REBAR_ELEM_TOTAL_LENGTH
            };

            IList<SchedulableField> availFields = def.GetSchedulableFields();
            foreach (BuiltInParameter bip in targetParams)
            {
                ElementId bipId = new ElementId(bip);
                SchedulableField field = availFields.FirstOrDefault(f => f.ParameterId == bipId);
                if (field != null)
                    def.AddField(field);
            }
            // Có thể bổ sung thêm Bar Diameter / Shape / Schedule Mark hoặc ScheduleFilter theo Partition tùy template

            return schedule;
        }

        private void CreateSlabSheetIfPossible(Document doc, string levelName, ViewPlan botView, ViewPlan topView, ViewSchedule schedule)
        {
            FamilySymbol titleBlock = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .FirstOrDefault();

            if (titleBlock == null) return;
            if (!titleBlock.IsActive) titleBlock.Activate();

            ViewSheet sheet = ViewSheet.Create(doc, titleBlock.Id);
            sheet.Name = $"THEP SAN - {levelName}";

            // Vị trí tương đối trên khổ giấy (đơn vị feet)
            if (Viewport.CanAddViewToSheet(doc, sheet.Id, botView.Id))
                Viewport.Create(doc, sheet.Id, botView.Id, new XYZ(0.9, 1.0, 0));

            if (Viewport.CanAddViewToSheet(doc, sheet.Id, topView.Id))
                Viewport.Create(doc, sheet.Id, topView.Id, new XYZ(2.2, 1.0, 0));

            ScheduleSheetInstance.Create(doc, sheet.Id, schedule.Id, new XYZ(0.2, 1.8, 0));
        }
    }
}
