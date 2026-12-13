using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal static class FootingDrawingRebarMultiTags
    {
        private const string Kind="RebarMultiTag";
        private const string TagKind="RebarIndependentTag";
        internal static IList<MultiReferenceAnnotationType> Types(Document doc)=>new FilteredElementCollector(doc)
            .OfClass(typeof(MultiReferenceAnnotationType)).Cast<MultiReferenceAnnotationType>()
            .Where(type=>type.ReferenceCategoryId==new ElementId(BuiltInCategory.OST_Rebar) &&
                doc.GetElement(type.TagTypeId) is ElementType && doc.GetElement(type.DimensionStyleId) is DimensionType dimension &&
                (dimension.StyleType==DimensionStyleType.Linear || dimension.StyleType==DimensionStyleType.LinearFixed))
            .OrderBy(type=>type.Name).ToList();

        private static ElementType ResolveRebarTagType(Document doc, FootingDrawingProfile profile)
        {
            if (string.IsNullOrWhiteSpace(profile.RebarTagType)) return null;
            return new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_RebarTags)
                .WhereElementIsElementType().Cast<ElementType>()
                .FirstOrDefault(t => t.Name == profile.RebarTagType &&
                    (string.IsNullOrWhiteSpace(profile.RebarTagFamily) || t.FamilyName == profile.RebarTagFamily));
        }

        private static MultiReferenceAnnotationType Resolve(Document doc,FootingDrawingProfile profile)
        {
            var types=Types(doc);
            var exact=types.FirstOrDefault(type=>type.UniqueId==profile.RebarMultiTagTypeUniqueId);
            if(exact!=null)return exact;
            if(!string.IsNullOrWhiteSpace(profile.RebarMultiTagTypeName))
                return types.SingleOrDefault(type=>type.Name==profile.RebarMultiTagTypeName);
            // Only migrate an old drawing automatically if there is a single compatible type.
            return types.Count==1?types[0]:null;
        }
        internal static void Refresh(Document doc,FamilyInstance host,View view,string role,FootingDrawingProfile profile,
            IList<string> warnings,MultiReferenceAnnotationType chosen=null,ElementType chosenRebarTag=null)
        {
            bool topPlan = role == "Plan-Top", botPlan = role == "Plan-Bot";
            bool pileCap = FootingDrawingLayerPolicy.IsPileCap(profile.FootingKindMode,
                FootingDrawingBuilder.IsPileCapForPolicy(host));
            if (!profile.CreateTags ||
                ((topPlan || botPlan) && !FootingDrawingLayerPolicy.CreateNote(true,
                    profile.AnnotateTop, profile.AnnotateBot, topPlan, pileCap)))
            {
                FootingDrawingDetailState.Clear(view, host, Kind);
                FootingDrawingDetailState.Clear(view, host, TagKind);
                return;
            }
            bool isSection = (role == "Detail-X" || role == "Detail-Y") && view is ViewSection;
            bool prefersMultiTag = chosen != null || (chosenRebarTag == null &&
                (!string.IsNullOrWhiteSpace(profile.RebarMultiTagTypeUniqueId) ||
                 !string.IsNullOrWhiteSpace(profile.RebarMultiTagTypeName)));
            if (!prefersMultiTag)
            {
                ElementType rebarTagType = chosenRebarTag ?? ResolveRebarTagType(doc, profile);
                if (rebarTagType != null)
                {
                    FootingDrawingDetailState.Clear(view, host, Kind);
                    RefreshIndependentTags(doc, host, view, role, profile, rebarTagType, warnings,
                        useColumnPlacement: isSection && rebarTagType is FamilySymbol, persistSelection: true);
                    return;
                }
                if (isSection)
                {
                    FamilySymbol columnTag = ResolveColumnSectionTag(doc, warnings, view);
                    if (columnTag != null)
                    {
                        FootingDrawingDetailState.Clear(view, host, Kind);
                        RefreshIndependentTags(doc, host, view, role, profile, columnTag, warnings,
                            useColumnPlacement: true, persistSelection: false);
                        return;
                    }
                    warnings.Add(view.Name + ": chưa chọn Tag thép móng và không tìm thấy CrossMainTag của thép cột; chuyển sang MultiTag nếu có.");
                }
            }
            FootingDrawingDetailState.Clear(view, host, TagKind);
            MultiReferenceAnnotationType type=chosen??Resolve(doc,profile);
            if(type==null)
            {warnings.Add(view.Name+": chưa chọn Tag thép (Structural Rebar Tag hoặc Multi-Rebar Annotation Type).");return;}
            profile.RebarMultiTagTypeName=type.Name;profile.RebarMultiTagTypeUniqueId=type.UniqueId;
            if(view.AreAnnotationCategoriesHidden)
            {
                try { view.AreAnnotationCategoriesHidden=false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings.Add(view.Name+": View Template đang khóa ẩn Annotation Categories."); }
            }
            var categories=new List<ElementId>{new ElementId(BuiltInCategory.OST_RebarTags),new ElementId(BuiltInCategory.OST_Dimensions)};
            if(type.Category!=null)categories.Add(type.Category.Id);
            foreach(ElementId category in categories.Distinct())
                if(view.CanCategoryBeHidden(category)&&view.GetCategoryHidden(category))
                {
                    try { view.SetCategoryHidden(category,false); }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    { warnings.Add(view.Name+": View Template đang khóa category MultiTag."); }
                }
            doc.Regenerate();
            bool top=role!=null&&role.EndsWith("Top",StringComparison.OrdinalIgnoreCase);
            bool bot=role!=null&&role.EndsWith("Bot",StringComparison.OrdinalIgnoreCase);
            var hostBox=host.get_BoundingBox(null);
            var bars=new FilteredElementCollector(doc,view.Id).OfClass(typeof(Rebar)).Cast<Rebar>()
                .Where(bar=>bar.GetHostId()==host.Id&&!bar.IsHidden(view)&&(!top&&!bot||FootingDrawingVisibility.InLayer(bar,hostBox,top)))
                .OrderBy(bar=>bar.Id.Value).ToList();
            var activeBarIds = new HashSet<string>(bars.Select(b => b.UniqueId), StringComparer.Ordinal);
            foreach (string staleSource in FootingDrawingDetailState.Annotations(view, host, Kind)
                .Select(FootingDrawingDetailState.SourceId)
                .Where(id => !string.IsNullOrWhiteSpace(id) && !activeBarIds.Contains(id))
                .Distinct(StringComparer.Ordinal).ToList())
            {
                FootingDrawingDetailState.Clear(view, host, Kind, staleSource);
            }
            if(bars.Count==0){FootingDrawingDetailState.Clear(view, host, Kind);warnings.Add(view.Name+": không có thép móng hiển thị để đặt MultiTag.");return;}
            double baseOffsetMm = profile.CreateDimensions
                ? Math.Max(14.0, profile.DimensionOffsetPaperMm + profile.DimensionGapPaperMm + 6.0)
                : 8.0;
            ExpandAnnotationCrop(view,bars.Count,baseOffsetMm,warnings);
            var hostVertices=FootingDrawingGeometry.WorldVertices(host);
            for(int index=0;index<bars.Count;index++)
            {
                Rebar bar=bars[index];string problem="Hướng thanh/tham chiếu không phù hợp Multi-Rebar Annotation trong view này.";
                using(var group=new SubTransaction(doc))
                {
                    group.Start();bool created=false;
                    try
                    {
                        bar.SetUnobscuredInView(view,true);
                        FootingDrawingDetailState.Clear(view,host,Kind,bar.UniqueId);
                        XYZ normal=view.ViewDirection.Normalize();
                        var points=BarPoints(bar);
                        XYZ mid=Project(view,points.Aggregate(XYZ.Zero,(sum,p)=>sum+p)/points.Count);
                        foreach(XYZ direction in Directions(view,bar,points))
                        {
                            using(var attempt=new SubTransaction(doc))
                            {
                                attempt.Start();
                                try
                                {
                                    XYZ outward=normal.CrossProduct(direction).Normalize();
                                    if(outward.DotProduct(view.RightDirection)>.01 ||
                                        Math.Abs(outward.DotProduct(view.RightDirection))<=.01&&outward.DotProduct(view.UpDirection)>0)outward=-outward;
                                    double padding=UnitUtils.ConvertToInternalUnits((baseOffsetMm+index*6)*view.Scale,UnitTypeId.Millimeters);
                                    XYZ origin=mid+outward*(hostVertices.Max(p=>p.DotProduct(outward))-mid.DotProduct(outward)+padding);
                                    using(var options=new MultiReferenceAnnotationOptions(type))
                                    {
                                        var dimensionType=(DimensionType)doc.GetElement(type.DimensionStyleId);
                                        options.DimensionStyleType=dimensionType.StyleType;
                                        options.SetElementsToDimension(new List<ElementId>{bar.Id});
                                        options.DimensionPlaneNormal=normal;options.DimensionLineDirection=direction;options.DimensionLineOrigin=Project(view,origin);
                                        options.TagHeadPosition=Project(view,origin+outward*UnitUtils.ConvertToInternalUnits(4*view.Scale,UnitTypeId.Millimeters));
                                        options.TagHasLeader=true;
                                        bool valid=options.DimensionStyleType==DimensionStyleType.LinearFixed?
                                            MultiReferenceAnnotation.IsLinearFixedDimensionDirectionValid(doc,view.Id,options)&&
                                                MultiReferenceAnnotation.AreReferencesValidForLinearFixedDimension(doc,view.Id,options):
                                            MultiReferenceAnnotation.AreReferencesValidForLinearDimension(doc,view.Id,options);
                                        if(!valid){attempt.RollBack();continue;}
                                        MultiReferenceAnnotation annotation=MultiReferenceAnnotation.Create(doc,view.Id,options);
                                        doc.Regenerate();
                                        if(annotation==null||!(doc.GetElement(annotation.TagId) is IndependentTag)||!(doc.GetElement(annotation.DimensionId) is Dimension))
                                            throw new InvalidOperationException("MultiTag chưa có đủ tag và dimension con.");
                                        foreach(Element element in new[]{(Element)annotation,doc.GetElement(annotation.TagId),doc.GetElement(annotation.DimensionId)})
                                            FootingDrawingDetailState.Mark(element,host,view,Kind,bar.UniqueId);
                                    }
                                    if(attempt.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Không commit được MultiTag.");
                                    created=true;break;
                                }
                                catch(Exception ex)
                                {if(attempt.GetStatus()==TransactionStatus.Started)attempt.RollBack();problem=ex.Message;}
                            }
                        }
                        if(created)
                        {
                            if(group.Commit()!=TransactionStatus.Committed)throw new InvalidOperationException("Không commit được nhóm MultiTag.");
                        }
                        else group.RollBack();
                    }
                    catch(Exception ex){if(group.GetStatus()==TransactionStatus.Started)group.RollBack();created=false;problem=ex.Message;}
                    if(!created)warnings.Add(view.Name+" / thép "+bar.Id.Value+": chưa tạo MultiTag; giữ annotation cũ nếu có. "+problem);
                }
            }
        }

        private static FamilySymbol ResolveColumnSectionTag(Document doc, IList<string> warnings, View view)
        {
            try
            {
                var settings = global::ColumnRebarPro.V3.V3DeploymentControl.LoadSavedSettings(doc);
                var entry = settings?.Entries?.FirstOrDefault(x => x.Name == "CrossMainTag");
                if (entry == null) return null;
                FamilySymbol symbol = string.IsNullOrWhiteSpace(entry.UniqueId) ? null : doc.GetElement(entry.UniqueId) as FamilySymbol;
                if (symbol == null && string.IsNullOrWhiteSpace(entry.UniqueId) &&
                    string.IsNullOrWhiteSpace(entry.FamilyName) && long.TryParse(entry.Value, out long legacyId) && legacyId > 0)
                    symbol = doc.GetElement(new ElementId(legacyId)) as FamilySymbol;
                if (symbol == null && !string.IsNullOrWhiteSpace(entry.FamilyName) && !string.IsNullOrWhiteSpace(entry.TypeName))
                    symbol = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_RebarTags)
                        .WhereElementIsElementType().OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                        .FirstOrDefault(x => x.FamilyName == entry.FamilyName && x.Name == entry.TypeName);
                return symbol?.Category?.Id.Value == (long)BuiltInCategory.OST_RebarTags ? symbol : null;
            }
            catch (Exception ex)
            {
                warnings.Add(view.Name + ": không đọc được cấu hình tag thép cột: " + ex.Message);
                return null;
            }
        }
        internal static IndependentTag CreateTagWithLeader(Document doc, View view, ElementType type,
            Reference reference, TagOrientation orientation, XYZ anchor, XYZ head)
        {
            IndependentTag tag = IndependentTag.Create(doc, type.Id, view.Id, reference, true, orientation, anchor);
            if (tag == null) throw new InvalidOperationException("Revit không tạo được Rebar Tag.");
            if (tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
            {
                tag.LeaderEndCondition = LeaderEndCondition.Free;
                tag.SetLeaderEnd(tag.GetTaggedReferences().FirstOrDefault() ?? reference, anchor);
            }
            tag.TagHeadPosition = head;
            return tag;
        }

        private static IndependentTag CreateRebarTagWithFallback(Document doc, View view, ElementType type,
            Rebar bar, TagOrientation orientation, XYZ anchor, XYZ head,
            Action<IndependentTag, Reference> place = null, Action<IndependentTag, Reference> fallbackPlace = null,
            IList<string> placementNotes = null)
        {
            var references = new List<Reference> { new Reference(bar) };
            try { references.AddRange(bar.GetSubelements().Select(x => x.GetReference()).Where(x => x != null)); }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            var errors = new List<string>();
            foreach (Reference reference in references)
            {
                using (var attempt = new SubTransaction(doc))
                {
                    attempt.Start();
                    try
                    {
                        IndependentTag tag = CreateTagWithLeader(doc, view, type, reference, orientation, anchor, head);
                        Reference taggedRef = tag.GetTaggedReferences().FirstOrDefault() ?? reference;
                        bool primaryPlaced = false;
                        if (place != null)
                        {
                            using (var layoutAttempt = new SubTransaction(doc))
                            {
                                layoutAttempt.Start();
                                try
                                {
                                    place(tag, taggedRef);
                                    if (layoutAttempt.Commit() == TransactionStatus.Committed)
                                        primaryPlaced = true;
                                    else
                                        layoutAttempt.RollBack();
                                }
                                catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                                catch (Exception layoutEx)
                                {
                                    if (layoutAttempt.GetStatus() == TransactionStatus.Started) layoutAttempt.RollBack();
                                    placementNotes?.Add(layoutEx.Message);
                                }
                            }
                        }
                        if (!primaryPlaced && fallbackPlace != null)
                        {
                            using (var fallbackAttempt = new SubTransaction(doc))
                            {
                                fallbackAttempt.Start();
                                try
                                {
                                    fallbackPlace(tag, taggedRef);
                                    if (fallbackAttempt.Commit() != TransactionStatus.Committed)
                                        fallbackAttempt.RollBack();
                                }
                                catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                                catch
                                {
                                    if (fallbackAttempt.GetStatus() == TransactionStatus.Started) fallbackAttempt.RollBack();
                                }
                            }
                        }
                        if (attempt.Commit() != TransactionStatus.Committed)
                            throw new InvalidOperationException("Không commit được Rebar Tag.");
                        return tag;
                    }
                    catch (Autodesk.Revit.Exceptions.RegenerationFailedException) { throw; }
                    catch (Exception ex)
                    {
                        if (attempt.GetStatus() == TransactionStatus.Started) attempt.RollBack();
                        errors.Add(ex.Message);
                    }
                }
            }
            throw new InvalidOperationException("Không tag được reference bộ thép hoặc thanh con: " + string.Join(" | ", errors.Distinct()));
        }

        private static void RefreshIndependentTags(Document doc, FamilyInstance host, View view, string role,
            FootingDrawingProfile profile, ElementType tagType, IList<string> warnings,
            bool useColumnPlacement = false, bool persistSelection = true)
        {
            if (persistSelection)
            {
                profile.RebarTagFamily = tagType.FamilyName;
                profile.RebarTagType = tagType.Name;
                profile.RebarMultiTagTypeName = null;
                profile.RebarMultiTagTypeUniqueId = null;
            }
            if (tagType is FamilySymbol tagSymbol && !tagSymbol.IsActive)
            {
                tagSymbol.Activate();
                doc.Regenerate();
            }
            if (view.AreAnnotationCategoriesHidden)
            {
                try { view.AreAnnotationCategoriesHidden = false; }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings.Add(view.Name + ": View Template đang khóa ẩn Annotation Categories."); }
            }
            ElementId rebarTagCat = new ElementId(BuiltInCategory.OST_RebarTags);
            if (view.CanCategoryBeHidden(rebarTagCat) && view.GetCategoryHidden(rebarTagCat))
            {
                try { view.SetCategoryHidden(rebarTagCat, false); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                { warnings.Add(view.Name + ": View Template đang khóa category Structural Rebar Tags."); }
            }
            doc.Regenerate();
            bool top = role != null && role.EndsWith("Top", StringComparison.OrdinalIgnoreCase);
            bool bot = role != null && role.EndsWith("Bot", StringComparison.OrdinalIgnoreCase);
            var hostBox = host.get_BoundingBox(null);
            var bars = new FilteredElementCollector(doc, view.Id).OfClass(typeof(Rebar)).Cast<Rebar>()
                .Where(bar => bar.GetHostId() == host.Id && !bar.IsHidden(view) && (!top && !bot || FootingDrawingVisibility.InLayer(bar, hostBox, top)))
                .OrderBy(bar => bar.Id.Value).ToList();
            var activeBarIds = new HashSet<string>(bars.Select(b => b.UniqueId), StringComparer.Ordinal);
            foreach (string stale in FootingDrawingDetailState.Annotations(view, host, TagKind)
                .Select(FootingDrawingDetailState.SourceId)
                .Where(id => !string.IsNullOrWhiteSpace(id) && !activeBarIds.Contains(id))
                .Distinct(StringComparer.Ordinal).ToList())
            {
                FootingDrawingDetailState.Clear(view, host, TagKind, stale);
            }
            if (bars.Count == 0)
            {
                FootingDrawingDetailState.Clear(view, host, TagKind);
                warnings.Add(view.Name + ": không có thép móng hiển thị để gắn Rebar Tag.");
                return;
            }
            double baseOffsetMm = profile.CreateDimensions
                ? Math.Max(14.0, profile.DimensionOffsetPaperMm + profile.DimensionGapPaperMm + 6.0)
                : 8.0;
            ExpandAnnotationCrop(view, bars.Count, baseOffsetMm, warnings, stackGroups: false);
            XYZ normal = view.ViewDirection.Normalize();
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            XYZ hostCenter = Project(view, (hostBox.Min + hostBox.Max) * 0.5);
            var occupiedHeads = new List<XYZ>();
            var columnObstacles = useColumnPlacement ? global::ColumnRebarPro.V3.V3CrossMainTagEngine.DimensionBoxes(doc, view) : null;
            var columnRows = new List<double>();
            var columnHeads = new List<XYZ>();
            var hostCorners = FootingDrawingGeometry.WorldVertices(host);
            double hostMinU = hostCorners.Min(p => p.DotProduct(right));
            double hostMaxU = hostCorners.Max(p => p.DotProduct(right));
            double halfWidth = (hostMaxU - hostMinU) / 2;
            double halfHeight = (hostCorners.Max(p => p.DotProduct(up)) - hostCorners.Min(p => p.DotProduct(up))) / 2;
            // Follow the shared column Rebar Tag family/type naming rules (T = Left, P = Right, TOP/BOT/MID).
            int tagSide = global::KStruct.Core.RebarTagPlacement.ResolveSide(tagType.FamilyName, tagType.Name, 1);
            double headOffsetMm = Math.Max(15.0, profile.CreateDimensions
                ? profile.DimensionOffsetPaperMm + profile.DimensionGapPaperMm + 4.0
                : 15.0);

            // Precompute bar anchors and sort bottom-to-top along View.UpDirection so leaders never cross.
            var orderedBars = new List<Tuple<Rebar, XYZ>>();
            foreach (Rebar bar in bars)
            {
                try
                {
                    var points = RepresentativeBarPoints(bar);
                    XYZ mid = Project(view, points.Aggregate(XYZ.Zero, (s, p) => s + p) / points.Count);
                    if (useColumnPlacement)
                    {
                        var cuts = global::ColumnRebarPro.V3.V3CrossMainTagEngine.CutPoints(bar, view);
                        if (cuts.Count > 0) mid = cuts.OrderBy(p => p.DistanceTo(mid)).First();
                    }
                    orderedBars.Add(Tuple.Create(bar, mid));
                }
                catch
                {
                    orderedBars.Add(Tuple.Create(bar, hostCenter));
                }
            }
            orderedBars = orderedBars
                .OrderBy(item => item.Item2.DotProduct(up))
                .ThenBy(item => item.Item2.DotProduct(right) * tagSide)
                .ThenBy(item => item.Item1.Id.Value)
                .ToList();

            for (int i = 0; i < orderedBars.Count; i++)
            {
                Rebar bar = orderedBars[i].Item1;
                XYZ anchor = orderedBars[i].Item2;
                int priorRows = columnRows.Count, priorHeads = columnHeads.Count;
                using (var sub = new SubTransaction(doc))
                {
                    sub.Start();
                    try
                    {
                        bar.SetUnobscuredInView(view, true);
                        FootingDrawingDetailState.Clear(view, host, TagKind, bar.UniqueId);
                        TagOrientation orientation = TagOrientation.Horizontal;
                        XYZ alignedHead = global::KStruct.Core.RebarTagPlacement.AlignedHead(
                            view, anchor, hostMinU, hostMaxU, headOffsetMm, tagSide);
                        XYZ head = global::KStruct.Core.RebarTagPlacement.AvoidVerticalCollision(
                            view, alignedHead, occupiedHeads, 5.5);

                        Action<IndependentTag, Reference> fallbackPlacement = (tag, reference) =>
                        {
                            tag.TagOrientation = TagOrientation.Horizontal;
                            global::KStruct.Core.RebarTagPlacement.ApplyHorizontalFreeEnd(
                                doc, view, tag, reference, anchor, head);
                        };
                        Action<IndependentTag, Reference> placement = null;
                        if (useColumnPlacement && tagType is FamilySymbol symbol)
                        {
                            placement = (tag, reference) =>
                            {
                                // V3CrossMainTagEngine.MeasureLabel probes +-60 mm on paper; temporarily suspend
                                // Annotation Crop during measurement so Revit does not clip the tag and return null BoundingBox.
                                Parameter annCrop = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                                bool toggledCrop = false;
                                int priorCrop = 0;
                                if (annCrop != null && !annCrop.IsReadOnly && annCrop.AsInteger() != 0)
                                {
                                    priorCrop = annCrop.AsInteger();
                                    annCrop.Set(0);
                                    toggledCrop = true;
                                }
                                try
                                {
                                    global::ColumnRebarPro.V3.V3CrossMainTagEngine.Place(
                                        doc, view, tag, reference, symbol, anchor, hostCenter, halfWidth, halfHeight, 6,
                                        columnObstacles, columnRows, columnHeads);
                                }
                                finally
                                {
                                    if (toggledCrop) annCrop.Set(priorCrop);
                                }
                            };
                        }
                        else
                        {
                            placement = fallbackPlacement;
                            fallbackPlacement = null;
                        }
                        IndependentTag tag = CreateRebarTagWithFallback(
                            doc, view, tagType, bar, orientation, anchor, head, placement, fallbackPlacement);
                        EnsureAnnotationCropIncludes(view, tag.TagHeadPosition);
                        doc.Regenerate();
                        if (!new FilteredElementCollector(doc, view.Id).OfCategory(BuiltInCategory.OST_RebarTags)
                            .ToElementIds().Contains(tag.Id))
                            throw new InvalidOperationException("Tag đã tạo nhưng chưa hiển thị; kiểm tra crop và View Template.");
                        FootingDrawingDetailState.Mark(tag, host, view, TagKind, bar.UniqueId);
                        if (sub.Commit() != TransactionStatus.Committed)
                            throw new InvalidOperationException("Không commit được Rebar Tag.");
                        occupiedHeads.Add(tag.TagHeadPosition);
                    }
                    catch (Exception ex)
                    {
                        if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                        if (columnRows.Count > priorRows) columnRows.RemoveRange(priorRows, columnRows.Count - priorRows);
                        if (columnHeads.Count > priorHeads) columnHeads.RemoveRange(priorHeads, columnHeads.Count - priorHeads);
                        warnings.Add(view.Name + " / thép " + bar.Id.Value + ": chưa gắn được Rebar Tag (" + ex.Message + ").");
                    }
                }
            }
        }

        private static IList<XYZ> RepresentativeBarPoints(Rebar bar)
        {
            var active = Enumerable.Range(0, bar.NumberOfBarPositions).Where(i => bar.DoesBarExistAtPosition(i)).ToList();
            if (active.Count == 0) throw new InvalidOperationException("Không có thanh thép hoạt động trong tập Rebar.");
            int midPos = active[active.Count / 2];
            var points = bar.GetTransformedCenterlineCurves(false, false, true, MultiplanarOption.IncludeAllMultiplanarCurves, midPos)
                .SelectMany(curve => curve.Tessellate()).ToList();
            if (points.Count == 0) throw new InvalidOperationException("Không đọc được đường tâm thép.");
            return points;
        }

        private static XYZ VisualDirectionInView(View view, Rebar bar, IList<XYZ> points)
        {
            XYZ longest = XYZ.Zero;
            for (int i = 1; i < points.Count; i++)
            {
                XYZ delta = points[i] - points[i - 1];
                delta -= view.ViewDirection * delta.DotProduct(view.ViewDirection);
                if (delta.GetLength() > longest.GetLength()) longest = delta;
            }
            double minVisualBarFt = UnitUtils.ConvertToInternalUnits(250.0, UnitTypeId.Millimeters);
            if (longest.GetLength() >= minVisualBarFt) return longest.Normalize();

            // Bar runs perpendicular to the section view (row of dots): orient along the set distribution direction.
            var active = Enumerable.Range(0, bar.NumberOfBarPositions).Where(i => bar.DoesBarExistAtPosition(i)).ToList();
            if (active.Count >= 2)
            {
                var c0 = bar.GetTransformedCenterlineCurves(false, false, true, MultiplanarOption.IncludeAllMultiplanarCurves, active.First());
                var c1 = bar.GetTransformedCenterlineCurves(false, false, true, MultiplanarOption.IncludeAllMultiplanarCurves, active.Last());
                if (c0.Count > 0 && c1.Count > 0)
                {
                    XYZ dist = c1[0].GetEndPoint(0) - c0[0].GetEndPoint(0);
                    dist -= view.ViewDirection * dist.DotProduct(view.ViewDirection);
                    if (dist.GetLength() > 1e-7) return dist.Normalize();
                }
            }
            return longest.GetLength() > 1e-7 ? longest.Normalize() : view.RightDirection.Normalize();
        }

        private static XYZ Project(View view,XYZ point)=>point-view.ViewDirection*(point-view.Origin).DotProduct(view.ViewDirection);
        private static IList<XYZ> BarPoints(Rebar bar)
        {
            int position=Enumerable.Range(0,bar.NumberOfBarPositions).Where(i=>bar.DoesBarExistAtPosition(i)).DefaultIfEmpty(-1).First();
            if(position<0)throw new InvalidOperationException("Không có thanh thép hoạt động trong tập Rebar.");
            var points=bar.GetTransformedCenterlineCurves(false,false,true,MultiplanarOption.IncludeAllMultiplanarCurves,position)
                .SelectMany(curve=>curve.Tessellate()).ToList();
            if(points.Count==0)throw new InvalidOperationException("Không đọc được đường tâm thép.");return points;
        }
        private static IList<XYZ> Directions(View view,Rebar bar,IList<XYZ> first)
        {
            var result=new List<XYZ>();
            Action<XYZ> add=vector=>{
                vector=vector-view.ViewDirection*vector.DotProduct(view.ViewDirection);
                if(vector.GetLength()<1e-7)return;vector=vector.Normalize();
                if(result.All(prior=>Math.Abs(prior.DotProduct(vector))<.9999))result.Add(vector);
            };
            int last=Enumerable.Range(0,bar.NumberOfBarPositions).Where(i=>bar.DoesBarExistAtPosition(i)).DefaultIfEmpty(-1).Last();
            if(last>=0)
            {
                var curves=bar.GetTransformedCenterlineCurves(false,false,true,MultiplanarOption.IncludeAllMultiplanarCurves,last);
                if(curves.Count>0)add(curves[0].GetEndPoint(0)-first[0]);
            }
            XYZ longest=XYZ.Zero;
            for(int i=1;i<first.Count;i++)
            {
                XYZ delta=first[i]-first[i-1];delta-=view.ViewDirection*delta.DotProduct(view.ViewDirection);
                if(delta.GetLength()>longest.GetLength())longest=delta;
            }
            if(longest.GetLength()>1e-7)add(view.ViewDirection.CrossProduct(longest));
            add(view.RightDirection);add(view.UpDirection);return result;
        }
        private static void ExpandAnnotationCrop(View view,int groups,double baseOffsetMm=8.0,IList<string> warnings=null,bool stackGroups=true)
        {
            var manager=view.GetCropRegionShapeManager();if(manager==null||!manager.CanHaveAnnotationCrop)return;
            try
            {
                Parameter active=view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                if(active!=null&&!active.IsReadOnly)active.Set(1);
                double extraMm = stackGroups ? Math.Min(Math.Max(0, groups - 1), 4) * 5.0 + 10.0 : 12.0;
                double space=UnitUtils.ConvertToInternalUnits(baseOffsetMm+extraMm,UnitTypeId.Millimeters);
                manager.LeftAnnotationCropOffset=Math.Max(manager.LeftAnnotationCropOffset,space);
                manager.RightAnnotationCropOffset=Math.Max(manager.RightAnnotationCropOffset,space);
                manager.TopAnnotationCropOffset=Math.Max(manager.TopAnnotationCropOffset,space);
                manager.BottomAnnotationCropOffset=Math.Max(manager.BottomAnnotationCropOffset,space);
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                warnings?.Add(view.Name+": View Template đang khóa Annotation Crop; không tự mở rộng vùng ghi chú.");
            }
        }

        private static void EnsureAnnotationCropIncludes(View view, XYZ headPosition)
        {
            if (headPosition == null) return;
            var manager = view.GetCropRegionShapeManager();
            if (manager == null || !manager.CanHaveAnnotationCrop) return;
            BoundingBoxXYZ crop = view.CropBox;
            if (crop == null || crop.Transform == null) return;
            try
            {
                int scale = Math.Max(1, view.Scale);
                XYZ local = crop.Transform.Inverse.OfPoint(headPosition);
                double padPaper = UnitUtils.ConvertToInternalUnits(12.0, UnitTypeId.Millimeters);
                double needLeft = Math.Max(0, (crop.Min.X - local.X) / scale) + padPaper;
                double needRight = Math.Max(0, (local.X - crop.Max.X) / scale) + padPaper;
                double needBottom = Math.Max(0, (crop.Min.Y - local.Y) / scale) + padPaper;
                double needTop = Math.Max(0, (local.Y - crop.Max.Y) / scale) + padPaper;
                if (needLeft > manager.LeftAnnotationCropOffset) manager.LeftAnnotationCropOffset = needLeft;
                if (needRight > manager.RightAnnotationCropOffset) manager.RightAnnotationCropOffset = needRight;
                if (needBottom > manager.BottomAnnotationCropOffset) manager.BottomAnnotationCropOffset = needBottom;
                if (needTop > manager.TopAnnotationCropOffset) manager.TopAnnotationCropOffset = needTop;
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
        }
    }
}
