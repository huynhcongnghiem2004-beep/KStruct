using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace SDK_HD.KStruct.NativeDocumentation
{
    // Draw one owned, view-specific symbol for each physical pile whose footprint intersects
    // the actual Detail-X/Detail-Y cutting plane. Never invent pile positions from spacing.
    internal static class FootingPileSectionDetailBuilder
    {
        internal const string Kind = "FootingPileSection2D";
        private const double PileEmbedmentIntoCapMm = 50.0;

        internal static void Refresh(Document doc, ViewSection view, FamilyInstance cap,
            FootingDrawingProfile profile, IList<string> warnings)
        {
            var existing = FootingDrawingDetailState.Annotations(view, cap, Kind).OfType<FamilyInstance>().ToList();
            var previousProfile = FootingDrawingDetailState.Read(view, cap, out _);
            var hiddenByKStruct = new HashSet<string>(previousProfile?.HiddenSectionPileIds ?? new List<string>(), StringComparer.Ordinal);
            var replaced = new HashSet<string>(StringComparer.Ordinal);
            profile.HiddenSectionPileIds = new List<string>();
            bool pileCap = FootingDrawingLayerPolicy.IsPileCap(profile.FootingKindMode,
                FootingDrawingBuilder.IsPileCapForPolicy(cap));
            FamilySymbol autoStandardSymbol = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_DetailComponents)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .FirstOrDefault(s => s.Family != null && s.Family.FamilyPlacementType == FamilyPlacementType.ViewBased &&
                    string.Equals(s.FamilyName, "BS_FM_Detail Cọc 2D", StringComparison.OrdinalIgnoreCase));

            bool autoEnabledStandard = !profile.CreatePileSectionSymbols && pileCap && autoStandardSymbol != null;
            if ((!profile.CreatePileSectionSymbols && !autoEnabledStandard) || !pileCap)
            {
                if (existing.Count != 0) FootingDrawingDetailState.Clear(view, cap, Kind);
                RestorePiles(doc, view, hiddenByKStruct);
                return;
            }
            if (view.ViewType != ViewType.Detail)
                throw new InvalidOperationException("Ký hiệu Cọc 2D chỉ áp dụng cho View Detail-X/Detail-Y.");
            FamilySymbol symbol = !string.IsNullOrWhiteSpace(profile.PileSectionDetailTypeUniqueId)
                ? doc.GetElement(profile.PileSectionDetailTypeUniqueId) as FamilySymbol
                : autoStandardSymbol;
            if (symbol == null || symbol.Category?.Id.Value != (long)BuiltInCategory.OST_DetailComponents)
                throw new InvalidOperationException("Chưa chọn Type Detail Item Cọc 2D hợp lệ trong project.");
            bool isStandardBsPileSymbol = string.Equals(symbol.FamilyName, "BS_FM_Detail Cọc 2D", StringComparison.OrdinalIgnoreCase);
            if (!profile.PileSymbolOriginConfirmed && !isStandardBsPileSymbol)
                throw new InvalidOperationException("Chưa xác nhận gốc Family BS_FM_Detail Cọc 2D nằm trên tim hình học cọc. Hãy kiểm tra Reference Planes trong Family Editor và đánh dấu xác nhận.");
            if (symbol.Family.FamilyPlacementType != FamilyPlacementType.ViewBased)
                throw new InvalidOperationException("Family Cọc 2D không phải Detail Item đặt theo điểm (ViewBased). Không thể gán đúng vị trí bằng chế độ này.");
            if (view.GetCategoryHidden(new ElementId(BuiltInCategory.OST_DetailComponents)))
                throw new InvalidOperationException("View Detail đang ẩn category Detail Items.");

            if (double.TryParse(profile.PileDiameterParameterName,
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
                warnings.Add(view.Name + ": ô Tham số đường kính đang chứa '" + profile.PileDiameterParameterName +
                    "'; ô này yêu cầu tên tham số của cọc, không phải trị số mm. Để trống để tự nhận diện hoặc nhập đúng tên tham số.");

            BoundingBoxXYZ capBox = FootingDrawingGeometry.LocalBounds(cap);
            Transform axis = capBox.Transform;
            double xmin = capBox.Min.X, xmax = capBox.Max.X;
            double ymin = capBox.Min.Y, ymax = capBox.Max.Y;
            double capBottom = capBox.Transform.OfPoint(new XYZ(0, 0, capBox.Min.Z)).Z;
            double capConcreteBottom = ResolveCapConcreteBottomZ(cap, capBox);
            double pileHeadEmbedZ = capConcreteBottom + UnitUtils.ConvertToInternalUnits(PileEmbedmentIntoCapMm, UnitTypeId.Millimeters);
            // Revit's view origin and normal define the actual cutting plane, including
            // user-configured offsets and reverse directions. Depth alone is not a cut.
            XYZ normal = view.ViewDirection.Normalize();
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            XYZ origin = view.Origin;
            double tol = UnitUtils.ConvertToInternalUnits(1.0, UnitTypeId.Millimeters);
            double insertionTol = UnitUtils.ConvertToInternalUnits(0.1, UnitTypeId.Millimeters);
            // No manual XY offsets. The family insertion axis MUST coincide with the
            // actual pile center line in the section. A shifted RFA origin is a family defect.


            var piles = FootingPileResolver.Resolve(doc, cap, profile.PileFamilyFilter, warnings);
            if (piles.Count == 0)
            {
                var foundNames = new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_StructuralFoundation)
                    .OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>()
                    .Where(p => p.Id.Value != cap.Id.Value && p.Location is LocationPoint && p.get_BoundingBox(null) != null)
                    .Where(p =>
                    {
                        XYZ c = axis.Inverse.OfPoint(((LocationPoint)p.Location).Point);
                        BoundingBoxXYZ ext = p.get_BoundingBox(null);
                        return FootingPileIdentityPolicy.InCap(c.X, c.Y, ext.Min.Z, ext.Max.Z,
                            xmin, xmax, ymin, ymax, capBottom, UnitUtils.ConvertToInternalUnits(2, UnitTypeId.Millimeters));
                    })
                    .Select(p => p.Symbol?.FamilyName ?? p.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
                string hint = foundNames.Count > 0
                    ? " Phát hiện Family cọc 3D dưới đài: '" + string.Join("', '", foundNames) +
                      "' — hãy nhập tên Family cọc 3D (mặc định 'cọc,coc,pile'), không nhập tên Family Cọc 2D."
                    : " Kiểm tra tên Family/Type cọc 3D (mặc định 'cọc,coc,pile'), category Structural Foundations và cao độ cọc so với đáy đài.";
                warnings.Add(view.Name + ": không nhận diện được cọc 3D thuộc đài bằng bộ lọc Family '" +
                    profile.PileFamilyFilter + "'." + hint);
            }
            var targets = new List<Tuple<FamilyInstance, XYZ, double>>();
            foreach (FamilyInstance pile in piles)
            {
                if (Math.Abs(pile.GetTransform().BasisZ.Normalize().DotProduct(XYZ.BasisZ)) < 0.999999)
                    throw new InvalidOperationException("Cọc " + pile.Id.Value +
                        " bị nghiêng; KStruct chưa thể dùng ký hiệu Cọc 2D thẳng đứng.");
                List<XYZ> vertices;
                try { vertices = FootingDrawingGeometry.WorldVertices(pile); }
                catch (InvalidOperationException ex)
                {
                    warnings.Add(view.Name + ": bỏ qua cọc " + pile.Id.Value + " vì " + ex.Message);
                    continue;
                }
                if (vertices.Count == 0)
                    throw new InvalidOperationException("Cọc " + pile.Id.Value + " không có Solid, không thể xác định tim.");
                // Use actual solid vertices rather than axis-aligned model bounding boxes,
                // so rotated pile families are correctly tested against the section plane.
                List<XYZ> localVertices = vertices.Select(axis.Inverse.OfPoint).ToList();
                double centerX = (localVertices.Min(v => v.X) + localVertices.Max(v => v.X)) * 0.5;
                double centerY = (localVertices.Min(v => v.Y) + localVertices.Max(v => v.Y)) * 0.5;
                if (centerX < xmin - tol || centerX > xmax + tol ||
                    centerY < ymin - tol || centerY > ymax + tol)
                    continue;
                double pileBottom = vertices.Min(p => p.Z), pileTop = vertices.Max(p => p.Z);
                if (pileBottom > capBottom + tol || pileTop < capBottom - tol)
                    continue;
                double low = vertices.Min(p => (p - origin).DotProduct(normal));
                double high = vertices.Max(p => (p - origin).DotProduct(normal));
                if (low > tol || high < -tol)
                {
                    double distanceMm = UnitUtils.ConvertFromInternalUnits(
                        Math.Min(Math.Abs(low), Math.Abs(high)), UnitTypeId.Millimeters);
                    warnings.Add(view.Name + ": cọc " + pile.Id.Value + " không giao mặt cắt; mép gần nhất cách tuyến " +
                        distanceMm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " mm.");
                    continue;
                }
                // A full-width centerline symbol must NEVER represent an eccentric cut.
                XYZ pileCenter = axis.OfPoint(new XYZ(centerX, centerY, 0));
                double centerDistanceMm = UnitUtils.ConvertFromInternalUnits(
                    Math.Abs((pileCenter - origin).DotProduct(normal)), UnitTypeId.Millimeters);
                if (!FootingPileSectionPolicy.IsCentered(centerDistanceMm))
                {
                    warnings.Add(view.Name + ": cọc " + pile.Id.Value +
                        " giao mặt cắt nhưng tuyến cắt lệch tim " +
                        centerDistanceMm.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
                        " mm; không đặt Cọc 2D toàn tiết diện.");
                    continue;
                }
                // Reject unverified off-center placement origins rather than presenting a
                // graphical center which may not match the true model pile axis.
                LocationPoint actualLocation = pile.Location as LocationPoint;
                if (actualLocation == null)
                    throw new InvalidOperationException("Cọc " + pile.Id.Value +
                        " không có LocationPoint để xác nhận tim cọc.");
                double originDiff = new XYZ(actualLocation.Point.X - pileCenter.X,
                    actualLocation.Point.Y - pileCenter.Y, 0).GetLength();
                if (originDiff > tol)
                    throw new InvalidOperationException("Cọc " + pile.Id.Value +
                        " có gốc Family lệch tim Solid > 1 mm. Cần xác minh Family cọc trước khi đặt ký hiệu.");
                // Anchor at 50 mm embedment into the structural cap concrete (excluding blinding layer), along actual centerline.
                XYZ pileHead = new XYZ(pileCenter.X, pileCenter.Y, pileHeadEmbedZ);
                XYZ point = pileHead - normal * (pileHead - origin).DotProduct(normal);
                double diameter = FootingPileSectionDiameter.ReadPileDiameter(doc, pile, profile.PileDiameterParameterName);
                targets.Add(Tuple.Create(pile, point, diameter));
            }
            if (targets.Count == 0)
                warnings.Add(view.Name + ": không tìm thấy cọc thật cắt qua tuyến Detail. Không đặt ký hiệu Cọc 2D suy đoán.");

            var kept = new HashSet<long>();
            foreach (var target in targets)
            {
                FamilyInstance pile = target.Item1;
                XYZ point = target.Item2;
                double diameter = target.Item3;
                FamilySymbol diameterSymbol = FootingPileSectionDiameter.ResolveSymbol(doc, symbol, diameter);
                if (!diameterSymbol.IsActive) { diameterSymbol.Activate(); doc.Regenerate(); }
                var matches = existing.Where(x => FootingDrawingDetailState.SourceId(x) == pile.UniqueId).ToList();
                FamilyInstance placed = matches.FirstOrDefault();
                if (placed == null)
                {
                    placed = doc.Create.NewFamilyInstance(point, diameterSymbol, view);
                    if (placed == null) throw new InvalidOperationException("Không đặt được Family Cọc 2D: " + pile.Id.Value);
                    FootingDrawingDetailState.Mark(placed, cap, view, Kind, pile.UniqueId);
                }
                else
                {
                    if (placed.Symbol.Id.Value != diameterSymbol.Id.Value)
                        placed.Symbol = diameterSymbol;
                    XYZ prior = (placed.Location as LocationPoint)?.Point ??
                        throw new InvalidOperationException("Family Cọc 2D không có điểm đặt: " + placed.Id.Value);
                    if ((point - prior).GetLength() > insertionTol)
                        ElementTransformUtils.MoveElement(doc, placed.Id, point - prior);
                }
                FootingPileSectionDiameter.ApplyInstanceDiameterIfPresent(placed, diameter);
                // Validate the insertion point itself, not just the user's selected type.
                doc.Regenerate();
                XYZ actualPoint = (placed.Location as LocationPoint)?.Point ??
                    throw new InvalidOperationException("Ký hiệu Cọc 2D không còn điểm đặt.");
                if ((actualPoint - point).GetLength() > insertionTol)
                    throw new InvalidOperationException("Tim Family Cọc 2D không trùng tim cọc " + pile.Id.Value +
                        " sau khi cập nhật.");
                FootingPileSectionDiameter.Verify(placed, diameter);
                kept.Add(placed.Id.Value);
                if (placed.IsHidden(view) || placed.get_BoundingBox(view) == null ||
                    !new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_DetailComponents)
                        .WhereElementIsNotElementType().ToElementIds().Contains(placed.Id))
                {
                    warnings.Add(view.Name + ": chưa xác minh hiển thị Cọc 2D cho cọc " + pile.Id.Value + "; giữ cọc mô hình.");
                    continue;
                }
                if (!pile.IsHidden(view) && pile.CanBeHidden(view))
                {
                    view.HideElements(new[] { pile.Id });
                    hiddenByKStruct.Add(pile.UniqueId);
                }
                if (hiddenByKStruct.Contains(pile.UniqueId)) replaced.Add(pile.UniqueId);
                if (!pile.IsHidden(view))
                    warnings.Add(view.Name + ": không ẩn được cọc mô hình " + pile.Id.Value + ".");
            }
            // Delete only KStruct-owned extra symbols, including piles moved away from the cut.
            foreach (var outdated in existing.Where(x => !kept.Contains(x.Id.Value)))
            {
                var deleted = doc.Delete(outdated.Id);
                if (deleted.Any(id => id.Value != outdated.Id.Value))
                    throw new InvalidOperationException("Xóa ký hiệu cọc cũ ảnh hưởng đối tượng khác; đã hủy cập nhật.");
            }
            RestorePiles(doc, view, hiddenByKStruct.Except(replaced));
            profile.HiddenSectionPileIds = replaced.ToList();
        }

        private static double ResolveCapConcreteBottomZ(FamilyInstance cap, BoundingBoxXYZ capBox)
        {
            double capTopZ = capBox.Transform.OfPoint(new XYZ(0, 0, capBox.Max.Z)).Z;
            double capMinZ = capBox.Transform.OfPoint(new XYZ(0, 0, capBox.Min.Z)).Z;

            double thickness = ReadPositiveFeet(cap, "High foundation");
            if (thickness <= 0) thickness = ReadPositiveFeet(cap, "High Foundation");
            if (thickness <= 0) thickness = ReadPositiveFeet(cap, "H móng");
            if (thickness <= 0) thickness = ReadPositiveFeet(cap?.get_Parameter(BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS));
            if (thickness <= 0) thickness = ReadPositiveFeet(cap?.Symbol?.get_Parameter(BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS));
            if (thickness <= 0) thickness = ReadPositiveFeet(cap, "Foundation Thickness");
            if (thickness > 0)
                return capTopZ - thickness;

            double blinding = ReadPositiveFeet(cap, "High concrete under foundation");
            if (blinding <= 0) blinding = ReadPositiveFeet(cap, "Dày bê tông lót");
            if (blinding <= 0) blinding = ReadPositiveFeet(cap, "Blinding Thickness");
            if (blinding > 0)
                return capMinZ + blinding;

            return capMinZ;
        }

        private static double ReadPositiveFeet(FamilyInstance inst, string paramName)
        {
            double v = ReadPositiveFeet(inst?.LookupParameter(paramName));
            if (v > 0) return v;
            return ReadPositiveFeet(inst?.Symbol?.LookupParameter(paramName));
        }

        private static double ReadPositiveFeet(Parameter p)
        {
            if (p == null || p.StorageType != StorageType.Double) return 0;
            double v = p.AsDouble();
            return v > 1e-4 ? v : 0;
        }

        private static void RestorePiles(Document doc, View view, IEnumerable<string> ids)
        {
            var hidden = ids.Select(id => doc.GetElement(id)).OfType<FamilyInstance>()
                .Where(pile => pile.IsHidden(view)).Select(pile => pile.Id).ToList();
            if (hidden.Count > 0) view.UnhideElements(hidden);
        }

    }
}
