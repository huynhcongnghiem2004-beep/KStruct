using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class ExportSheetSampleJsonCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document == null || ui.Document.IsFamilyDocument)
            {
                TaskDialog.Show("KStruct - Xuất mẫu Sheet JSON", "Hãy mở file dự án Revit (.rvt) trước khi chạy lệnh.");
                return Result.Cancelled;
            }

            Document doc = ui.Document;
            View activeView = ui.ActiveView;
            if (activeView == null)
            {
                TaskDialog.Show("KStruct - Xuất mẫu Sheet JSON", "Không đọc được Active View.");
                return Result.Cancelled;
            }

            try
            {
                var sb = new StringBuilder(32768);
                int totalDims = 0, totalTags = 0, totalNotes = 0, totalDetails = 0, viewCount = 0;

                sb.AppendLine("{");
                WriteProp(sb, 1, "documentTitle", doc.Title ?? "", true);
                WriteProp(sb, 1, "activeViewType", activeView.ViewType.ToString(), true);
                WriteProp(sb, 1, "activeViewName", activeView.Name ?? "", true);

                var targetViews = new List<Tuple<Viewport, View>>();
                if (activeView is ViewSheet sheet)
                {
                    sb.AppendLine("  \"sheet\": {");
                    WriteProp(sb, 2, "sheetNumber", sheet.SheetNumber ?? "", true);
                    WriteProp(sb, 2, "sheetName", sheet.Name ?? "", true);
                    BoundingBoxUV outline = sheet.Outline;
                    double wMm = outline != null ? FtToMm(outline.Max.U - outline.Min.U) : 0;
                    double hMm = outline != null ? FtToMm(outline.Max.V - outline.Min.V) : 0;
                    WriteNum(sb, 2, "widthMm", wMm, true);
                    WriteNum(sb, 2, "heightMm", hMm, true);
                    FamilyInstance tb = new FilteredElementCollector(doc, sheet.Id)
                        .OfCategory(BuiltInCategory.OST_TitleBlocks).OfClass(typeof(FamilyInstance))
                        .Cast<FamilyInstance>().FirstOrDefault();
                    WriteProp(sb, 2, "titleBlockFamily", tb?.Symbol?.FamilyName ?? "", true);
                    WriteProp(sb, 2, "titleBlockType", tb?.Symbol?.Name ?? "", false);
                    sb.AppendLine("  },");

                    foreach (ElementId vpId in sheet.GetAllViewports())
                    {
                        Viewport vp = doc.GetElement(vpId) as Viewport;
                        View v = vp != null ? doc.GetElement(vp.ViewId) as View : null;
                        if (vp != null && v != null) targetViews.Add(Tuple.Create(vp, v));
                    }
                }
                else
                {
                    targetViews.Add(Tuple.Create<Viewport, View>(null, activeView));
                }

                sb.AppendLine("  \"views\": [");
                for (int i = 0; i < targetViews.Count; i++)
                {
                    Viewport vp = targetViews[i].Item1;
                    View view = targetViews[i].Item2;
                    viewCount++;
                    ExportView(doc, vp, view, sb, ref totalDims, ref totalTags, ref totalNotes, ref totalDetails);
                    sb.AppendLine(i + 1 < targetViews.Count ? "    }," : "    }");
                }
                sb.AppendLine("  ]");
                sb.AppendLine("}");

                string outputPath = ResolveOutputPath(activeView);
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
                File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(false));

                TaskDialog.Show("KStruct - Xuất mẫu Sheet JSON",
                    "Đã xuất xong dữ liệu mẫu!\n\n" +
                    "File: " + outputPath + "\n" +
                    "Số view: " + viewCount + "\n" +
                    "Dimensions: " + totalDims + " | Tags: " + totalTags + "\n" +
                    "TextNotes: " + totalNotes + " | Detail Items: " + totalDetails);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Xuất mẫu Sheet JSON", "Lỗi khi xuất JSON:\n" + ex.Message);
                return Result.Failed;
            }
        }

        private static string ResolveOutputPath(View activeView)
        {
            string workspaceDocs = @"D:\SDK_HD\KStruct\docs";
            if (Directory.Exists(workspaceDocs))
                return Path.Combine(workspaceDocs, "mr_khoa_sheet_sample.json");
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string tag = activeView is ViewSheet s ? s.SheetNumber : activeView.Name;
            foreach (char c in Path.GetInvalidFileNameChars()) tag = (tag ?? "view").Replace(c, '_');
            return Path.Combine(docs, "KStruct_SheetSample_" + tag + ".json");
        }

        private static void ExportView(Document doc, Viewport vp, View view, StringBuilder sb,
            ref int totalDims, ref int totalTags, ref int totalNotes, ref int totalDetails)
        {
            sb.AppendLine("    {");
            WriteProp(sb, 3, "name", view.Name ?? "", true);
            WriteProp(sb, 3, "viewType", view.ViewType.ToString(), true);
            WriteBool(sb, 3, "isCallout", view.IsCallout, true);
            WriteNum(sb, 3, "scale", view.Scale, true);
            WriteProp(sb, 3, "detailLevel", view.DetailLevel.ToString(), true);
            WriteProp(sb, 3, "discipline", view.Discipline.ToString(), true);
            View tpl = view.ViewTemplateId != ElementId.InvalidElementId ? doc.GetElement(view.ViewTemplateId) as View : null;
            WriteProp(sb, 3, "viewTemplate", tpl?.Name ?? "", true);
            Parameter farMode = view.get_Parameter(BuiltInParameter.VIEWER_BOUND_FAR_CLIPPING);
            Parameter farOff = view.get_Parameter(BuiltInParameter.VIEWER_BOUND_OFFSET_FAR);
            WriteNum(sb, 3, "farClippingMode", farMode != null && farMode.HasValue ? farMode.AsInteger() : -1, true);
            WriteNum(sb, 3, "farClipOffsetMm", farOff != null && farOff.HasValue ? FtToMm(farOff.AsDouble()) : -1, true);
            WriteBool(sb, 3, "cropBoxActive", view.CropBoxActive, true);
            Parameter annActive = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
            WriteBool(sb, 3, "annotationCropActive", annActive != null && annActive.AsInteger() != 0, true);

            var cropMgr = view.GetCropRegionShapeManager();
            if (cropMgr != null && cropMgr.CanHaveAnnotationCrop)
            {
                sb.AppendLine("      \"annotationCropOffsetsMm\": {");
                WriteNum(sb, 4, "left", FtToMm(cropMgr.LeftAnnotationCropOffset), true);
                WriteNum(sb, 4, "right", FtToMm(cropMgr.RightAnnotationCropOffset), true);
                WriteNum(sb, 4, "top", FtToMm(cropMgr.TopAnnotationCropOffset), true);
                WriteNum(sb, 4, "bottom", FtToMm(cropMgr.BottomAnnotationCropOffset), false);
                sb.AppendLine("      },");
            }

            if (vp != null)
            {
                Outline box = vp.GetBoxOutline();
                Outline lbl = vp.GetLabelOutline();
                XYZ center = vp.GetBoxCenter();
                ElementType vpType = doc.GetElement(vp.GetTypeId()) as ElementType;
                sb.AppendLine("      \"viewport\": {");
                WriteProp(sb, 4, "typeName", vpType?.Name ?? "", true);
                WriteNum(sb, 4, "centerXmm", FtToMm(center.X), true);
                WriteNum(sb, 4, "centerYmm", FtToMm(center.Y), true);
                WriteNum(sb, 4, "widthMm", box != null ? FtToMm(box.MaximumPoint.X - box.MinimumPoint.X) : 0, true);
                WriteNum(sb, 4, "heightMm", box != null ? FtToMm(box.MaximumPoint.Y - box.MinimumPoint.Y) : 0, true);
                WriteNum(sb, 4, "labelWidthMm", lbl != null ? FtToMm(lbl.MaximumPoint.X - lbl.MinimumPoint.X) : 0, false);
                sb.AppendLine("      },");
            }

            XYZ right = SafeNormalize(view.RightDirection, XYZ.BasisX);
            XYZ up = SafeNormalize(view.UpDirection, XYZ.BasisY);
            XYZ origin = view.Origin ?? XYZ.Zero;

            // Collect visible structural foundations to compute footing bounds in view coordinates.
            var foundations = new FilteredElementCollector(doc, view.Id)
                .OfCategory(BuiltInCategory.OST_StructuralFoundation)
                .WhereElementIsNotElementType().OfType<FamilyInstance>().ToList();
            double? hostMinU = null, hostMaxU = null, hostMinV = null, hostMaxV = null;
            sb.AppendLine("      \"foundations\": [");
            for (int i = 0; i < foundations.Count; i++)
            {
                FamilyInstance f = foundations[i];
                BoundingBoxXYZ bb = f.get_BoundingBox(view) ?? f.get_BoundingBox(null);
                double minU = 0, maxU = 0, minV = 0, maxV = 0;
                if (bb != null)
                {
                    ProjectBox(bb, origin, right, up, out minU, out maxU, out minV, out maxV);
                    if (!hostMinU.HasValue || (maxU - minU) * (maxV - minV) > (hostMaxU.Value - hostMinU.Value) * (hostMaxV.Value - hostMinV.Value))
                    {
                        hostMinU = minU; hostMaxU = maxU; hostMinV = minV; hostMaxV = maxV;
                    }
                }
                sb.Append("        {");
                sb.Append("\"id\":").Append(f.Id.Value).Append(",");
                sb.Append("\"family\":").Append(J(f.Symbol?.FamilyName ?? "")).Append(",");
                sb.Append("\"type\":").Append(J(f.Symbol?.Name ?? "")).Append(",");
                sb.Append("\"uMinMm\":").Append(F(FtToMm(minU))).Append(",\"uMaxMm\":").Append(F(FtToMm(maxU))).Append(",");
                sb.Append("\"vMinMm\":").Append(F(FtToMm(minV))).Append(",\"vMaxMm\":").Append(F(FtToMm(maxV)));
                sb.AppendLine(i + 1 < foundations.Count ? "}," : "}");
            }
            sb.AppendLine("      ],");

            // Dimensions
            var dims = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Dimension))
                .Cast<Dimension>().Where(d => d.OwnerViewId == view.Id).ToList();
            totalDims += dims.Count;
            sb.AppendLine("      \"dimensions\": [");
            for (int i = 0; i < dims.Count; i++)
            {
                Dimension d = dims[i];
                var segVals = new List<string>();
                if (d.NumberOfSegments > 0)
                {
                    foreach (DimensionSegment seg in d.Segments)
                        segVals.Add(seg.Value.HasValue ? F(FtToMm(seg.Value.Value)) : "null");
                }
                else if (d.Value.HasValue)
                {
                    segVals.Add(F(FtToMm(d.Value.Value)));
                }
                var refCats = new List<string>();
                if (d.References != null)
                {
                    foreach (Reference r in d.References)
                    {
                        Element el = doc.GetElement(r.ElementId);
                        refCats.Add(el?.Category?.Name ?? el?.GetType().Name ?? "?");
                    }
                }
                string orient = "Other";
                double paperOffsetMm = 0;
                XYZ dimOrigin = null;
                if (d.Curve is Line line)
                {
                    XYZ dir = SafeNormalize(line.Direction, right);
                    dimOrigin = line.Origin;
                    if (Math.Abs(dir.DotProduct(right)) > 0.98)
                    {
                        orient = "Horizontal";
                        if (hostMinV.HasValue && hostMaxV.HasValue)
                        {
                            double v = (dimOrigin - origin).DotProduct(up);
                            double distFt = v > hostMaxV.Value ? v - hostMaxV.Value : (v < hostMinV.Value ? hostMinV.Value - v : 0);
                            paperOffsetMm = FtToMm(distFt) / Math.Max(1, view.Scale);
                        }
                    }
                    else if (Math.Abs(dir.DotProduct(up)) > 0.98)
                    {
                        orient = "Vertical";
                        if (hostMinU.HasValue && hostMaxU.HasValue)
                        {
                            double u = (dimOrigin - origin).DotProduct(right);
                            double distFt = u > hostMaxU.Value ? u - hostMaxU.Value : (u < hostMinU.Value ? hostMinU.Value - u : 0);
                            paperOffsetMm = FtToMm(distFt) / Math.Max(1, view.Scale);
                        }
                    }
                }
                sb.Append("        {");
                sb.Append("\"id\":").Append(d.Id.Value).Append(",");
                sb.Append("\"typeName\":").Append(J(d.DimensionType?.Name ?? "")).Append(",");
                sb.Append("\"styleType\":").Append(J(d.DimensionType?.StyleType.ToString() ?? "")).Append(",");
                sb.Append("\"orientation\":").Append(J(orient)).Append(",");
                sb.Append("\"paperOffsetFromFootingMm\":").Append(F(paperOffsetMm)).Append(",");
                sb.Append("\"segmentsMm\":[").Append(string.Join(",", segVals)).Append("],");
                sb.Append("\"refCategories\":[").Append(string.Join(",", refCats.Select(J))).Append("]");
                sb.AppendLine(i + 1 < dims.Count ? "}," : "}");
            }
            sb.AppendLine("      ],");

            // IndependentTags
            var tags = new FilteredElementCollector(doc, view.Id).OfClass(typeof(IndependentTag))
                .Cast<IndependentTag>().Where(t => t.OwnerViewId == view.Id).ToList();
            totalTags += tags.Count;
            sb.AppendLine("      \"independentTags\": [");
            for (int i = 0; i < tags.Count; i++)
            {
                IndependentTag t = tags[i];
                ElementType tt = doc.GetElement(t.GetTypeId()) as ElementType;
                string taggedCat = "";
                XYZ head = null, end = null, elbow = null;
                bool hasElbow = false;
                try { head = t.TagHeadPosition; } catch { }
                try
                {
                    Reference tr = t.GetTaggedReferences().FirstOrDefault();
                    if (tr != null)
                    {
                        Element te = doc.GetElement(tr.ElementId);
                        taggedCat = te?.Category?.Name ?? te?.GetType().Name ?? "";
                        if (t.HasLeader)
                        {
                            try { end = t.GetLeaderEnd(tr); } catch { }
                            try { hasElbow = t.HasLeaderElbow(tr); if (hasElbow) elbow = t.GetLeaderElbow(tr); } catch { }
                        }
                    }
                }
                catch { }
                double headPaperDxMm = 0, headPaperDyMm = 0;
                if (head != null && hostMinU.HasValue && hostMaxU.HasValue && hostMinV.HasValue && hostMaxV.HasValue)
                {
                    double u = (head - origin).DotProduct(right);
                    double v = (head - origin).DotProduct(up);
                    double du = u > hostMaxU.Value ? u - hostMaxU.Value : (u < hostMinU.Value ? u - hostMinU.Value : 0);
                    double dv = v > hostMaxV.Value ? v - hostMaxV.Value : (v < hostMinV.Value ? v - hostMinV.Value : 0);
                    headPaperDxMm = FtToMm(du) / Math.Max(1, view.Scale);
                    headPaperDyMm = FtToMm(dv) / Math.Max(1, view.Scale);
                }
                string tagText = "";
                try { tagText = t.TagText ?? ""; } catch { }
                sb.Append("        {");
                sb.Append("\"id\":").Append(t.Id.Value).Append(",");
                sb.Append("\"category\":").Append(J(t.Category?.Name ?? "")).Append(",");
                sb.Append("\"family\":").Append(J(tt?.FamilyName ?? "")).Append(",");
                sb.Append("\"type\":").Append(J(tt?.Name ?? "")).Append(",");
                sb.Append("\"tagText\":").Append(J(tagText)).Append(",");
                sb.Append("\"taggedCategory\":").Append(J(taggedCat)).Append(",");
                sb.Append("\"orientation\":").Append(J(t.TagOrientation.ToString())).Append(",");
                sb.Append("\"hasLeader\":").Append(t.HasLeader ? "true" : "false").Append(",");
                sb.Append("\"leaderEndCondition\":").Append(J(t.LeaderEndCondition.ToString())).Append(",");
                sb.Append("\"hasElbow\":").Append(hasElbow ? "true" : "false").Append(",");
                sb.Append("\"headPaperOffsetFromFootingMm\":{\"du\":").Append(F(headPaperDxMm)).Append(",\"dv\":").Append(F(headPaperDyMm)).Append("},");
                sb.Append("\"headViewMm\":").Append(PtJson(head, origin, right, up)).Append(",");
                sb.Append("\"elbowViewMm\":").Append(PtJson(elbow, origin, right, up)).Append(",");
                sb.Append("\"endViewMm\":").Append(PtJson(end, origin, right, up));
                sb.AppendLine(i + 1 < tags.Count ? "}," : "}");
            }
            sb.AppendLine("      ],");

            // MultiReferenceAnnotations
            var mras = new FilteredElementCollector(doc, view.Id).OfClass(typeof(MultiReferenceAnnotation))
                .Cast<MultiReferenceAnnotation>().ToList();
            sb.AppendLine("      \"multiReferenceAnnotations\": [");
            for (int i = 0; i < mras.Count; i++)
            {
                MultiReferenceAnnotation m = mras[i];
                var mType = doc.GetElement(m.GetTypeId()) as MultiReferenceAnnotationType;
                var dimStyle = mType != null ? doc.GetElement(mType.DimensionStyleId) as DimensionType : null;
                var tagType = mType != null ? doc.GetElement(mType.TagTypeId) as ElementType : null;
                sb.Append("        {");
                sb.Append("\"id\":").Append(m.Id.Value).Append(",");
                sb.Append("\"typeName\":").Append(J(mType?.Name ?? "")).Append(",");
                sb.Append("\"dimensionStyle\":").Append(J(dimStyle?.Name ?? "")).Append(",");
                sb.Append("\"tagFamily\":").Append(J(tagType?.FamilyName ?? "")).Append(",");
                sb.Append("\"tagType\":").Append(J(tagType?.Name ?? ""));
                sb.AppendLine(i + 1 < mras.Count ? "}," : "}");
            }
            sb.AppendLine("      ],");

            // TextNotes
            var notes = new FilteredElementCollector(doc, view.Id).OfClass(typeof(TextNote))
                .Cast<TextNote>().Where(n => n.OwnerViewId == view.Id).ToList();
            totalNotes += notes.Count;
            sb.AppendLine("      \"textNotes\": [");
            for (int i = 0; i < notes.Count; i++)
            {
                TextNote n = notes[i];
                var nt = doc.GetElement(n.GetTypeId()) as TextNoteType;
                sb.Append("        {");
                sb.Append("\"id\":").Append(n.Id.Value).Append(",");
                sb.Append("\"typeName\":").Append(J(nt?.Name ?? "")).Append(",");
                sb.Append("\"text\":").Append(J((n.Text ?? "").Trim())).Append(",");
                sb.Append("\"coordViewMm\":").Append(PtJson(n.Coord, origin, right, up));
                sb.AppendLine(i + 1 < notes.Count ? "}," : "}");
            }
            sb.AppendLine("      ],");

            // Detail Items
            var details = new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_DetailComponents)
                .OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().ToList();
            totalDetails += details.Count;
            sb.AppendLine("      \"detailItems\": [");
            for (int i = 0; i < details.Count; i++)
            {
                FamilyInstance d = details[i];
                XYZ loc = (d.Location as LocationPoint)?.Point;
                sb.Append("        {");
                sb.Append("\"id\":").Append(d.Id.Value).Append(",");
                sb.Append("\"family\":").Append(J(d.Symbol?.FamilyName ?? "")).Append(",");
                sb.Append("\"type\":").Append(J(d.Symbol?.Name ?? "")).Append(",");
                sb.Append("\"locationViewMm\":").Append(PtJson(loc, origin, right, up));
                sb.AppendLine(i + 1 < details.Count ? "}," : "}");
            }
            sb.AppendLine("      ],");

            // Rebar count summary
            var rebars = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Rebar)).Cast<Rebar>().ToList();
            WriteNum(sb, 3, "visibleRebarCount", rebars.Count, false);
        }

        private static void ProjectBox(BoundingBoxXYZ bb, XYZ origin, XYZ right, XYZ up,
            out double minU, out double maxU, out double minV, out double maxV)
        {
            Transform t = bb.Transform ?? Transform.Identity;
            minU = double.MaxValue; maxU = double.MinValue;
            minV = double.MaxValue; maxV = double.MinValue;
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                XYZ p = t.OfPoint(new XYZ(x == 0 ? bb.Min.X : bb.Max.X, y == 0 ? bb.Min.Y : bb.Max.Y, z == 0 ? bb.Min.Z : bb.Max.Z));
                double u = (p - origin).DotProduct(right);
                double v = (p - origin).DotProduct(up);
                if (u < minU) minU = u; if (u > maxU) maxU = u;
                if (v < minV) minV = v; if (v > maxV) maxV = v;
            }
        }

        private static string PtJson(XYZ p, XYZ origin, XYZ right, XYZ up)
        {
            if (p == null) return "null";
            double u = FtToMm((p - origin).DotProduct(right));
            double v = FtToMm((p - origin).DotProduct(up));
            return "{\"u\":" + F(u) + ",\"v\":" + F(v) + "}";
        }

        private static XYZ SafeNormalize(XYZ v, XYZ fallback) =>
            v != null && v.GetLength() > 1e-9 ? v.Normalize() : fallback;

        private static double FtToMm(double feet) =>
            UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters);

        private static string F(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? "0" : Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);

        private static string J(string s)
        {
            if (s == null) return "\"\"";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static void WriteProp(StringBuilder sb, int indent, string name, string value, bool comma) =>
            sb.Append(new string(' ', indent * 2)).Append(J(name)).Append(": ").Append(J(value)).AppendLine(comma ? "," : "");

        private static void WriteNum(StringBuilder sb, int indent, string name, double value, bool comma) =>
            sb.Append(new string(' ', indent * 2)).Append(J(name)).Append(": ").Append(F(value)).AppendLine(comma ? "," : "");

        private static void WriteBool(StringBuilder sb, int indent, string name, bool value, bool comma) =>
            sb.Append(new string(' ', indent * 2)).Append(J(name)).Append(": ").Append(value ? "true" : "false").AppendLine(comma ? "," : "");
    }
}
