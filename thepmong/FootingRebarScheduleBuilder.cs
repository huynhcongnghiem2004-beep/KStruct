using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingRebarScheduleBuilder
    {
        private static readonly (BuiltInParameter Parameter, string Heading, bool Totalize)[] StandardFields =
        {
            (BuiltInParameter.REBAR_NUMBER, "SH", false),
            (BuiltInParameter.REBAR_BAR_DIAMETER, "Ø", false),
            (BuiltInParameter.REBAR_ELEM_LENGTH, "L (mm)", false),
            (BuiltInParameter.REBAR_ELEM_QUANTITY_OF_BARS, "SL", true),
            (BuiltInParameter.REBAR_ELEM_TOTAL_LENGTH, "Tổng L", true)
        };

        internal static ViewSchedule CreateForFooting(
            Document doc,
            FamilyInstance footing,
            FootingDrawingProfile profile,
            HashSet<string> viewNames,
            IList<string> warnings)
        {
            if (doc == null || footing == null || profile == null || !profile.CreateRebarSchedule)
                return null;

            HostMarkEvaluation evaluation = EvaluateFootingMark(doc, footing);
            if (!string.IsNullOrWhiteSpace(evaluation.Warning))
                warnings?.Add(evaluation.Warning);
            if (!evaluation.CanCreateSchedule)
                return null;

            int matchingBars = CountRebarsWithHostMark(doc, evaluation.NormalizedMark);
            if (matchingBars == 0)
            {
                warnings?.Add("Móng '" + evaluation.NormalizedMark + "' hiện chưa có thanh thép nào mang Host Mark '" +
                    evaluation.NormalizedMark + "'; bảng thống kê sẽ tự cập nhật khi có thép.");
            }

            ViewSchedule schedule = ViewSchedule.CreateSchedule(doc, new ElementId(BuiltInCategory.OST_Rebar));
            ScheduleDefinition definition = schedule.Definition;
            definition.IsItemized = true;
            definition.ShowGrandTotal = true;
            definition.ShowGrandTotalTitle = true;
            definition.ShowGrandTotalCount = true;
            definition.GrandTotalTitle = "Tổng";

            IList<SchedulableField> schedulable = definition.GetSchedulableFields();
            ScheduleField numberField = null;
            int addedVisibleFields = 0;

            foreach (var item in StandardFields)
            {
                if (item.Parameter == BuiltInParameter.REBAR_ELEM_LENGTH)
                {
                    if (TryAddShapeField(definition, schedulable))
                        addedVisibleFields++;
                }

                ElementId paramId = new ElementId(item.Parameter);
                SchedulableField candidate = schedulable.FirstOrDefault(f => f.ParameterId == paramId);
                if (candidate == null) continue;
                ScheduleField field = definition.AddField(candidate);
                field.ColumnHeading = item.Heading;
                addedVisibleFields++;

                if (item.Parameter == BuiltInParameter.REBAR_NUMBER)
                    numberField = field;
                if (item.Totalize && field.CanTotal())
                    field.DisplayType = ScheduleFieldDisplayType.Totals;
            }

            if (addedVisibleFields == 0)
            {
                doc.Delete(schedule.Id);
                warnings?.Add("Revit không cung cấp trường thống kê cốt thép cho móng '" + evaluation.NormalizedMark + "'; đã bỏ qua tạo bảng.");
                return null;
            }

            ScheduleField hostMarkField = EnsureHostMarkField(definition, schedulable);
            if (hostMarkField == null)
            {
                doc.Delete(schedule.Id);
                warnings?.Add("Không tìm thấy trường Host Mark trong bảng thống kê cốt thép; đã hủy tạo bảng để tránh thống kê toàn dự án.");
                return null;
            }

            try
            {
                definition.ClearFilters();
                definition.AddFilter(new ScheduleFilter(hostMarkField.FieldId, ScheduleFilterType.Equal, evaluation.NormalizedMark));
            }
            catch (Exception ex)
            {
                doc.Delete(schedule.Id);
                warnings?.Add("Không thể lọc bảng thống kê theo Host Mark '" + evaluation.NormalizedMark + "': " + ex.Message);
                return null;
            }

            if (numberField != null && definition.CanSortByField(numberField.FieldId))
                definition.AddSortGroupField(new ScheduleSortGroupField(numberField.FieldId, ScheduleSortOrder.Ascending));

            string baseName = FootingRebarSchedulePolicy.BuildBaseScheduleName(evaluation.NormalizedMark, footing.Id.Value.ToString());
            schedule.Name = UniqueName(baseName, viewNames);
            viewNames?.Add(schedule.Name);

            FootingDrawingStorage.Mark(schedule, footing.UniqueId, FootingRebarSchedulePolicy.ScheduleRole, profile.CropMarginMm, 3);
            FootingDrawingDetailState.Save(schedule, footing, profile, null);
            return schedule;
        }

        internal static void RefreshFilter(Document doc, ViewSchedule schedule, FamilyInstance footing, IList<string> warnings)
        {
            if (doc == null || schedule == null || footing == null) return;

            HostMarkEvaluation evaluation = EvaluateFootingMark(doc, footing);
            if (!string.IsNullOrWhiteSpace(evaluation.Warning))
                warnings?.Add(evaluation.Warning);
            if (!evaluation.CanCreateSchedule)
            {
                warnings?.Add("Bảng thống kê '" + schedule.Name + "' giữ nguyên bộ lọc cũ do móng chưa có Mark.");
                return;
            }

            ScheduleDefinition definition = schedule.Definition;
            ScheduleField hostMarkField = FindExistingHostMarkField(definition)
                ?? EnsureHostMarkField(definition, definition.GetSchedulableFields());
            if (hostMarkField == null)
            {
                warnings?.Add("Không tìm thấy trường Host Mark để cập nhật bộ lọc cho bảng '" + schedule.Name + "'.");
                return;
            }

            try
            {
                bool updated = false;
                for (int i = 0; i < definition.GetFilterCount(); i++)
                {
                    ScheduleFilter existing = definition.GetFilter(i);
                    if (existing.FieldId == hostMarkField.FieldId)
                    {
                        definition.SetFilter(i, new ScheduleFilter(hostMarkField.FieldId, ScheduleFilterType.Equal, evaluation.NormalizedMark));
                        updated = true;
                        break;
                    }
                }
                if (!updated)
                    definition.AddFilter(new ScheduleFilter(hostMarkField.FieldId, ScheduleFilterType.Equal, evaluation.NormalizedMark));
            }
            catch (Exception ex)
            {
                warnings?.Add("Không thể cập nhật bộ lọc Host Mark cho bảng '" + schedule.Name + "': " + ex.Message);
            }
        }

        private static HostMarkEvaluation EvaluateFootingMark(Document doc, FamilyInstance footing)
        {
            string rawMark = footing.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
            string normalized = rawMark == null ? string.Empty : rawMark.Trim();
            int matches = 0;
            if (!string.IsNullOrEmpty(normalized))
            {
                matches = new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_StructuralFoundation)
                    .OfClass(typeof(FamilyInstance))
                    .Cast<FamilyInstance>()
                    .Count(f => string.Equals(
                        (f.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? string.Empty).Trim(),
                        normalized,
                        StringComparison.OrdinalIgnoreCase));
            }
            return FootingRebarSchedulePolicy.EvaluateHostMark(rawMark, matches, footing.Id.Value.ToString());
        }

        private static int CountRebarsWithHostMark(Document doc, string normalizedMark)
        {
            if (string.IsNullOrWhiteSpace(normalizedMark)) return 0;
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Rebar)
                .WhereElementIsNotElementType()
                .Count(e => string.Equals(
                    (e.get_Parameter(BuiltInParameter.REBAR_ELEM_HOST_MARK)?.AsString() ?? string.Empty).Trim(),
                    normalizedMark,
                    StringComparison.OrdinalIgnoreCase));
        }

        private static bool TryAddShapeField(ScheduleDefinition definition, IList<SchedulableField> schedulable)
        {
            foreach (SchedulableField field in schedulable)
            {
                if (field.FieldType != ScheduleFieldType.CustomField) continue;
                ScheduleField added = null;
                try
                {
                    added = definition.AddField(field);
                    if (added.GetCustomFieldData()?.GetCustomFieldProperties() is BendingDetailCustomFieldProperties)
                    {
                        added.ColumnHeading = "Hình dạng";
                        return true;
                    }
                    definition.RemoveField(added.FieldId);
                }
                catch
                {
                    if (added != null)
                    {
                        try { definition.RemoveField(added.FieldId); } catch { }
                    }
                }
            }

            ElementId shapeParamId = new ElementId(BuiltInParameter.REBAR_SHAPE);
            SchedulableField shapeField = schedulable.FirstOrDefault(field => field.ParameterId == shapeParamId);
            if (shapeField != null)
            {
                definition.AddField(shapeField).ColumnHeading = "Hình dạng";
                return true;
            }
            return false;
        }

        private static ScheduleField EnsureHostMarkField(ScheduleDefinition definition, IList<SchedulableField> schedulable)
        {
            ScheduleField existing = FindExistingHostMarkField(definition);
            if (existing != null) return existing;

            ElementId hostMarkId = new ElementId(BuiltInParameter.REBAR_ELEM_HOST_MARK);
            SchedulableField candidate = schedulable.FirstOrDefault(f => f.ParameterId == hostMarkId);
            if (candidate == null) return null;

            ScheduleField field = definition.AddField(candidate);
            field.ColumnHeading = "Cấu kiện";
            field.IsHidden = true;
            return field;
        }

        private static ScheduleField FindExistingHostMarkField(ScheduleDefinition definition)
        {
            ElementId hostMarkId = new ElementId(BuiltInParameter.REBAR_ELEM_HOST_MARK);
            for (int i = 0; i < definition.GetFieldCount(); i++)
            {
                ScheduleField field = definition.GetField(i);
                if (field.ParameterId == hostMarkId)
                    return field;
            }
            return null;
        }

        private static bool CanApplyEqualFilter(ScheduleDefinition definition, ScheduleField field)
        {
            return definition != null && field != null;
        }

        private static string UniqueName(string value, HashSet<string> names)
        {
            if (names == null || !names.Contains(value)) return value;
            for (int i = 2; ; i++)
            {
                string candidate = value + " (" + i + ")";
                if (!names.Contains(candidate)) return candidate;
            }
        }
    }
}
