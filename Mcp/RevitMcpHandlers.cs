using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Mcp
{
    /// <summary>
    /// Thực thi các phương thức MCP trên luồng chính của Revit API.
    /// Đơn vị giao tiếp với AI: milimét (mm) cho tọa độ/chiều dài, mét (m) / m2 / m3 / kg cho bóc tách.
    /// </summary>
    internal static class RevitMcpHandlers
    {
        private const double FeetToMm = 304.8;
        private const double MmToFeet = 1.0 / 304.8;
        private const double FeetToMeters = 0.3048;
        private const double SqFeetToSqMeters = 0.3048 * 0.3048;
        private const double CuFeetToCuMeters = 0.3048 * 0.3048 * 0.3048;
        private const double SteelDensityKgPerM3 = 7850.0;

        public static object Execute(UIApplication uiApp, RevitMcpRequest request)
        {
            if (uiApp == null)
                throw new InvalidOperationException("Không truy cập được UIApplication của Revit.");

            string method = (request.Method ?? string.Empty).Trim().ToLowerInvariant();
            if (method == "get_api_docs")
                return GetApiDocs();

            UIDocument uiDoc = uiApp.ActiveUIDocument;
            if (uiDoc == null || uiDoc.Document == null)
                throw new InvalidOperationException("Chưa có tài liệu Revit nào đang mở. Hãy mở một file dự án (.rvt) trong Revit.");

            Document doc = uiDoc.Document;
            Dictionary<string, object> p = request.Params ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            switch (method)
            {
                case "get_model_info":
                    return GetModelInfo(uiApp, uiDoc, doc);
                case "get_selection":
                    return GetSelection(uiDoc, doc);
                case "query_elements":
                    return QueryElements(uiDoc, doc, p);
                case "inspect_elements":
                    return InspectElements(doc, p);
                case "measure_and_takeoff":
                    return MeasureAndTakeoff(doc, p);
                case "execute_action":
                    return ExecuteAction(uiApp, uiDoc, doc, p);
                case "batch_execute":
                    return BatchExecute(uiApp, uiDoc, doc, p);
                case "run_csharp":
                    return RevitMcpCSharpRunner.Execute(uiApp, uiDoc, doc, p);
                default:
                    throw new NotSupportedException($"Method không được hỗ trợ: {request.Method}");
            }
        }

        private static object GetModelInfo(UIApplication uiApp, UIDocument uiDoc, Document doc)
        {
            var levels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .Select(l => new Dictionary<string, object>
                {
                    ["id"] = l.Id.Value,
                    ["name"] = l.Name,
                    ["elevationMm"] = Math.Round(l.Elevation * FeetToMm, 2)
                })
                .ToList();

            var grids = new FilteredElementCollector(doc)
                .OfClass(typeof(Grid))
                .Cast<Grid>()
                .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .Take(100)
                .Select(g => new Dictionary<string, object>
                {
                    ["id"] = g.Id.Value,
                    ["name"] = g.Name
                })
                .ToList();

            View activeView = uiDoc.ActiveView;
            var activeViewInfo = activeView == null ? null : new Dictionary<string, object>
            {
                ["id"] = activeView.Id.Value,
                ["name"] = activeView.Name,
                ["viewType"] = activeView.ViewType.ToString(),
                ["scale"] = activeView.Scale,
                ["level"] = activeView.GenLevel?.Name
            };

            var counts = new Dictionary<string, object>
            {
                ["structuralColumns"] = CountCategory(doc, BuiltInCategory.OST_StructuralColumns),
                ["structuralFraming"] = CountCategory(doc, BuiltInCategory.OST_StructuralFraming),
                ["structuralFoundations"] = CountCategory(doc, BuiltInCategory.OST_StructuralFoundation),
                ["floors"] = CountCategory(doc, BuiltInCategory.OST_Floors),
                ["walls"] = CountCategory(doc, BuiltInCategory.OST_Walls),
                ["rebar"] = CountCategory(doc, BuiltInCategory.OST_Rebar),
                ["grids"] = grids.Count,
                ["levels"] = levels.Count,
                ["sheets"] = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).GetElementCount(),
                ["views"] = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Count(v => !v.IsTemplate)
            };

            return new Dictionary<string, object>
            {
                ["title"] = doc.Title,
                ["pathName"] = doc.PathName ?? string.Empty,
                ["isFamilyDocument"] = doc.IsFamilyDocument,
                ["isWorkshared"] = doc.IsWorkshared,
                ["revitVersion"] = uiApp.Application.VersionName,
                ["revitBuild"] = uiApp.Application.VersionBuild,
                ["activeView"] = activeViewInfo,
                ["selectedCount"] = uiDoc.Selection.GetElementIds().Count,
                ["counts"] = counts,
                ["levels"] = levels,
                ["grids"] = grids
            };
        }

        private static object GetSelection(UIDocument uiDoc, Document doc)
        {
            ICollection<ElementId> ids = uiDoc.Selection.GetElementIds();
            var items = new List<Dictionary<string, object>>();
            foreach (ElementId id in ids)
            {
                Element elem = doc.GetElement(id);
                if (elem != null)
                    items.Add(SummarizeElement(doc, elem));
            }

            return new Dictionary<string, object>
            {
                ["count"] = items.Count,
                ["elements"] = items
            };
        }

        private static object QueryElements(UIDocument uiDoc, Document doc, Dictionary<string, object> p)
        {
            string categoryFilter = RevitMcpJson.GetString(p, "category");
            string levelFilter = RevitMcpJson.GetString(p, "levelName");
            string familyFilter = RevitMcpJson.GetString(p, "familyName");
            string typeFilter = RevitMcpJson.GetString(p, "typeName");
            string nameContains = RevitMcpJson.GetString(p, "nameContains");
            bool activeViewOnly = RevitMcpJson.GetBool(p, "activeViewOnly", false);
            int maxCount = Math.Max(1, Math.Min(1000, RevitMcpJson.GetInt(p, "maxCount", 200)));

            FilteredElementCollector collector = activeViewOnly && uiDoc.ActiveView != null
                ? new FilteredElementCollector(doc, uiDoc.ActiveView.Id)
                : new FilteredElementCollector(doc);

            collector.WhereElementIsNotElementType();

            if (!string.IsNullOrWhiteSpace(categoryFilter))
            {
                if (TryResolveCategory(categoryFilter, out BuiltInCategory bic))
                {
                    collector.OfCategory(bic);
                }
                else
                {
                    Category matched = FindCategoryByName(doc, categoryFilter);
                    if (matched == null)
                        throw new ArgumentException($"Không tìm thấy category '{categoryFilter}'. Hỗ trợ: StructuralColumns, StructuralFraming, StructuralFoundation, Floors, Walls, Rebar, Grids, Levels, Views, Sheets hoặc tên BuiltInCategory.");
                    collector.OfCategoryId(matched.Id);
                }
            }
            else
            {
                var defaultCats = new List<BuiltInCategory>
                {
                    BuiltInCategory.OST_StructuralColumns,
                    BuiltInCategory.OST_StructuralFraming,
                    BuiltInCategory.OST_StructuralFoundation,
                    BuiltInCategory.OST_Floors,
                    BuiltInCategory.OST_Walls,
                    BuiltInCategory.OST_Rebar
                };
                collector.WherePasses(new ElementMulticategoryFilter(defaultCats));
            }

            var results = new List<Dictionary<string, object>>();
            int totalMatched = 0;

            foreach (Element elem in collector)
            {
                if (elem == null) continue;

                string elemLevel = GetElementLevelName(doc, elem);
                if (!string.IsNullOrWhiteSpace(levelFilter) &&
                    (elemLevel == null || elemLevel.IndexOf(levelFilter, StringComparison.OrdinalIgnoreCase) < 0))
                    continue;

                GetFamilyAndType(doc, elem, out string famName, out string typName);
                if (!string.IsNullOrWhiteSpace(familyFilter) &&
                    (famName == null || famName.IndexOf(familyFilter, StringComparison.OrdinalIgnoreCase) < 0))
                    continue;

                if (!string.IsNullOrWhiteSpace(typeFilter) &&
                    (typName == null || typName.IndexOf(typeFilter, StringComparison.OrdinalIgnoreCase) < 0))
                    continue;

                if (!string.IsNullOrWhiteSpace(nameContains))
                {
                    string mark = elem.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? string.Empty;
                    bool hit = (elem.Name ?? string.Empty).IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               (famName ?? string.Empty).IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               (typName ?? string.Empty).IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               mark.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hit) continue;
                }

                totalMatched++;
                if (results.Count < maxCount)
                    results.Add(SummarizeElement(doc, elem));
            }

            return new Dictionary<string, object>
            {
                ["totalMatched"] = totalMatched,
                ["returnedCount"] = results.Count,
                ["truncated"] = totalMatched > results.Count,
                ["elements"] = results
            };
        }

        private static object InspectElements(Document doc, Dictionary<string, object> p)
        {
            List<long> ids = RevitMcpJson.GetLongList(p, "elementIds");
            if (ids.Count == 0)
                throw new ArgumentException("Cần truyền danh sách 'elementIds' (mảng số nguyên ID cấu kiện Revit).");

            var inspected = new List<Dictionary<string, object>>();
            var missing = new List<long>();

            foreach (long rawId in ids.Take(100))
            {
                Element elem = doc.GetElement(new ElementId(rawId));
                if (elem == null)
                {
                    missing.Add(rawId);
                    continue;
                }

                Dictionary<string, object> info = SummarizeElement(doc, elem);
                var parameters = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

                foreach (Parameter param in elem.Parameters)
                {
                    if (param == null || param.Definition == null) continue;
                    string pName = param.Definition.Name;
                    if (string.IsNullOrWhiteSpace(pName) || parameters.ContainsKey(pName)) continue;

                    string display = GetParameterDisplayValue(doc, param);
                    if (display != null)
                        parameters[pName] = display;
                }

                info["parameters"] = parameters;
                info["location"] = DescribeLocation(elem);

                if (elem is Rebar rebar)
                {
                    info["rebar"] = new Dictionary<string, object>
                    {
                        ["hostId"] = rebar.GetHostId()?.Value,
                        ["quantity"] = rebar.Quantity,
                        ["totalLengthMm"] = Math.Round(rebar.TotalLength * FeetToMm, 1),
                        ["layoutRule"] = rebar.LayoutRule.ToString()
                    };
                }

                inspected.Add(info);
            }

            return new Dictionary<string, object>
            {
                ["count"] = inspected.Count,
                ["missingIds"] = missing,
                ["elements"] = inspected
            };
        }

        private static object MeasureAndTakeoff(Document doc, Dictionary<string, object> p)
        {
            string categoryFilter = RevitMcpJson.GetString(p, "category");
            string levelFilter = RevitMcpJson.GetString(p, "levelName");

            var categories = new List<BuiltInCategory>();
            if (!string.IsNullOrWhiteSpace(categoryFilter) && TryResolveCategory(categoryFilter, out BuiltInCategory single))
            {
                categories.Add(single);
            }
            else
            {
                categories.AddRange(new[]
                {
                    BuiltInCategory.OST_StructuralColumns,
                    BuiltInCategory.OST_StructuralFraming,
                    BuiltInCategory.OST_StructuralFoundation,
                    BuiltInCategory.OST_Floors,
                    BuiltInCategory.OST_Walls,
                    BuiltInCategory.OST_Rebar
                });
            }

            var groups = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            double grandVolumeM3 = 0;
            double grandRebarKg = 0;
            int totalElements = 0;

            foreach (BuiltInCategory bic in categories)
            {
                var elems = new FilteredElementCollector(doc)
                    .OfCategory(bic)
                    .WhereElementIsNotElementType();

                foreach (Element elem in elems)
                {
                    if (!string.IsNullOrWhiteSpace(levelFilter))
                    {
                        string lvl = GetElementLevelName(doc, elem);
                        if (lvl == null || lvl.IndexOf(levelFilter, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                    }

                    totalElements++;
                    GetFamilyAndType(doc, elem, out string famName, out string typName);
                    string catName = elem.Category?.Name ?? bic.ToString();
                    string key = $"{catName} | {typName ?? elem.Name}";

                    if (!groups.TryGetValue(key, out Dictionary<string, object> bucket))
                    {
                        bucket = new Dictionary<string, object>
                        {
                            ["category"] = catName,
                            ["family"] = famName ?? string.Empty,
                            ["type"] = typName ?? elem.Name ?? string.Empty,
                            ["count"] = 0,
                            ["volumeM3"] = 0.0,
                            ["areaM2"] = 0.0,
                            ["lengthM"] = 0.0,
                            ["rebarWeightKg"] = 0.0
                        };
                        groups[key] = bucket;
                    }

                    bucket["count"] = (int)bucket["count"] + 1;

                    double volFt3 = elem.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED)?.AsDouble() ?? 0.0;
                    double volM3 = volFt3 * CuFeetToCuMeters;
                    bucket["volumeM3"] = Math.Round((double)bucket["volumeM3"] + volM3, 4);
                    if (bic != BuiltInCategory.OST_Rebar)
                        grandVolumeM3 += volM3;

                    double areaFt2 = elem.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED)?.AsDouble() ?? 0.0;
                    bucket["areaM2"] = Math.Round((double)bucket["areaM2"] + areaFt2 * SqFeetToSqMeters, 3);

                    double lenFt = elem.get_Parameter(BuiltInParameter.CURVE_ELEM_LENGTH)?.AsDouble()
                        ?? elem.get_Parameter(BuiltInParameter.INSTANCE_LENGTH_PARAM)?.AsDouble()
                        ?? 0.0;
                    if (elem is Rebar rebar)
                    {
                        double totalLenM = rebar.TotalLength * FeetToMeters;
                        bucket["lengthM"] = Math.Round((double)bucket["lengthM"] + totalLenM, 3);
                        double diamM = GetRebarDiameterMeters(doc, rebar);
                        double weightKg = Math.PI * (diamM * diamM / 4.0) * totalLenM * SteelDensityKgPerM3;
                        bucket["rebarWeightKg"] = Math.Round((double)bucket["rebarWeightKg"] + weightKg, 2);
                        grandRebarKg += weightKg;
                    }
                    else if (lenFt > 0)
                    {
                        bucket["lengthM"] = Math.Round((double)bucket["lengthM"] + lenFt * FeetToMeters, 3);
                    }
                }
            }

            return new Dictionary<string, object>
            {
                ["totalElements"] = totalElements,
                ["totalConcreteVolumeM3"] = Math.Round(grandVolumeM3, 3),
                ["totalRebarWeightKg"] = Math.Round(grandRebarKg, 2),
                ["groups"] = groups.Values.OrderBy(g => g["category"].ToString()).ThenBy(g => g["type"].ToString()).ToList()
            };
        }

        private static object ExecuteAction(UIApplication uiApp, UIDocument uiDoc, Document doc, Dictionary<string, object> p)
        {
            string action = (RevitMcpJson.GetString(p, "action") ?? string.Empty).Trim().ToLowerInvariant();
            Dictionary<string, object> args = RevitMcpJson.GetDict(p, "parameters") ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            switch (action)
            {
                case "select_elements":
                    return ActionSelectElements(uiDoc, doc, args);
                case "zoom_to_elements":
                    return ActionZoomToElements(uiDoc, doc, args);
                case "set_active_view":
                    return ActionSetActiveView(uiDoc, doc, args);
                case "set_parameter":
                    return ActionSetParameter(doc, args);
                case "create_level":
                    return ActionCreateLevel(doc, args);
                case "create_grid":
                    return ActionCreateGrid(doc, args);
                case "create_column":
                    return ActionCreateColumn(doc, args);
                case "create_beam":
                    return ActionCreateBeam(doc, args);
                case "delete_elements":
                    return ActionDeleteElements(doc, args);
                case "run_csharp":
                    return RevitMcpCSharpRunner.Execute(uiApp, uiDoc, doc, args);
                default:
                    Type actionProviderType = KStructModuleRegistry.ResolveCommandType(
                        "SDK_HD.KStruct.Mcp.ColumnMcpActionProvider");
                    var actionProvider = (IKStructMcpActionProvider)Activator.CreateInstance(actionProviderType);
                    if (actionProvider.TryExecute(uiApp, uiDoc, doc, action, args, out object extResult))
                        return extResult;
                    throw new NotSupportedException($"Action không được hỗ trợ: '{action}'. Gọi revit_get_api_docs để xem danh sách action.");
            }
        }

        private static object BatchExecute(UIApplication uiApp, UIDocument uiDoc, Document doc, Dictionary<string, object> p)
        {
            List<Dictionary<string, object>> actions = RevitMcpJson.GetDictList(p, "actions");
            if (actions.Count == 0)
                throw new ArgumentException("Cần truyền mảng 'actions' không rỗng.");

            var results = new List<Dictionary<string, object>>();
            int succeeded = 0;

            for (int i = 0; i < actions.Count; i++)
            {
                Dictionary<string, object> step = actions[i];
                string actionName = RevitMcpJson.GetString(step, "action") ?? string.Empty;
                try
                {
                    object res = ExecuteAction(uiApp, uiDoc, doc, step);
                    succeeded++;
                    results.Add(new Dictionary<string, object>
                    {
                        ["index"] = i,
                        ["action"] = actionName,
                        ["ok"] = true,
                        ["result"] = res
                    });
                }
                catch (Exception ex)
                {
                    results.Add(new Dictionary<string, object>
                    {
                        ["index"] = i,
                        ["action"] = actionName,
                        ["ok"] = false,
                        ["error"] = ex.Message
                    });
                }
            }

            return new Dictionary<string, object>
            {
                ["total"] = actions.Count,
                ["succeeded"] = succeeded,
                ["failed"] = actions.Count - succeeded,
                ["results"] = results
            };
        }

        private static object ActionSelectElements(UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            List<long> ids = RevitMcpJson.GetLongList(args, "elementIds");
            var validIds = ids.Select(id => new ElementId(id)).Where(id => doc.GetElement(id) != null).ToList();
            uiDoc.Selection.SetElementIds(validIds);
            return new Dictionary<string, object>
            {
                ["selectedCount"] = validIds.Count,
                ["selectedIds"] = validIds.Select(x => x.Value).ToList()
            };
        }

        private static object ActionZoomToElements(UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            List<long> ids = RevitMcpJson.GetLongList(args, "elementIds");
            var validIds = ids.Select(id => new ElementId(id)).Where(id => doc.GetElement(id) != null).ToList();
            if (validIds.Count == 0)
                throw new ArgumentException("Không có elementIds hợp lệ để zoom.");
            uiDoc.ShowElements(validIds);
            return new Dictionary<string, object>
            {
                ["zoomedCount"] = validIds.Count
            };
        }

        private static object ActionSetActiveView(UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            View target = null;
            long? viewId = RevitMcpJson.GetNullableLong(args, "viewId");
            string viewName = RevitMcpJson.GetString(args, "viewName");

            if (viewId.HasValue)
                target = doc.GetElement(new ElementId(viewId.Value)) as View;
            else if (!string.IsNullOrWhiteSpace(viewName))
                target = new FilteredElementCollector(doc)
                    .OfClass(typeof(View))
                    .Cast<View>()
                    .FirstOrDefault(v => !v.IsTemplate && string.Equals(v.Name, viewName, StringComparison.OrdinalIgnoreCase));

            if (target == null || target.IsTemplate)
                throw new ArgumentException("Không tìm thấy view hợp lệ.");

            uiDoc.ActiveView = target;
            return new Dictionary<string, object>
            {
                ["activeViewId"] = target.Id.Value,
                ["activeViewName"] = target.Name,
                ["viewType"] = target.ViewType.ToString()
            };
        }

        private static object ActionSetParameter(Document doc, Dictionary<string, object> args)
        {
            List<long> ids = RevitMcpJson.GetLongList(args, "elementIds");
            string paramName = RevitMcpJson.GetString(args, "parameterName");
            if (ids.Count == 0 || string.IsNullOrWhiteSpace(paramName))
                throw new ArgumentException("Cần truyền 'elementIds', 'parameterName' và 'value'.");

            args.TryGetValue("value", out object rawValue);
            int updated = 0;
            var errors = new List<string>();

            using (var tx = new Transaction(doc, "KStruct MCP: Set Parameter"))
            {
                tx.Start();
                foreach (long id in ids)
                {
                    Element elem = doc.GetElement(new ElementId(id));
                    if (elem == null) { errors.Add($"ID {id}: không tồn tại"); continue; }
                    Parameter param = elem.LookupParameter(paramName);
                    if (param == null) { errors.Add($"ID {id}: không có tham số '{paramName}'"); continue; }
                    if (param.IsReadOnly) { errors.Add($"ID {id}: tham số '{paramName}' chỉ đọc"); continue; }

                    bool ok = TrySetParameterValue(param, rawValue);
                    if (ok) updated++;
                    else errors.Add($"ID {id}: không gán được giá trị cho '{paramName}'");
                }
                tx.Commit();
            }

            return new Dictionary<string, object>
            {
                ["updatedCount"] = updated,
                ["errors"] = errors
            };
        }

        private static object ActionCreateLevel(Document doc, Dictionary<string, object> args)
        {
            double elevationMm = RevitMcpJson.GetDouble(args, "elevationMm", 0.0);
            string name = RevitMcpJson.GetString(args, "name");

            Level created;
            using (var tx = new Transaction(doc, "KStruct MCP: Create Level"))
            {
                tx.Start();
                created = Level.Create(doc, elevationMm * MmToFeet);
                if (!string.IsNullOrWhiteSpace(name))
                    created.Name = name;
                tx.Commit();
            }

            return new Dictionary<string, object>
            {
                ["id"] = created.Id.Value,
                ["name"] = created.Name,
                ["elevationMm"] = Math.Round(created.Elevation * FeetToMm, 2)
            };
        }

        private static object ActionCreateGrid(Document doc, Dictionary<string, object> args)
        {
            List<double> start = RevitMcpJson.GetDoubleList(args, "startMm");
            List<double> end = RevitMcpJson.GetDoubleList(args, "endMm");
            string name = RevitMcpJson.GetString(args, "name");

            if (start.Count < 2 || end.Count < 2)
                throw new ArgumentException("Cần truyền 'startMm': [x, y] và 'endMm': [x, y] (đơn vị mm).");

            XYZ p1 = new XYZ(start[0] * MmToFeet, start[1] * MmToFeet, 0);
            XYZ p2 = new XYZ(end[0] * MmToFeet, end[1] * MmToFeet, 0);
            if (p1.DistanceTo(p2) < 1e-4)
                throw new ArgumentException("Điểm đầu và điểm cuối của lưới trục trùng nhau.");

            Grid grid;
            using (var tx = new Transaction(doc, "KStruct MCP: Create Grid"))
            {
                tx.Start();
                grid = Grid.Create(doc, Line.CreateBound(p1, p2));
                if (!string.IsNullOrWhiteSpace(name))
                    grid.Name = name;
                tx.Commit();
            }

            return new Dictionary<string, object>
            {
                ["id"] = grid.Id.Value,
                ["name"] = grid.Name
            };
        }

        private static object ActionCreateColumn(Document doc, Dictionary<string, object> args)
        {
            List<double> point = RevitMcpJson.GetDoubleList(args, "pointMm");
            if (point.Count < 2)
                throw new ArgumentException("Cần truyền 'pointMm': [x, y] (đơn vị mm).");

            string baseLevelName = RevitMcpJson.GetString(args, "baseLevel");
            string topLevelName = RevitMcpJson.GetString(args, "topLevel");
            string typeName = RevitMcpJson.GetString(args, "typeName");

            var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList();
            Level baseLevel = !string.IsNullOrWhiteSpace(baseLevelName)
                ? levels.FirstOrDefault(l => string.Equals(l.Name, baseLevelName, StringComparison.OrdinalIgnoreCase))
                : levels.FirstOrDefault();
            if (baseLevel == null)
                throw new ArgumentException("Không tìm thấy tầng chân cột (baseLevel).");

            Level topLevel = !string.IsNullOrWhiteSpace(topLevelName)
                ? levels.FirstOrDefault(l => string.Equals(l.Name, topLevelName, StringComparison.OrdinalIgnoreCase))
                : levels.FirstOrDefault(l => l.Elevation > baseLevel.Elevation);

            FamilySymbol symbol = FindFamilySymbol(doc, BuiltInCategory.OST_StructuralColumns, typeName);
            if (symbol == null)
                throw new InvalidOperationException("Dự án chưa có FamilySymbol cột kết cấu nào.");

            FamilyInstance col;
            using (var tx = new Transaction(doc, "KStruct MCP: Create Structural Column"))
            {
                tx.Start();
                if (!symbol.IsActive) symbol.Activate();
                XYZ loc = new XYZ(point[0] * MmToFeet, point[1] * MmToFeet, baseLevel.Elevation);
                col = doc.Create.NewFamilyInstance(loc, symbol, baseLevel, StructuralType.Column);
                if (topLevel != null)
                {
                    Parameter topParam = col.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM);
                    if (topParam != null && !topParam.IsReadOnly)
                        topParam.Set(topLevel.Id);
                }
                tx.Commit();
            }

            return SummarizeElement(doc, col);
        }

        private static object ActionCreateBeam(Document doc, Dictionary<string, object> args)
        {
            List<double> start = RevitMcpJson.GetDoubleList(args, "startMm");
            List<double> end = RevitMcpJson.GetDoubleList(args, "endMm");
            if (start.Count < 2 || end.Count < 2)
                throw new ArgumentException("Cần truyền 'startMm': [x, y] và 'endMm': [x, y] (đơn vị mm).");

            string levelName = RevitMcpJson.GetString(args, "levelName");
            string typeName = RevitMcpJson.GetString(args, "typeName");

            var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList();
            Level level = !string.IsNullOrWhiteSpace(levelName)
                ? levels.FirstOrDefault(l => string.Equals(l.Name, levelName, StringComparison.OrdinalIgnoreCase))
                : levels.FirstOrDefault();
            if (level == null)
                throw new ArgumentException("Không tìm thấy tầng đặt dầm (levelName).");

            FamilySymbol symbol = FindFamilySymbol(doc, BuiltInCategory.OST_StructuralFraming, typeName);
            if (symbol == null)
                throw new InvalidOperationException("Dự án chưa có FamilySymbol dầm kết cấu nào.");

            XYZ p1 = new XYZ(start[0] * MmToFeet, start[1] * MmToFeet, level.Elevation);
            XYZ p2 = new XYZ(end[0] * MmToFeet, end[1] * MmToFeet, level.Elevation);
            if (p1.DistanceTo(p2) < 1e-4)
                throw new ArgumentException("Điểm đầu và điểm cuối dầm trùng nhau.");

            FamilyInstance beam;
            using (var tx = new Transaction(doc, "KStruct MCP: Create Structural Beam"))
            {
                tx.Start();
                if (!symbol.IsActive) symbol.Activate();
                beam = doc.Create.NewFamilyInstance(Line.CreateBound(p1, p2), symbol, level, StructuralType.Beam);
                tx.Commit();
            }

            return SummarizeElement(doc, beam);
        }

        private static object ActionDeleteElements(Document doc, Dictionary<string, object> args)
        {
            List<long> ids = RevitMcpJson.GetLongList(args, "elementIds");
            var validIds = ids.Select(id => new ElementId(id)).Where(id => doc.GetElement(id) != null).ToList();
            if (validIds.Count == 0)
                throw new ArgumentException("Không có elementIds hợp lệ để xóa.");

            ICollection<ElementId> deleted;
            using (var tx = new Transaction(doc, "KStruct MCP: Delete Elements"))
            {
                tx.Start();
                deleted = doc.Delete(validIds);
                tx.Commit();
            }

            return new Dictionary<string, object>
            {
                ["deletedCount"] = deleted.Count
            };
        }

        public static object GetApiDocs()
        {
            return new Dictionary<string, object>
            {
                ["server"] = "KStruct Revit MCP Bridge v2 (Revit 2024)",
                ["transport"] = "STDIO JSON-RPC 2.0 -> TCP 127.0.0.1:9878",
                ["units"] = "Coordinates/lengths in mm; takeoff in m, m2, m3, kg",
                ["methods"] = new[]
                {
                    "get_model_info",
                    "get_selection",
                    "query_elements",
                    "inspect_elements",
                    "measure_and_takeoff",
                    "execute_action",
                    "batch_execute",
                    "run_csharp",
                    "get_api_docs"
                },
                ["actions"] = new Dictionary<string, object>
                {
                    ["reinforce_column"] = "mark|elementIds, cx, cy, mainDiameterMm, tieDiameterMm, tieSpacingMm, tieSpacingMidMm?, endZoneMm?, coverMm?, tieStyle?, replaceExisting?",
                    ["list_rebar_types"] = "{}",
                    ["create_rebar_from_curves"] = "hostId, pointsMm: [[x,y,z],...], diameterMm?, barTypeName?, normal?, style?, quantity?, spacingMm?, arrayLengthMm?",
                    ["select_elements"] = "elementIds: long[]",
                    ["zoom_to_elements"] = "elementIds: long[]",
                    ["set_active_view"] = "viewId? | viewName?",
                    ["set_parameter"] = "elementIds: long[], parameterName, value",
                    ["set_type_parameter"] = "typeIds|elementIds, parameterName, value",
                    ["change_type"] = "elementIds: long[], typeId? | typeName?",
                    ["move_elements"] = "elementIds: long[], translationMm: [dx,dy,dz]",
                    ["copy_elements"] = "elementIds: long[], translationMm: [dx,dy,dz]",
                    ["rotate_elements"] = "elementIds: long[], axisPointMm: [x,y,z?], angleDeg",
                    ["mirror_elements"] = "elementIds: long[], planeOriginMm: [x,y,z], planeNormal: [nx,ny,nz], copy?",
                    ["pin_elements"] = "elementIds: long[], pinned: bool",
                    ["create_level"] = "elevationMm, name?",
                    ["create_grid"] = "startMm: [x,y], endMm: [x,y], name?",
                    ["create_column"] = "pointMm: [x,y], baseLevel?, topLevel?, typeName?",
                    ["create_beam"] = "startMm: [x,y], endMm: [x,y], levelName?, typeName?",
                    ["create_wall"] = "startMm: [x,y], endMm: [x,y], levelName?, heightMm?, wallTypeName?, structural?",
                    ["create_floor"] = "pointsMm: [[x,y],...], levelName?, floorTypeName?, structural?",
                    ["place_family_instance"] = "pointMm: [x,y,z?], familyName?, typeName?, levelName?, rotationDeg?",
                    ["create_text_note"] = "pointMm: [x,y], text, viewId?",
                    ["create_detail_line"] = "startMm: [x,y], endMm: [x,y], viewId?",
                    ["delete_elements"] = "elementIds: long[]",
                    ["list_views"] = "viewType?, nameContains?, maxCount?",
                    ["list_family_types"] = "category?, nameContains?, maxCount?",
                    ["hide_elements"] = "elementIds: long[], viewId?",
                    ["unhide_elements"] = "elementIds: long[], viewId?",
                    ["isolate_elements"] = "elementIds: long[], viewId?",
                    ["reset_temporary_hide_isolate"] = "{}",
                    ["set_view_crop"] = "viewId?, widthMm?, trimLeftMm?, trimRightMm?, trimBottomMm?, trimTopMm?",
                    ["post_command"] = "commandName (PostableCommand or RevitCommandId)",
                    ["run_csharp"] = "code: string, useTransaction?: bool, transactionName?: string, usings?: string[]"
                }
            };
        }

        private static int CountCategory(Document doc, BuiltInCategory bic)
            => new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType().GetElementCount();

        private static Dictionary<string, object> SummarizeElement(Document doc, Element elem)
        {
            GetFamilyAndType(doc, elem, out string famName, out string typName);
            BoundingBoxXYZ bb = elem.get_BoundingBox(null);
            Dictionary<string, object> bbox = bb == null ? null : new Dictionary<string, object>
            {
                ["minMm"] = new[] { Math.Round(bb.Min.X * FeetToMm, 1), Math.Round(bb.Min.Y * FeetToMm, 1), Math.Round(bb.Min.Z * FeetToMm, 1) },
                ["maxMm"] = new[] { Math.Round(bb.Max.X * FeetToMm, 1), Math.Round(bb.Max.Y * FeetToMm, 1), Math.Round(bb.Max.Z * FeetToMm, 1) }
            };

            return new Dictionary<string, object>
            {
                ["id"] = elem.Id.Value,
                ["uniqueId"] = elem.UniqueId,
                ["category"] = elem.Category?.Name ?? string.Empty,
                ["family"] = famName ?? string.Empty,
                ["type"] = typName ?? string.Empty,
                ["name"] = elem.Name ?? string.Empty,
                ["mark"] = elem.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? string.Empty,
                ["level"] = GetElementLevelName(doc, elem) ?? string.Empty,
                ["boundingBox"] = bbox
            };
        }

        private static void GetFamilyAndType(Document doc, Element elem, out string familyName, out string typeName)
        {
            familyName = string.Empty;
            typeName = string.Empty;
            if (elem == null) return;

            if (elem is FamilyInstance fi && fi.Symbol != null)
            {
                familyName = fi.Symbol.FamilyName ?? string.Empty;
                typeName = fi.Symbol.Name ?? string.Empty;
                return;
            }

            ElementId typeId = elem.GetTypeId();
            if (typeId != null && typeId != ElementId.InvalidElementId)
            {
                ElementType et = doc.GetElement(typeId) as ElementType;
                if (et != null)
                {
                    familyName = et.FamilyName ?? string.Empty;
                    typeName = et.Name ?? string.Empty;
                }
            }
        }

        private static string GetElementLevelName(Document doc, Element elem)
        {
            if (elem == null) return null;
            if (elem.LevelId != null && elem.LevelId != ElementId.InvalidElementId)
                return (doc.GetElement(elem.LevelId) as Level)?.Name;

            BuiltInParameter[] candidates =
            {
                BuiltInParameter.FAMILY_BASE_LEVEL_PARAM,
                BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM,
                BuiltInParameter.SCHEDULE_LEVEL_PARAM,
                BuiltInParameter.LEVEL_PARAM
            };

            foreach (BuiltInParameter bip in candidates)
            {
                Parameter p = elem.get_Parameter(bip);
                if (p != null && p.StorageType == StorageType.ElementId)
                {
                    ElementId lid = p.AsElementId();
                    if (lid != null && lid != ElementId.InvalidElementId)
                    {
                        Level lvl = doc.GetElement(lid) as Level;
                        if (lvl != null) return lvl.Name;
                    }
                }
            }
            return null;
        }

        private static object DescribeLocation(Element elem)
        {
            if (elem.Location is LocationPoint lp && lp.Point != null)
            {
                return new Dictionary<string, object>
                {
                    ["kind"] = "point",
                    ["pointMm"] = new[] { Math.Round(lp.Point.X * FeetToMm, 1), Math.Round(lp.Point.Y * FeetToMm, 1), Math.Round(lp.Point.Z * FeetToMm, 1) },
                    ["rotationDeg"] = Math.Round(lp.Rotation * 180.0 / Math.PI, 2)
                };
            }
            if (elem.Location is LocationCurve lc && lc.Curve != null)
            {
                XYZ p0 = lc.Curve.GetEndPoint(0);
                XYZ p1 = lc.Curve.GetEndPoint(1);
                return new Dictionary<string, object>
                {
                    ["kind"] = "curve",
                    ["startMm"] = new[] { Math.Round(p0.X * FeetToMm, 1), Math.Round(p0.Y * FeetToMm, 1), Math.Round(p0.Z * FeetToMm, 1) },
                    ["endMm"] = new[] { Math.Round(p1.X * FeetToMm, 1), Math.Round(p1.Y * FeetToMm, 1), Math.Round(p1.Z * FeetToMm, 1) },
                    ["lengthMm"] = Math.Round(lc.Curve.Length * FeetToMm, 1)
                };
            }
            return null;
        }

        private static string GetParameterDisplayValue(Document doc, Parameter param)
        {
            if (!param.HasValue) return null;
            switch (param.StorageType)
            {
                case StorageType.String:
                    return param.AsString();
                case StorageType.Integer:
                    return param.AsValueString() ?? param.AsInteger().ToString(CultureInfo.InvariantCulture);
                case StorageType.Double:
                    return param.AsValueString() ?? Math.Round(param.AsDouble(), 4).ToString(CultureInfo.InvariantCulture);
                case StorageType.ElementId:
                    ElementId id = param.AsElementId();
                    if (id == null || id == ElementId.InvalidElementId) return null;
                    Element refElem = doc.GetElement(id);
                    return refElem != null ? $"{refElem.Name} (ID:{id.Value})" : id.Value.ToString(CultureInfo.InvariantCulture);
                default:
                    return null;
            }
        }

        internal static bool TrySetParameterValue(Parameter param, object rawValue)
        {
            string strVal = rawValue == null ? string.Empty : Convert.ToString(rawValue, CultureInfo.InvariantCulture);
            switch (param.StorageType)
            {
                case StorageType.String:
                    return param.Set(strVal);
                case StorageType.Integer:
                    if (rawValue is bool b) return param.Set(b ? 1 : 0);
                    if (int.TryParse(strVal, NumberStyles.Any, CultureInfo.InvariantCulture, out int i))
                        return param.Set(i);
                    return false;
                case StorageType.Double:
                    if (param.SetValueString(strVal)) return true;
                    if (double.TryParse(strVal, NumberStyles.Any, CultureInfo.InvariantCulture, out double d))
                        return param.Set(d);
                    return false;
                case StorageType.ElementId:
                    if (long.TryParse(strVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out long eid))
                        return param.Set(new ElementId(eid));
                    return false;
                default:
                    return false;
            }
        }

        private static double GetRebarDiameterMeters(Document doc, Rebar rebar)
        {
            if (doc.GetElement(rebar.GetTypeId()) is RebarBarType barType)
                return barType.BarNominalDiameter * FeetToMeters;
            return 0.012;
        }

        private static FamilySymbol FindFamilySymbol(Document doc, BuiltInCategory category, string typeName)
        {
            var symbols = new FilteredElementCollector(doc)
                .OfClass(typeof(FamilySymbol))
                .OfCategory(category)
                .Cast<FamilySymbol>()
                .ToList();

            if (!string.IsNullOrWhiteSpace(typeName))
            {
                FamilySymbol exact = symbols.FirstOrDefault(s =>
                    string.Equals(s.Name, typeName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals($"{s.FamilyName}: {s.Name}", typeName, StringComparison.OrdinalIgnoreCase));
                if (exact != null) return exact;

                FamilySymbol partial = symbols.FirstOrDefault(s =>
                    s.Name.IndexOf(typeName, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.FamilyName.IndexOf(typeName, StringComparison.OrdinalIgnoreCase) >= 0);
                if (partial != null) return partial;
            }

            return symbols.FirstOrDefault();
        }

        internal static bool TryResolveCategory(string input, out BuiltInCategory bic)
        {
            string key = input.Trim().Replace(" ", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
            switch (key)
            {
                case "structuralcolumns":
                case "columns":
                case "column":
                case "cot":
                    bic = BuiltInCategory.OST_StructuralColumns; return true;
                case "structuralframing":
                case "beams":
                case "beam":
                case "dam":
                    bic = BuiltInCategory.OST_StructuralFraming; return true;
                case "structuralfoundation":
                case "structuralfoundations":
                case "foundations":
                case "footings":
                case "mong":
                    bic = BuiltInCategory.OST_StructuralFoundation; return true;
                case "floors":
                case "floor":
                case "slabs":
                case "san":
                    bic = BuiltInCategory.OST_Floors; return true;
                case "walls":
                case "wall":
                case "tuong":
                    bic = BuiltInCategory.OST_Walls; return true;
                case "rebar":
                case "structuralrebar":
                case "thep":
                    bic = BuiltInCategory.OST_Rebar; return true;
                case "grids":
                case "grid":
                    bic = BuiltInCategory.OST_Grids; return true;
                case "levels":
                case "level":
                    bic = BuiltInCategory.OST_Levels; return true;
                case "views":
                case "view":
                    bic = BuiltInCategory.OST_Views; return true;
                case "sheets":
                case "sheet":
                    bic = BuiltInCategory.OST_Sheets; return true;
            }

            if (Enum.TryParse(input.Trim(), true, out BuiltInCategory parsed))
            {
                bic = parsed;
                return true;
            }
            if (Enum.TryParse("OST_" + input.Trim(), true, out BuiltInCategory prefixed))
            {
                bic = prefixed;
                return true;
            }

            bic = BuiltInCategory.INVALID;
            return false;
        }

        private static Category FindCategoryByName(Document doc, string name)
        {
            foreach (Category cat in doc.Settings.Categories)
            {
                if (cat != null && string.Equals(cat.Name, name, StringComparison.OrdinalIgnoreCase))
                    return cat;
            }
            return null;
        }
    }
}
