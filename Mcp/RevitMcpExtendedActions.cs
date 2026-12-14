using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using ColumnRebarPro.V3;

namespace SDK_HD.KStruct.Mcp
{
    /// <summary>
    /// Các thao tác Revit nâng cao: cốt thép KStruct, biến đổi hình học, dựng hình mở rộng, hiển thị và gọi lệnh Revit/KStruct.
    /// </summary>
    internal static class RevitMcpExtendedActions
    {
        private const double FeetToMm = 304.8;
        private const double MmToFeet = 1.0 / 304.8;

        public static bool TryExecute(UIApplication uiApp, UIDocument uiDoc, Document doc, string action, Dictionary<string, object> args, out object result)
        {
            switch (action)
            {
                // KStruct Rebar & Rebar utilities
                case "reinforce_column":
                    result = ActionReinforceColumn(doc, args); return true;
                case "list_rebar_types":
                    result = ActionListRebarTypes(doc); return true;
                case "create_rebar_from_curves":
                    result = ActionCreateRebarFromCurves(doc, args); return true;

                // Transform & Edit
                case "move_elements":
                    result = ActionMoveElements(doc, args); return true;
                case "copy_elements":
                    result = ActionCopyElements(doc, args); return true;
                case "rotate_elements":
                    result = ActionRotateElements(doc, args); return true;
                case "mirror_elements":
                    result = ActionMirrorElements(doc, args); return true;
                case "change_type":
                    result = ActionChangeType(doc, args); return true;
                case "set_type_parameter":
                    result = ActionSetTypeParameter(doc, args); return true;
                case "pin_elements":
                    result = ActionPinElements(doc, args); return true;

                // Additional modeling & annotation
                case "create_wall":
                    result = ActionCreateWall(doc, args); return true;
                case "create_floor":
                    result = ActionCreateFloor(doc, args); return true;
                case "place_family_instance":
                    result = ActionPlaceFamilyInstance(doc, args); return true;
                case "create_text_note":
                    result = ActionCreateTextNote(uiDoc, doc, args); return true;
                case "create_detail_line":
                    result = ActionCreateDetailLine(uiDoc, doc, args); return true;

                // Views, visibility & Revit/KStruct commands
                case "list_views":
                    result = ActionListViews(doc, args); return true;
                case "list_family_types":
                    result = ActionListFamilyTypes(doc, args); return true;
                case "hide_elements":
                    result = ActionHideElements(uiDoc, doc, args, hide: true); return true;
                case "unhide_elements":
                    result = ActionHideElements(uiDoc, doc, args, hide: false); return true;
                case "isolate_elements":
                    result = ActionIsolateElements(uiDoc, doc, args); return true;
                case "reset_temporary_hide_isolate":
                    result = ActionResetTemporaryHideIsolate(uiDoc, doc); return true;
                case "set_view_crop":
                    result = ActionSetViewCrop(uiDoc, doc, args); return true;
                case "post_command":
                    result = ActionPostCommand(uiApp, args); return true;

                default:
                    result = null;
                    return false;
            }
        }

        private static object ActionReinforceColumn(Document doc, Dictionary<string, object> args)
        {
            List<long> ids = RevitMcpJson.GetLongList(args, "elementIds");
            string markFilter = RevitMcpJson.GetString(args, "mark");

            var columns = new List<FamilyInstance>();
            if (ids.Count > 0)
            {
                foreach (long id in ids)
                {
                    if (doc.GetElement(new ElementId(id)) is FamilyInstance fi &&
                        fi.Category?.Id.Value == (long)BuiltInCategory.OST_StructuralColumns)
                        columns.Add(fi);
                }
            }
            else if (!string.IsNullOrWhiteSpace(markFilter))
            {
                columns = new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_StructuralColumns)
                    .OfClass(typeof(FamilyInstance))
                    .Cast<FamilyInstance>()
                    .Where(c => string.Equals(
                        c.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString(),
                        markFilter.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (columns.Count == 0)
                throw new ArgumentException("Không tìm thấy cột kết cấu phù hợp. Truyền 'elementIds' hoặc 'mark' (vd: \"C1A\").");

            int cx = Math.Max(2, RevitMcpJson.GetInt(args, "cx", 2));
            int cy = Math.Max(2, RevitMcpJson.GetInt(args, "cy", 2));
            double mainDia = RevitMcpJson.GetDouble(args, "mainDiameterMm", 16.0);
            double tieDia = RevitMcpJson.GetDouble(args, "tieDiameterMm", 8.0);
            double tieSpacing = RevitMcpJson.GetDouble(args, "tieSpacingMm", 100.0);
            double tieSpacingMid = RevitMcpJson.GetDouble(args, "tieSpacingMidMm", tieSpacing);
            double endZone = RevitMcpJson.GetDouble(args, "endZoneMm", 500.0);
            double cover = RevitMcpJson.GetDouble(args, "coverMm", 25.0);
            bool replaceExisting = RevitMcpJson.GetBool(args, "replaceExisting", true);
            string tieStyleStr = (RevitMcpJson.GetString(args, "tieStyle", "Hook135") ?? "Hook135").Trim();

            var barTypes = new FilteredElementCollector(doc).OfClass(typeof(RebarBarType)).Cast<RebarBarType>().ToList();
            RebarBarType mainBarType = FindBarTypeByDiameter(barTypes, mainDia, RevitMcpJson.GetString(args, "mainBarTypeName"));
            RebarBarType tieBarType = FindBarTypeByDiameter(barTypes, tieDia, RevitMcpJson.GetString(args, "tieBarTypeName"));
            if (mainBarType == null)
                throw new InvalidOperationException($"Dự án không có RebarBarType đường kính D{mainDia}. Gọi action 'list_rebar_types' để xem danh sách.");
            if (tieBarType == null)
                throw new InvalidOperationException($"Dự án không có RebarBarType đường kính D{tieDia}. Gọi action 'list_rebar_types' để xem danh sách.");

            V3TieStyle tieStyle = string.Equals(tieStyleStr, "ClosedLoop", StringComparison.OrdinalIgnoreCase)
                ? V3TieStyle.ClosedLoop
                : V3TieStyle.Hook135;

            string hook135Id = string.Empty;
            if (tieStyle == V3TieStyle.Hook135)
            {
                hook135Id = V3ProjectRebar.SuggestHook(doc, tieBarType, 135, columns[0].Id) ?? string.Empty;
                if (string.IsNullOrEmpty(hook135Id))
                {
                    var firstHook = V3ProjectRebar.Hooks(doc, tieBarType)
                        .FirstOrDefault(h => h.TieStyle && h.Allowed && Math.Abs(h.Angle - 135.0 * Math.PI / 180.0) < 1e-3);
                    if (firstHook != null) hook135Id = firstHook.Id;
                    else tieStyle = V3TieStyle.ClosedLoop;
                }
            }

            bool foundationAnchor = RevitMcpJson.GetBool(args, "foundationAnchorEnabled", false);
            double foundationCover = RevitMcpJson.GetDouble(args, "foundationCoverMm", 50.0);
            double foundationAnchorLen = RevitMcpJson.GetDouble(args, "foundationAnchorLengthMm", 400.0);
            string anchorDirStr = (RevitMcpJson.GetString(args, "foundationAnchorDirection", "Outward") ?? "Outward").Trim();
            V3AnchorDirection anchorDir = string.Equals(anchorDirStr, "Inward", StringComparison.OrdinalIgnoreCase)
                ? V3AnchorDirection.Inward
                : V3AnchorDirection.Outward;

            var works = new List<V3SegmentWork>();
            foreach (FamilyInstance col in columns)
            {
                V3Geometry geo = V3GeometryReader.Read(col);
                var cfg = new V3RebarConfig
                {
                    Cx = cx,
                    Cy = cy,
                    MainDiameter = mainDia,
                    TieDiameter = tieDia,
                    MainBarTypeUniqueId = mainBarType.UniqueId,
                    TieBarTypeUniqueId = tieBarType.UniqueId,
                    Cover = cover,
                    EndZone = endZone,
                    EndSpacing = tieSpacing,
                    MidSpacing = tieSpacingMid,
                    TieLayout = V3TieLayout.MaximumSpacing,
                    TieStyle = tieStyle,
                    TieHook135UniqueId = hook135Id,
                    GroupLongBars = true,
                    GroupTies = true,
                    ShowJointTies = true,
                    Splice = V3SpliceStyle.None
                };

                var work = new V3SegmentWork
                {
                    Column = col,
                    Geometry = geo,
                    Config = cfg
                };
                if (foundationAnchor)
                {
                    V3FoundationAnchor.Attach(doc, work, new V3FoundationAnchorSettings
                    {
                        Enabled = true,
                        CoverMm = foundationCover,
                        AnchorLengthMm = foundationAnchorLen,
                        Direction = anchorDir
                    });
                }
                works.Add(work);
            }

            V3BuildReport report;
            using (var tx = new Transaction(doc, "KStruct MCP: Reinforce Column"))
            {
                tx.Start();
                report = V3RebarBuilder.Build(doc, works, replaceExisting);
                tx.Commit();
            }

            return new Dictionary<string, object>
            {
                ["columnCount"] = report.ColumnCount,
                ["columnIds"] = columns.Select(c => c.Id.Value).ToList(),
                ["mainBarType"] = mainBarType.Name,
                ["tieBarType"] = tieBarType.Name,
                ["tieStyle"] = tieStyle.ToString(),
                ["mainBars"] = report.MainBars,
                ["ties"] = report.Ties,
                ["crossTies"] = report.CrossTies,
                ["mainSets"] = report.MainSets,
                ["tieSets"] = report.TieSets,
                ["warnings"] = report.Warnings
            };
        }

        private static object ActionListRebarTypes(Document doc)
        {
            var barTypes = new FilteredElementCollector(doc).OfClass(typeof(RebarBarType)).Cast<RebarBarType>()
                .OrderBy(b => b.BarNominalDiameter)
                .Select(b => new Dictionary<string, object>
                {
                    ["id"] = b.Id.Value,
                    ["uniqueId"] = b.UniqueId,
                    ["name"] = b.Name,
                    ["diameterMm"] = Math.Round(b.BarNominalDiameter * FeetToMm, 2)
                }).ToList();

            var shapes = new FilteredElementCollector(doc).OfClass(typeof(RebarShape)).Cast<RebarShape>()
                .OrderBy(s => s.Name)
                .Select(s => new Dictionary<string, object>
                {
                    ["id"] = s.Id.Value,
                    ["name"] = s.Name,
                    ["style"] = s.RebarStyle.ToString()
                }).ToList();

            var hooks = new FilteredElementCollector(doc).OfClass(typeof(RebarHookType)).Cast<RebarHookType>()
                .OrderBy(h => h.Name)
                .Select(h => new Dictionary<string, object>
                {
                    ["id"] = h.Id.Value,
                    ["name"] = h.Name,
                    ["angleDeg"] = Math.Round(h.HookAngle * 180.0 / Math.PI, 1),
                    ["style"] = h.Style.ToString()
                }).ToList();

            return new Dictionary<string, object>
            {
                ["barTypes"] = barTypes,
                ["shapes"] = shapes,
                ["hooks"] = hooks
            };
        }

        private static object ActionCreateRebarFromCurves(Document doc, Dictionary<string, object> args)
        {
            long? hostIdVal = RevitMcpJson.GetNullableLong(args, "hostId");
            if (!hostIdVal.HasValue)
                throw new ArgumentException("Cần truyền 'hostId' (ElementId của cấu kiện chủ).");

            Element host = doc.GetElement(new ElementId(hostIdVal.Value));
            if (host == null)
                throw new ArgumentException($"Không tìm thấy host ID {hostIdVal.Value}.");

            double diaMm = RevitMcpJson.GetDouble(args, "diameterMm", 16.0);
            string barTypeName = RevitMcpJson.GetString(args, "barTypeName");
            var barTypes = new FilteredElementCollector(doc).OfClass(typeof(RebarBarType)).Cast<RebarBarType>().ToList();
            RebarBarType barType = FindBarTypeByDiameter(barTypes, diaMm, barTypeName);
            if (barType == null)
                throw new InvalidOperationException($"Không tìm thấy RebarBarType cho D{diaMm}.");

            List<double> normalArr = RevitMcpJson.GetDoubleList(args, "normal");
            XYZ normal = normalArr.Count >= 3
                ? new XYZ(normalArr[0], normalArr[1], normalArr[2]).Normalize()
                : XYZ.BasisX;

            var curves = ParseCurvesMm(args, "pointsMm");
            if (curves.Count == 0)
                throw new ArgumentException("Cần truyền 'pointsMm': mảng tối thiểu 2 điểm [[x,y,z], ...] theo mm.");

            string styleStr = RevitMcpJson.GetString(args, "style", "Standard");
            RebarStyle style = string.Equals(styleStr, "StirrupTie", StringComparison.OrdinalIgnoreCase)
                ? RebarStyle.StirrupTie
                : RebarStyle.Standard;

            int quantity = RevitMcpJson.GetInt(args, "quantity", 1);
            double spacingMm = RevitMcpJson.GetDouble(args, "spacingMm", 0.0);
            double arrayLengthMm = RevitMcpJson.GetDouble(args, "arrayLengthMm", 0.0);

            Rebar rebar;
            using (var tx = new Transaction(doc, "KStruct MCP: Create Rebar"))
            {
                tx.Start();
                rebar = Rebar.CreateFromCurves(
                    doc, style, barType, null, null, host, normal, curves,
                    RebarHookOrientation.Right, RebarHookOrientation.Right,
                    useExistingShapeIfPossible: true, createNewShape: true);

                if (rebar != null)
                {
                    var accessor = rebar.GetShapeDrivenAccessor();
                    if (spacingMm > 0 && arrayLengthMm > 0)
                        accessor.SetLayoutAsMaximumSpacing(spacingMm * MmToFeet, arrayLengthMm * MmToFeet, true, true, true);
                    else if (quantity > 1 && spacingMm > 0)
                        accessor.SetLayoutAsNumberWithSpacing(quantity, spacingMm * MmToFeet, true, true, true);
                    else if (quantity > 1 && arrayLengthMm > 0)
                        accessor.SetLayoutAsFixedNumber(quantity, arrayLengthMm * MmToFeet, true, true, true);
                }
                tx.Commit();
            }

            return new Dictionary<string, object>
            {
                ["id"] = rebar.Id.Value,
                ["barType"] = barType.Name,
                ["quantity"] = rebar.Quantity,
                ["totalLengthMm"] = Math.Round(rebar.TotalLength * FeetToMm, 1)
            };
        }

        private static object ActionMoveElements(Document doc, Dictionary<string, object> args)
        {
            var validIds = GetValidIds(doc, args);
            List<double> tr = RevitMcpJson.GetDoubleList(args, "translationMm");
            if (tr.Count < 3)
                throw new ArgumentException("Cần truyền 'translationMm': [dx, dy, dz] theo mm.");

            XYZ vec = new XYZ(tr[0] * MmToFeet, tr[1] * MmToFeet, tr[2] * MmToFeet);
            using (var tx = new Transaction(doc, "KStruct MCP: Move Elements"))
            {
                tx.Start();
                ElementTransformUtils.MoveElements(doc, validIds, vec);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["movedCount"] = validIds.Count };
        }

        private static object ActionCopyElements(Document doc, Dictionary<string, object> args)
        {
            var validIds = GetValidIds(doc, args);
            List<double> tr = RevitMcpJson.GetDoubleList(args, "translationMm");
            if (tr.Count < 3)
                throw new ArgumentException("Cần truyền 'translationMm': [dx, dy, dz] theo mm.");

            XYZ vec = new XYZ(tr[0] * MmToFeet, tr[1] * MmToFeet, tr[2] * MmToFeet);
            ICollection<ElementId> copied;
            using (var tx = new Transaction(doc, "KStruct MCP: Copy Elements"))
            {
                tx.Start();
                copied = ElementTransformUtils.CopyElements(doc, validIds, vec);
                tx.Commit();
            }
            return new Dictionary<string, object>
            {
                ["copiedCount"] = copied.Count,
                ["newElementIds"] = copied.Select(id => id.Value).ToList()
            };
        }

        private static object ActionRotateElements(Document doc, Dictionary<string, object> args)
        {
            var validIds = GetValidIds(doc, args);
            List<double> pt = RevitMcpJson.GetDoubleList(args, "axisPointMm");
            double angleDeg = RevitMcpJson.GetDouble(args, "angleDeg", 0.0);
            if (pt.Count < 2)
                throw new ArgumentException("Cần truyền 'axisPointMm': [x, y] hoặc [x, y, z] và 'angleDeg'.");

            XYZ origin = new XYZ(pt[0] * MmToFeet, pt[1] * MmToFeet, (pt.Count >= 3 ? pt[2] : 0) * MmToFeet);
            Line axis = Line.CreateBound(origin, origin + XYZ.BasisZ);
            using (var tx = new Transaction(doc, "KStruct MCP: Rotate Elements"))
            {
                tx.Start();
                ElementTransformUtils.RotateElements(doc, validIds, axis, angleDeg * Math.PI / 180.0);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["rotatedCount"] = validIds.Count, ["angleDeg"] = angleDeg };
        }

        private static object ActionMirrorElements(Document doc, Dictionary<string, object> args)
        {
            var validIds = GetValidIds(doc, args);
            List<double> origin = RevitMcpJson.GetDoubleList(args, "planeOriginMm");
            List<double> normal = RevitMcpJson.GetDoubleList(args, "planeNormal");
            bool mirrorCopies = RevitMcpJson.GetBool(args, "copy", true);
            if (origin.Count < 3 || normal.Count < 3)
                throw new ArgumentException("Cần truyền 'planeOriginMm': [x,y,z] và 'planeNormal': [nx,ny,nz].");

            Plane plane = Plane.CreateByNormalAndOrigin(
                new XYZ(normal[0], normal[1], normal[2]).Normalize(),
                new XYZ(origin[0] * MmToFeet, origin[1] * MmToFeet, origin[2] * MmToFeet));

            IList<ElementId> created;
            using (var tx = new Transaction(doc, "KStruct MCP: Mirror Elements"))
            {
                tx.Start();
                created = ElementTransformUtils.MirrorElements(doc, validIds, plane, mirrorCopies);
                tx.Commit();
            }
            return new Dictionary<string, object>
            {
                ["mirroredCount"] = validIds.Count,
                ["newElementIds"] = created?.Select(id => id.Value).ToList() ?? new List<long>()
            };
        }

        private static object ActionChangeType(Document doc, Dictionary<string, object> args)
        {
            var validIds = GetValidIds(doc, args);
            long? typeIdVal = RevitMcpJson.GetNullableLong(args, "typeId");
            string typeName = RevitMcpJson.GetString(args, "typeName");

            ElementId targetTypeId = ElementId.InvalidElementId;
            if (typeIdVal.HasValue)
            {
                targetTypeId = new ElementId(typeIdVal.Value);
            }
            else if (!string.IsNullOrWhiteSpace(typeName))
            {
                Element sample = doc.GetElement(validIds[0]);
                var validTypes = sample.GetValidTypes();
                foreach (ElementId tid in validTypes)
                {
                    ElementType et = doc.GetElement(tid) as ElementType;
                    if (et != null && (
                        string.Equals(et.Name, typeName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals($"{et.FamilyName}: {et.Name}", typeName, StringComparison.OrdinalIgnoreCase)))
                    {
                        targetTypeId = tid;
                        break;
                    }
                }
            }

            if (targetTypeId == ElementId.InvalidElementId || doc.GetElement(targetTypeId) == null)
                throw new ArgumentException("Không tìm thấy Type đích hợp lệ ('typeId' hoặc 'typeName').");

            int changed = 0;
            using (var tx = new Transaction(doc, "KStruct MCP: Change Type"))
            {
                tx.Start();
                foreach (ElementId id in validIds)
                {
                    Element elem = doc.GetElement(id);
                    if (elem != null && elem.IsValidType(targetTypeId))
                    {
                        elem.ChangeTypeId(targetTypeId);
                        changed++;
                    }
                }
                tx.Commit();
            }
            return new Dictionary<string, object> { ["changedCount"] = changed, ["typeId"] = targetTypeId.Value };
        }

        private static object ActionSetTypeParameter(Document doc, Dictionary<string, object> args)
        {
            List<long> typeIds = RevitMcpJson.GetLongList(args, "typeIds");
            if (typeIds.Count == 0)
            {
                foreach (long eid in RevitMcpJson.GetLongList(args, "elementIds"))
                {
                    Element elem = doc.GetElement(new ElementId(eid));
                    ElementId tid = elem?.GetTypeId();
                    if (tid != null && tid != ElementId.InvalidElementId && !typeIds.Contains(tid.Value))
                        typeIds.Add(tid.Value);
                }
            }
            string paramName = RevitMcpJson.GetString(args, "parameterName");
            if (typeIds.Count == 0 || string.IsNullOrWhiteSpace(paramName))
                throw new ArgumentException("Cần truyền 'typeIds' (hoặc 'elementIds'), 'parameterName' và 'value'.");

            args.TryGetValue("value", out object rawValue);
            int updated = 0;
            var errors = new List<string>();
            using (var tx = new Transaction(doc, "KStruct MCP: Set Type Parameter"))
            {
                tx.Start();
                foreach (long tid in typeIds)
                {
                    Element et = doc.GetElement(new ElementId(tid));
                    Parameter param = et?.LookupParameter(paramName);
                    if (param == null) { errors.Add($"Type {tid}: không có tham số '{paramName}'"); continue; }
                    if (param.IsReadOnly) { errors.Add($"Type {tid}: tham số '{paramName}' chỉ đọc"); continue; }
                    if (RevitMcpHandlers.TrySetParameterValue(param, rawValue)) updated++;
                    else errors.Add($"Type {tid}: không gán được giá trị cho '{paramName}'");
                }
                tx.Commit();
            }
            return new Dictionary<string, object> { ["updatedCount"] = updated, ["errors"] = errors };
        }

        private static object ActionPinElements(Document doc, Dictionary<string, object> args)
        {
            var validIds = GetValidIds(doc, args);
            bool pinned = RevitMcpJson.GetBool(args, "pinned", true);
            using (var tx = new Transaction(doc, "KStruct MCP: Pin Elements"))
            {
                tx.Start();
                foreach (ElementId id in validIds)
                {
                    Element e = doc.GetElement(id);
                    if (e != null) e.Pinned = pinned;
                }
                tx.Commit();
            }
            return new Dictionary<string, object> { ["count"] = validIds.Count, ["pinned"] = pinned };
        }

        private static object ActionCreateWall(Document doc, Dictionary<string, object> args)
        {
            List<double> start = RevitMcpJson.GetDoubleList(args, "startMm");
            List<double> end = RevitMcpJson.GetDoubleList(args, "endMm");
            if (start.Count < 2 || end.Count < 2)
                throw new ArgumentException("Cần truyền 'startMm': [x,y] và 'endMm': [x,y].");

            Level level = FindLevel(doc, RevitMcpJson.GetString(args, "levelName"));
            double heightMm = RevitMcpJson.GetDouble(args, "heightMm", 3000.0);
            bool structural = RevitMcpJson.GetBool(args, "structural", true);
            string typeName = RevitMcpJson.GetString(args, "wallTypeName");

            var wallTypes = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().ToList();
            WallType wt = !string.IsNullOrWhiteSpace(typeName)
                ? wallTypes.FirstOrDefault(w => w.Name.IndexOf(typeName, StringComparison.OrdinalIgnoreCase) >= 0) ?? wallTypes.FirstOrDefault()
                : wallTypes.FirstOrDefault();
            if (wt == null) throw new InvalidOperationException("Dự án không có WallType nào.");

            Line line = Line.CreateBound(
                new XYZ(start[0] * MmToFeet, start[1] * MmToFeet, level.Elevation),
                new XYZ(end[0] * MmToFeet, end[1] * MmToFeet, level.Elevation));

            Wall wall;
            using (var tx = new Transaction(doc, "KStruct MCP: Create Wall"))
            {
                tx.Start();
                wall = Wall.Create(doc, line, wt.Id, level.Id, heightMm * MmToFeet, 0, false, structural);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["id"] = wall.Id.Value, ["type"] = wt.Name, ["level"] = level.Name };
        }

        private static object ActionCreateFloor(Document doc, Dictionary<string, object> args)
        {
            var points = ParsePoints2DMm(args, "pointsMm");
            if (points.Count < 3)
                throw new ArgumentException("Cần truyền 'pointsMm': mảng tối thiểu 3 đỉnh [[x,y], ...] theo mm.");

            Level level = FindLevel(doc, RevitMcpJson.GetString(args, "levelName"));
            bool structural = RevitMcpJson.GetBool(args, "structural", true);
            string typeName = RevitMcpJson.GetString(args, "floorTypeName");

            var floorTypes = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().ToList();
            FloorType ft = !string.IsNullOrWhiteSpace(typeName)
                ? floorTypes.FirstOrDefault(f => f.Name.IndexOf(typeName, StringComparison.OrdinalIgnoreCase) >= 0) ?? floorTypes.FirstOrDefault()
                : floorTypes.FirstOrDefault();
            if (ft == null) throw new InvalidOperationException("Dự án không có FloorType nào.");

            var loop = new CurveLoop();
            for (int i = 0; i < points.Count; i++)
            {
                XYZ p0 = new XYZ(points[i].X, points[i].Y, level.Elevation);
                XYZ p1 = new XYZ(points[(i + 1) % points.Count].X, points[(i + 1) % points.Count].Y, level.Elevation);
                loop.Append(Line.CreateBound(p0, p1));
            }

            Floor floor;
            using (var tx = new Transaction(doc, "KStruct MCP: Create Floor"))
            {
                tx.Start();
                floor = Floor.Create(doc, new List<CurveLoop> { loop }, ft.Id, level.Id);
                Parameter sp = floor.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
                if (sp != null && !sp.IsReadOnly) sp.Set(structural ? 1 : 0);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["id"] = floor.Id.Value, ["type"] = ft.Name, ["level"] = level.Name };
        }

        private static object ActionPlaceFamilyInstance(Document doc, Dictionary<string, object> args)
        {
            List<double> pt = RevitMcpJson.GetDoubleList(args, "pointMm");
            if (pt.Count < 2)
                throw new ArgumentException("Cần truyền 'pointMm': [x, y] hoặc [x, y, z] theo mm.");

            string famName = RevitMcpJson.GetString(args, "familyName");
            string typeName = RevitMcpJson.GetString(args, "typeName");
            Level level = FindLevel(doc, RevitMcpJson.GetString(args, "levelName"));
            double rotDeg = RevitMcpJson.GetDouble(args, "rotationDeg", 0.0);

            var symbols = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>();
            FamilySymbol symbol = symbols.FirstOrDefault(s =>
                (string.IsNullOrWhiteSpace(famName) || s.FamilyName.IndexOf(famName, StringComparison.OrdinalIgnoreCase) >= 0) &&
                (string.IsNullOrWhiteSpace(typeName) || s.Name.IndexOf(typeName, StringComparison.OrdinalIgnoreCase) >= 0));
            if (symbol == null)
                throw new ArgumentException($"Không tìm thấy FamilySymbol (family='{famName}', type='{typeName}').");

            XYZ loc = new XYZ(pt[0] * MmToFeet, pt[1] * MmToFeet, pt.Count >= 3 ? pt[2] * MmToFeet : level.Elevation);
            FamilyInstance inst;
            using (var tx = new Transaction(doc, "KStruct MCP: Place Family Instance"))
            {
                tx.Start();
                if (!symbol.IsActive) symbol.Activate();
                inst = doc.Create.NewFamilyInstance(loc, symbol, level, StructuralType.NonStructural);
                if (Math.Abs(rotDeg) > 1e-6)
                    ElementTransformUtils.RotateElement(doc, inst.Id, Line.CreateBound(loc, loc + XYZ.BasisZ), rotDeg * Math.PI / 180.0);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["id"] = inst.Id.Value, ["family"] = symbol.FamilyName, ["type"] = symbol.Name };
        }

        private static object ActionCreateTextNote(UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            List<double> pt = RevitMcpJson.GetDoubleList(args, "pointMm");
            string text = RevitMcpJson.GetString(args, "text");
            if (pt.Count < 2 || string.IsNullOrWhiteSpace(text))
                throw new ArgumentException("Cần truyền 'pointMm': [x, y] và 'text'.");

            View view = ResolveView(uiDoc, doc, args);
            TextNoteType noteType = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault();
            if (noteType == null) throw new InvalidOperationException("Không tìm thấy TextNoteType.");

            TextNote note;
            using (var tx = new Transaction(doc, "KStruct MCP: Create TextNote"))
            {
                tx.Start();
                note = TextNote.Create(doc, view.Id, new XYZ(pt[0] * MmToFeet, pt[1] * MmToFeet, 0), text, noteType.Id);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["id"] = note.Id.Value, ["view"] = view.Name };
        }

        private static object ActionCreateDetailLine(UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            List<double> start = RevitMcpJson.GetDoubleList(args, "startMm");
            List<double> end = RevitMcpJson.GetDoubleList(args, "endMm");
            if (start.Count < 2 || end.Count < 2)
                throw new ArgumentException("Cần truyền 'startMm': [x, y] và 'endMm': [x, y].");

            View view = ResolveView(uiDoc, doc, args);
            Line geom = Line.CreateBound(
                new XYZ(start[0] * MmToFeet, start[1] * MmToFeet, 0),
                new XYZ(end[0] * MmToFeet, end[1] * MmToFeet, 0));

            DetailCurve curve;
            using (var tx = new Transaction(doc, "KStruct MCP: Create Detail Line"))
            {
                tx.Start();
                curve = doc.Create.NewDetailCurve(view, geom);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["id"] = curve.Id.Value, ["view"] = view.Name };
        }

        private static object ActionListViews(Document doc, Dictionary<string, object> args)
        {
            string typeFilter = RevitMcpJson.GetString(args, "viewType");
            string nameContains = RevitMcpJson.GetString(args, "nameContains");
            int maxCount = Math.Max(1, Math.Min(500, RevitMcpJson.GetInt(args, "maxCount", 200)));

            var views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(v => !v.IsTemplate)
                .Where(v => string.IsNullOrWhiteSpace(typeFilter) || v.ViewType.ToString().IndexOf(typeFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                .Where(v => string.IsNullOrWhiteSpace(nameContains) || v.Name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                .Take(maxCount)
                .Select(v => new Dictionary<string, object>
                {
                    ["id"] = v.Id.Value,
                    ["name"] = v.Name,
                    ["viewType"] = v.ViewType.ToString(),
                    ["scale"] = v.Scale,
                    ["level"] = v.GenLevel?.Name ?? string.Empty
                }).ToList();

            return new Dictionary<string, object> { ["count"] = views.Count, ["views"] = views };
        }

        private static object ActionListFamilyTypes(Document doc, Dictionary<string, object> args)
        {
            string catFilter = RevitMcpJson.GetString(args, "category");
            string nameContains = RevitMcpJson.GetString(args, "nameContains");
            int maxCount = Math.Max(1, Math.Min(500, RevitMcpJson.GetInt(args, "maxCount", 200)));

            var collector = new FilteredElementCollector(doc).OfClass(typeof(ElementType));
            if (!string.IsNullOrWhiteSpace(catFilter) && RevitMcpHandlers.TryResolveCategory(catFilter, out BuiltInCategory bic))
                collector.OfCategory(bic);

            var types = collector.Cast<ElementType>()
                .Where(et => string.IsNullOrWhiteSpace(nameContains) ||
                    (et.Name ?? "").IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (et.FamilyName ?? "").IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                .Take(maxCount)
                .Select(et => new Dictionary<string, object>
                {
                    ["id"] = et.Id.Value,
                    ["category"] = et.Category?.Name ?? string.Empty,
                    ["family"] = et.FamilyName ?? string.Empty,
                    ["type"] = et.Name ?? string.Empty
                }).ToList();

            return new Dictionary<string, object> { ["count"] = types.Count, ["types"] = types };
        }

        private static object ActionHideElements(UIDocument uiDoc, Document doc, Dictionary<string, object> args, bool hide)
        {
            var validIds = GetValidIds(doc, args);
            View view = ResolveView(uiDoc, doc, args);
            using (var tx = new Transaction(doc, hide ? "KStruct MCP: Hide Elements" : "KStruct MCP: Unhide Elements"))
            {
                tx.Start();
                if (hide) view.HideElements(validIds);
                else view.UnhideElements(validIds);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["count"] = validIds.Count, ["hidden"] = hide, ["view"] = view.Name };
        }

        private static object ActionIsolateElements(UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            var validIds = GetValidIds(doc, args);
            View view = ResolveView(uiDoc, doc, args);
            using (var tx = new Transaction(doc, "KStruct MCP: Isolate Elements"))
            {
                tx.Start();
                view.IsolateElementsTemporary(validIds);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["isolatedCount"] = validIds.Count, ["view"] = view.Name };
        }

        private static object ActionResetTemporaryHideIsolate(UIDocument uiDoc, Document doc)
        {
            View view = uiDoc.ActiveView;
            using (var tx = new Transaction(doc, "KStruct MCP: Reset Temp Hide/Isolate"))
            {
                tx.Start();
                view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                tx.Commit();
            }
            return new Dictionary<string, object> { ["ok"] = true, ["view"] = view.Name };
        }

        private static object ActionSetViewCrop(UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            View view = ResolveView(uiDoc, doc, args);
            BoundingBoxXYZ box = view.CropBox;
            if (box == null)
                throw new InvalidOperationException($"View '{view.Name}' không có CropBox.");

            double minX = box.Min.X;
            double maxX = box.Max.X;
            double minY = box.Min.Y;
            double maxY = box.Max.Y;

            double trimLeftMm = RevitMcpJson.GetDouble(args, "trimLeftMm", 0.0);
            double trimRightMm = RevitMcpJson.GetDouble(args, "trimRightMm", 0.0);
            double trimBottomMm = RevitMcpJson.GetDouble(args, "trimBottomMm", 0.0);
            double trimTopMm = RevitMcpJson.GetDouble(args, "trimTopMm", 0.0);
            double targetWidthMm = RevitMcpJson.GetDouble(args, "widthMm", 0.0);

            if (targetWidthMm > 0)
            {
                double midX = (minX + maxX) * 0.5;
                double half = (targetWidthMm * MmToFeet) * 0.5;
                minX = midX - half;
                maxX = midX + half;
            }
            else
            {
                minX += trimLeftMm * MmToFeet;
                maxX -= trimRightMm * MmToFeet;
            }

            minY += trimBottomMm * MmToFeet;
            maxY -= trimTopMm * MmToFeet;

            if (maxX <= minX + 1e-3 || maxY <= minY + 1e-3)
                throw new ArgumentException("Kích thước CropBox sau khi điều chỉnh không hợp lệ.");

            using (var tx = new Transaction(doc, "KStruct MCP: Set View CropBox"))
            {
                tx.Start();
                view.CropBoxActive = true;
                var updated = new BoundingBoxXYZ
                {
                    Transform = box.Transform,
                    Min = new XYZ(minX, minY, box.Min.Z),
                    Max = new XYZ(maxX, maxY, box.Max.Z)
                };
                view.CropBox = updated;
                tx.Commit();
            }

            BoundingBoxXYZ after = view.CropBox;
            return new Dictionary<string, object>
            {
                ["viewId"] = view.Id.Value,
                ["viewName"] = view.Name,
                ["widthMm"] = Math.Round((after.Max.X - after.Min.X) * FeetToMm, 1),
                ["heightMm"] = Math.Round((after.Max.Y - after.Min.Y) * FeetToMm, 1)
            };
        }

        private static object ActionPostCommand(UIApplication uiApp, Dictionary<string, object> args)
        {
            string cmdName = RevitMcpJson.GetString(args, "commandName");
            if (string.IsNullOrWhiteSpace(cmdName))
                throw new ArgumentException("Cần truyền 'commandName' (tên PostableCommand hoặc RevitCommandId).");

            RevitCommandId cmdId = null;
            if (Enum.TryParse(cmdName.Trim(), true, out PostableCommand postable))
                cmdId = RevitCommandId.LookupPostableCommandId(postable);
            else
                cmdId = RevitCommandId.LookupCommandId(cmdName.Trim());

            if (cmdId == null)
                throw new ArgumentException($"Không tìm thấy lệnh Revit '{cmdName}'.");

            if (!uiApp.CanPostCommand(cmdId))
                throw new InvalidOperationException($"Lệnh '{cmdName}' hiện không khả dụng trong ngữ cảnh view hiện tại.");

            uiApp.PostCommand(cmdId);
            return new Dictionary<string, object> { ["posted"] = true, ["commandName"] = cmdName, ["commandId"] = cmdId.Name };
        }

        private static List<ElementId> GetValidIds(Document doc, Dictionary<string, object> args)
        {
            var valid = RevitMcpJson.GetLongList(args, "elementIds")
                .Select(id => new ElementId(id))
                .Where(id => doc.GetElement(id) != null)
                .ToList();
            if (valid.Count == 0)
                throw new ArgumentException("Cần truyền danh sách 'elementIds' hợp lệ.");
            return valid;
        }

        private static Level FindLevel(Document doc, string levelName)
        {
            var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList();
            Level level = !string.IsNullOrWhiteSpace(levelName)
                ? levels.FirstOrDefault(l => string.Equals(l.Name, levelName, StringComparison.OrdinalIgnoreCase))
                : levels.FirstOrDefault();
            if (level == null)
                throw new ArgumentException($"Không tìm thấy Level '{levelName}'.");
            return level;
        }

        private static View ResolveView(UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            long? viewId = RevitMcpJson.GetNullableLong(args, "viewId");
            if (viewId.HasValue && doc.GetElement(new ElementId(viewId.Value)) is View v)
                return v;
            if (uiDoc.ActiveView == null)
                throw new InvalidOperationException("Không xác định được ActiveView.");
            return uiDoc.ActiveView;
        }

        private static RebarBarType FindBarTypeByDiameter(List<RebarBarType> barTypes, double targetDiaMm, string preferredName)
        {
            if (!string.IsNullOrWhiteSpace(preferredName))
            {
                var byName = barTypes.FirstOrDefault(b => string.Equals(b.Name, preferredName, StringComparison.OrdinalIgnoreCase))
                    ?? barTypes.FirstOrDefault(b => b.Name.IndexOf(preferredName, StringComparison.OrdinalIgnoreCase) >= 0);
                if (byName != null) return byName;
            }
            return barTypes
                .OrderBy(b => Math.Abs(b.BarNominalDiameter * FeetToMm - targetDiaMm))
                .FirstOrDefault(b => Math.Abs(b.BarNominalDiameter * FeetToMm - targetDiaMm) <= 0.6);
        }

        private static List<Curve> ParseCurvesMm(Dictionary<string, object> args, string key)
        {
            var curves = new List<Curve>();
            if (args == null || !args.TryGetValue(key, out object raw) || !(raw is System.Collections.IEnumerable seq))
                return curves;

            var pts = new List<XYZ>();
            foreach (object item in seq)
            {
                if (item is System.Collections.IEnumerable coords)
                {
                    var vals = new List<double>();
                    foreach (object c in coords)
                        vals.Add(Convert.ToDouble(c, CultureInfo.InvariantCulture));
                    if (vals.Count >= 3)
                        pts.Add(new XYZ(vals[0] * MmToFeet, vals[1] * MmToFeet, vals[2] * MmToFeet));
                }
            }
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                if (pts[i].DistanceTo(pts[i + 1]) > 1e-4)
                    curves.Add(Line.CreateBound(pts[i], pts[i + 1]));
            }
            return curves;
        }

        private static List<XYZ> ParsePoints2DMm(Dictionary<string, object> args, string key)
        {
            var pts = new List<XYZ>();
            if (args == null || !args.TryGetValue(key, out object raw) || !(raw is System.Collections.IEnumerable seq))
                return pts;

            foreach (object item in seq)
            {
                if (item is System.Collections.IEnumerable coords)
                {
                    var vals = new List<double>();
                    foreach (object c in coords)
                        vals.Add(Convert.ToDouble(c, CultureInfo.InvariantCulture));
                    if (vals.Count >= 2)
                        pts.Add(new XYZ(vals[0] * MmToFeet, vals[1] * MmToFeet, 0));
                }
            }
            return pts;
        }
    }
}
