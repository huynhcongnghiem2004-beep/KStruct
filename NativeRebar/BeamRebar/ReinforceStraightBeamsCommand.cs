using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Serialization;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace SDK_HD.KStruct.NativeRebar
{
    [Transaction(TransactionMode.Manual)]
    public sealed class ReinforceStraightBeamsCommand : IExternalCommand
    {
        internal sealed class BeamPreviewSupport
        {
            public long ElementId;
            public double StartMm;
            public double EndMm;
            public double WidthMm;
            public double HeightMm;
            public string Kind;
            public string Label;
            public string AxisLabel;
        }

        internal sealed class BeamPreviewSection
        {
            public double StartMm, EndMm, WidthMm, HeightMm, TopElevationMm, BottomElevationMm;
            public string Label;
        }

        internal sealed class DetailedBarSpec
        {
            public string Key;
            public int Count;
            // Index and total count identify this bar's lane within its layer.
            // Older settings omit these fields and keep the original distributed-row behavior.
            public int BarIndex = -1;
            public int BarGroupCount;
            public RebarBarType Type;
            public bool IsTop;
            public double StartMm;
            public double EndMm;
            public double SectionPosition;
            public double LeftHookMm;
            public double RightHookMm;
            public double HookDownMm;
            public RebarHookType StartHook;
            public RebarHookType EndHook;
            public int StartPointIndex;
            public int EndPointIndex = -1;
            public double LeftRatio = 0.25;
            public double RightRatio = 0.25;
        }

        private sealed class BeamFilter : ISelectionFilter
        {
            public bool AllowElement(Element element) => element is FamilyInstance fi && fi.Category != null &&
                fi.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;
            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        private sealed class BarChoice
        {
            public RebarBarType Type { get; private set; }
            public string Display { get; private set; }
            public BarChoice(RebarBarType type)
            {
                Type = type;
                Parameter p = type.get_Parameter(BuiltInParameter.REBAR_BAR_DIAMETER);
                double mm = p != null && p.HasValue ? UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.Millimeters) : 0;
                Display = type.Name + " | Ø" + mm.ToString("0.##") + " mm";
            }
        }

        private sealed class HookChoice
        {
            public RebarHookType Type { get; private set; }
            public string Display { get; private set; }
            public HookChoice(RebarHookType type)
            {
                Type = type;
                Display = type == null ? "Không dùng móc" : type.Name;
            }
        }

        internal sealed class Options
        {
            public List<string> DeletedReinforcementRanges = new List<string>();
            public RebarBarType MainType;
            public RebarBarType TopType;
            public RebarBarType BottomType;
            public RebarBarType TieType;
            public int TopCount;
            public int BottomCount;
            public int TopLayer2Count;
            public int BottomLayer2Count;
            public int TopLayer3Count;
            public int BottomLayer3Count;
            public int SideBarCount;
            public RebarBarType TopLayer2Type;
            public RebarBarType BottomLayer2Type;
            public RebarBarType TopLayer3Type;
            public RebarBarType BottomLayer3Type;
            public RebarBarType SideBarType;
            public RebarHookType TopStartHook, TopEndHook, BottomStartHook, BottomEndHook;
            public RebarShape TieShape;
            public RebarHookType TieStartHook, TieEndHook;
            public RebarShape TopBarShape, BottomBarShape;
            public RebarShape TopLayer2Shape, TopLayer3Shape, BottomLayer2Shape, BottomLayer3Shape;
            public RebarShape SideBarShape;
            public double LongitudinalLayerSpacingMm;
            public double CoverMm;
            public double TieSpacingMm;
            public bool UseZonedTies;
            public bool TcvnCutoffEnabled = true;
            public double TcvnConcreteRbtMpa = 1.05;
            public double TcvnSteelRsMpa = 350.0;
            public double TcvnBondEta1 = 2.5;
            public double TcvnAreaRatio = 1.0;
            public double TcvnAlpha = 1.0;
            public double TieEndZoneLengthMm;
            public double TieEndSpacingMm;
            public double TieMiddleSpacingMm;
            public double StirrupSupportOffsetMm = 50;
            public double SideBarMinimumHeightMm;
            public double SideBarSpacingMm;
            public double SideBarAnchorageMm;
            [XmlIgnore] public List<DetailedBarSpec> DetailedBars = new List<DetailedBarSpec>();
            // Preview-only geometry. The editor reads these from the selected beam;
            // they are intentionally not written to the settings file.
            [XmlIgnore] public double PreviewBeamLengthMm;
            [XmlIgnore] public double PreviewBeamWidthMm;
            [XmlIgnore] public double PreviewBeamHeightMm;
            [XmlIgnore] public string PreviewSectionDescription;
            [XmlIgnore] public List<BeamPreviewSupport> PreviewSupports = new List<BeamPreviewSupport>();
            [XmlIgnore] public List<BeamPreviewSection> PreviewBeamSections = new List<BeamPreviewSection>();
            // Creation geometry is deliberately isolated from densified UI sample
            // segments: the approved 1:6 bottom transition needs stable stations.
            [XmlIgnore] public List<BeamPreviewSection> RebarBeamSections = new List<BeamPreviewSection>();
            [XmlIgnore] public bool PickSecondaryBeamsRequested;
            [XmlIgnore] public List<long> SelectedSecondaryBeamIds = new List<long>();
            [XmlIgnore] public SDK_HD.KStruct.RevitPreview.ProjectBreakLineSnapshot ProjectBreakLines;
            [XmlIgnore] public string SelectedBreakLineLabel;
        }

        private sealed class Frame
        {
            public XYZ Origin, Axis, Width, Up;
            public double HalfLength, WidthCenter, HeightCenter, HalfWidth, HalfHeight;
        }

        private sealed class BeamRunSegment
        {
            public FamilyInstance Beam;
            public Frame Frame;
            public double StartMm, EndMm;
            public bool Forward;
        }

        private sealed class BeamRun
        {
            public Frame Frame;
            public double LengthMm;
            public List<BeamRunSegment> Segments = new List<BeamRunSegment>();
        }

        private static BeamRun TryBuildBeamRun(IList<FamilyInstance> beams, Document doc)
        {
            if (beams == null || beams.Count < 2) return null;
            Frame reference = GetFrame(beams[0], doc);
            var raw = new List<Tuple<FamilyInstance, Frame, double, double, bool>>();
            double planTolerance = UnitUtils.ConvertToInternalUnits(50, UnitTypeId.Millimeters);
            double topTolerance = UnitUtils.ConvertToInternalUnits(50, UnitTypeId.Millimeters);
            double refTop = reference.Origin.DotProduct(reference.Up) + reference.HeightCenter + reference.HalfHeight;
            foreach (FamilyInstance beam in beams)
            {
                Frame frame;
                try { frame = GetFrame(beam, doc); }
                catch { return null; }
                double alignment = frame.Axis.DotProduct(reference.Axis);
                if (Math.Abs(alignment) < 0.999) return null;
                XYZ delta = frame.Origin - reference.Origin;
                double lateralOffset = Math.Abs(delta.DotProduct(reference.Width) + frame.WidthCenter - reference.WidthCenter);
                double segTop = frame.Origin.DotProduct(reference.Up) + frame.HeightCenter + frame.HalfHeight;
                double topOffset = Math.Abs(segTop - refTop);
                if (lateralOffset > planTolerance || topOffset > topTolerance) return null;
                double center = delta.DotProduct(reference.Axis);
                double halfLength = frame.HalfLength;
                raw.Add(Tuple.Create(beam, frame, center - halfLength, center + halfLength, alignment >= 0));
            }
            raw = raw.OrderBy(item => item.Item3).ToList();
            double gapTolerance = UnitUtils.ConvertToInternalUnits(1000, UnitTypeId.Millimeters);
            for (int i = 1; i < raw.Count; i++)
                if (raw[i].Item3 - raw[i - 1].Item4 > gapTolerance) return null;
            double runStart = raw[0].Item3, runEnd = raw.Max(item => item.Item4);
            if (runEnd - runStart < doc.Application.ShortCurveTolerance) return null;
            double centerStation = (runStart + runEnd) / 2.0;
            var runFrame = new Frame
            {
                Origin = reference.Origin + reference.Axis * centerStation,
                Axis = reference.Axis, Width = reference.Width, Up = reference.Up,
                HalfLength = (runEnd - runStart) / 2.0,
                WidthCenter = reference.WidthCenter, HeightCenter = reference.HeightCenter,
                HalfWidth = raw.Max(item => item.Item2.HalfWidth), HalfHeight = raw.Max(item => item.Item2.HalfHeight)
            };
            var run = new BeamRun
            {
                Frame = runFrame,
                LengthMm = UnitUtils.ConvertFromInternalUnits(runEnd - runStart, UnitTypeId.Millimeters)
            };
            foreach (var item in raw)
            {
                double startMm = UnitUtils.ConvertFromInternalUnits(item.Item3 - runStart, UnitTypeId.Millimeters);
                double endMm = UnitUtils.ConvertFromInternalUnits(item.Item4 - runStart, UnitTypeId.Millimeters);
                run.Segments.Add(new BeamRunSegment
                {
                    Beam = item.Item1, Frame = item.Item2, StartMm = startMm, EndMm = endMm, Forward = item.Item5
                });
            }
            return run;
        }

        private static string DescribeBeamRun(BeamRun run)
        {
            return "Dầm ghép " + run.Segments.Count + " đoạn cùng trục · " + string.Join(" | ", run.Segments.Select(segment =>
                segment.StartMm.ToString("0") + "–" + segment.EndMm.ToString("0") + " mm: " +
                UnitUtils.ConvertFromInternalUnits(segment.Frame.HalfWidth * 2, UnitTypeId.Millimeters).ToString("0") + "×" +
                UnitUtils.ConvertFromInternalUnits(segment.Frame.HalfHeight * 2, UnitTypeId.Millimeters).ToString("0") + " mm"));
        }

        private static List<BeamPreviewSection> BuildPreviewSections(BeamRun run)
        {
            var sections = new List<BeamPreviewSection>();
            var ordered = run.Segments.OrderBy(segment => segment.StartMm).ToList();
            var breaks = new List<double> { 0 };
            for (int i = 0; i + 1 < ordered.Count; i++)
                breaks.Add(Math.Max(0, Math.Min(run.LengthMm, (ordered[i].EndMm + ordered[i + 1].StartMm) / 2.0)));
            breaks.Add(run.LengthMm);
            for (int i = 0; i < ordered.Count; i++)
            {
                BeamRunSegment segment = ordered[i];
                Frame frame = segment.Frame;
                XYZ offset = frame.Origin - run.Frame.Origin;
                double widthSign = frame.Width.DotProduct(run.Frame.Width);
                double heightSign = frame.Up.DotProduct(run.Frame.Up);
                double centerH = offset.DotProduct(run.Frame.Up) + frame.HeightCenter * heightSign;
                double halfH = frame.HalfHeight * Math.Abs(heightSign);
                double widthMm = UnitUtils.ConvertFromInternalUnits(frame.HalfWidth * 2, UnitTypeId.Millimeters);
                double heightMm = UnitUtils.ConvertFromInternalUnits(frame.HalfHeight * 2, UnitTypeId.Millimeters);
                sections.Add(new BeamPreviewSection
                {
                    StartMm = breaks[i], EndMm = breaks[i + 1], WidthMm = widthMm, HeightMm = heightMm,
                    TopElevationMm = UnitUtils.ConvertFromInternalUnits(centerH + halfH, UnitTypeId.Millimeters),
                    BottomElevationMm = UnitUtils.ConvertFromInternalUnits(centerH - halfH, UnitTypeId.Millimeters),
                    Label = "Đoạn " + (i + 1) + " · " + widthMm.ToString("0") + "×" + heightMm.ToString("0") + " mm"
                });
            }
            return sections;
        }

        private static void ApplyRunSegmentOptions(Options options, BeamRun run, BeamRunSegment segment)
        {
            double totalLength = run.LengthMm;
            double segmentLength = segment.EndMm - segment.StartMm;
            var mapped = new List<DetailedBarSpec>();
            var source = (options.DetailedBars ?? new List<DetailedBarSpec>()).ToList();
            foreach (DetailedBarSpec bar in source)
            {
                if (bar == null || bar.Count <= 0) continue;
                double globalStart = Math.Max(0, bar.StartMm);
                double globalEnd = Math.Min(totalLength, bar.EndMm);
                double clippedStart = Math.Max(globalStart, segment.StartMm);
                double clippedEnd = Math.Min(globalEnd, segment.EndMm);
                if (clippedEnd - clippedStart < 50) continue;
                double localStart = segment.Forward ? clippedStart - segment.StartMm : segment.EndMm - clippedEnd;
                double localEnd = segment.Forward ? clippedEnd - segment.StartMm : segment.EndMm - clippedStart;
                bool atStartOfGlobal = segment.Forward
                    ? Math.Abs(clippedStart - globalStart) < 1 && Math.Abs(localStart) < 1
                    : Math.Abs(clippedEnd - globalEnd) < 1 && Math.Abs(localStart) < 1;
                bool atEndOfGlobal = segment.Forward
                    ? Math.Abs(clippedEnd - globalEnd) < 1 && Math.Abs(localEnd - segmentLength) < 1
                    : Math.Abs(clippedStart - globalStart) < 1 && Math.Abs(localEnd - segmentLength) < 1;
                mapped.Add(new DetailedBarSpec
                {
                    Key = bar.Key, Count = bar.Count, BarIndex = bar.BarIndex, BarGroupCount = bar.BarGroupCount,
                    Type = bar.Type, IsTop = bar.IsTop, StartMm = localStart, EndMm = localEnd,
                    SectionPosition = bar.SectionPosition,
                    LeftHookMm = segment.Forward ? bar.LeftHookMm : bar.RightHookMm,
                    RightHookMm = segment.Forward ? bar.RightHookMm : bar.LeftHookMm,
                    HookDownMm = bar.HookDownMm, StartPointIndex = bar.StartPointIndex, EndPointIndex = bar.EndPointIndex,
                    LeftRatio = segment.Forward ? bar.LeftRatio : bar.RightRatio,
                    RightRatio = segment.Forward ? bar.RightRatio : bar.LeftRatio,
                    StartHook = atStartOfGlobal ? (segment.Forward ? bar.StartHook : bar.EndHook) : null,
                    EndHook = atEndOfGlobal ? (segment.Forward ? bar.EndHook : bar.StartHook) : null
                });
            }
            options.DetailedBars = mapped;
            options.PreviewBeamLengthMm = segmentLength;
            options.PreviewSupports = (options.PreviewSupports ?? new List<BeamPreviewSupport>())
                .Select(support =>
                {
                    double a = Math.Max(segment.StartMm, support.StartMm);
                    double b = Math.Min(segment.EndMm, support.EndMm);
                    if (b <= a) return null;
                    return new BeamPreviewSupport
                    {
                        ElementId = support.ElementId, Kind = support.Kind, Label = support.Label, AxisLabel = support.AxisLabel,
                        StartMm = segment.Forward ? a - segment.StartMm : segment.EndMm - b,
                        EndMm = segment.Forward ? b - segment.StartMm : segment.EndMm - a,
                        WidthMm = support.WidthMm, HeightMm = support.HeightMm
                    };
                }).Where(support => support != null).OrderBy(support => support.StartMm).ToList();
            void DisableAbsentLayer(string key, bool hasSavedDetails, Action<int> setCount, int count)
            {
                if (hasSavedDetails && !mapped.Any(bar => bar.Key == key)) setCount(0);
                else setCount(count);
            }
            // Layer counts are kept only where the run's detailed bars intersect this segment.
            DisableAbsentLayer("top", source.Any(bar => bar.Key == "top"), value => options.TopCount = value, options.TopCount);
            DisableAbsentLayer("bottom", source.Any(bar => bar.Key == "bottom"), value => options.BottomCount = value, options.BottomCount);
            DisableAbsentLayer("top1", source.Any(bar => bar.Key == "top1"), value => options.TopLayer2Count = value, options.TopLayer2Count);
            DisableAbsentLayer("bottom1", source.Any(bar => bar.Key == "bottom1"), value => options.BottomLayer2Count = value, options.BottomLayer2Count);
            DisableAbsentLayer("top2", source.Any(bar => bar.Key == "top2"), value => options.TopLayer3Count = value, options.TopLayer3Count);
            DisableAbsentLayer("bottom2", source.Any(bar => bar.Key == "bottom2"), value => options.BottomLayer3Count = value, options.BottomLayer3Count);
        }

        private sealed class BeamLocalBounds
        {
            public double MinAxis = double.PositiveInfinity, MaxAxis = double.NegativeInfinity;
            public double MinWidth = double.PositiveInfinity, MaxWidth = double.NegativeInfinity;
            public double MinHeight = double.PositiveInfinity, MaxHeight = double.NegativeInfinity;
        }

        private static Frame BuildRunRebarEnvelope(BeamRun run)
        {
            double minW = double.NegativeInfinity, maxW = double.PositiveInfinity;
            double minH = double.NegativeInfinity, maxH = double.PositiveInfinity;
            foreach (BeamRunSegment segment in run.Segments)
            {
                Frame frame = segment.Frame;
                XYZ offset = frame.Origin - run.Frame.Origin;
                double widthSign = frame.Width.DotProduct(run.Frame.Width);
                double heightSign = frame.Up.DotProduct(run.Frame.Up);
                double centerW = offset.DotProduct(run.Frame.Width) + frame.WidthCenter * widthSign;
                double centerH = offset.DotProduct(run.Frame.Up) + frame.HeightCenter * heightSign;
                double halfW = frame.HalfWidth * Math.Abs(widthSign);
                double halfH = frame.HalfHeight * Math.Abs(heightSign);
                minW = Math.Max(minW, centerW - halfW); maxW = Math.Min(maxW, centerW + halfW);
                minH = Math.Max(minH, centerH - halfH); maxH = Math.Min(maxH, centerH + halfH);
            }
            if (maxW - minW < 1e-6 || maxH - minH < 1e-6)
                throw new InvalidOperationException("Các tiết diện đã chọn không có vùng giao nhau để đặt một bộ thép dọc liên tục. Kiểm tra cao độ/trục của các đoạn dầm.");
            return new Frame
            {
                Origin = run.Frame.Origin, Axis = run.Frame.Axis, Width = run.Frame.Width, Up = run.Frame.Up,
                HalfLength = run.Frame.HalfLength, WidthCenter = (minW + maxW) / 2.0,
                HeightCenter = (minH + maxH) / 2.0, HalfWidth = (maxW - minW) / 2.0,
                HalfHeight = (maxH - minH) / 2.0
            };
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument ui = data.Application.ActiveUIDocument;
            if (ui == null || ui.Document.IsFamilyDocument) return Result.Cancelled;
            Document doc = ui.Document;
            try
            {
                List<FamilyInstance> beams = ui.Selection.GetElementIds().Select(doc.GetElement).OfType<FamilyInstance>()
                    .Where(IsStructuralBeam).Distinct().ToList();
                if (beams.Count == 0)
                {
                    IList<Reference> picked = ui.Selection.PickObjects(ObjectType.Element, new BeamFilter(), "Chọn dầm thẳng (kể cả dầm chéo) tiết diện chữ nhật cần bố trí cốt thép");
                    beams = picked.Select(r => doc.GetElement(r)).OfType<FamilyInstance>().Where(IsStructuralBeam).Distinct().ToList();
                }
                if (beams.Count == 0) return Result.Cancelled;
                List<RebarBarType> types = new FilteredElementCollector(doc).OfClass(typeof(RebarBarType))
                    .Cast<RebarBarType>().OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (types.Count == 0) throw new InvalidOperationException("Project chưa có RebarBarType.");
                List<RebarHookType> hookTypes = new FilteredElementCollector(doc).OfClass(typeof(RebarHookType))
                    .Cast<RebarHookType>().OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                Options defaults = LoadSettings(doc, types, hookTypes) ?? new Options();
                BeamRun beamRun = TryBuildBeamRun(beams, doc);
                Frame previewFrame = beamRun?.Frame ?? GetFrame(beams[0], doc);
                defaults.PreviewBeamLengthMm = beamRun?.LengthMm ?? UnitUtils.ConvertFromInternalUnits(previewFrame.HalfLength * 2.0, UnitTypeId.Millimeters);
                defaults.PreviewBeamWidthMm = beamRun?.Segments.Max(segment => UnitUtils.ConvertFromInternalUnits(segment.Frame.HalfWidth * 2.0, UnitTypeId.Millimeters))
                    ?? UnitUtils.ConvertFromInternalUnits(previewFrame.HalfWidth * 2.0, UnitTypeId.Millimeters);
                defaults.PreviewBeamHeightMm = beamRun?.Segments.Max(segment => UnitUtils.ConvertFromInternalUnits(segment.Frame.HalfHeight * 2.0, UnitTypeId.Millimeters))
                    ?? UnitUtils.ConvertFromInternalUnits(previewFrame.HalfHeight * 2.0, UnitTypeId.Millimeters);
                defaults.PreviewSupports = beamRun == null
                    ? FindBeamPreviewSupports(doc, beams[0], previewFrame, new[] { beams[0].Id })
                    : FindBeamPreviewSupports(doc, beams[0], previewFrame, beams.Select(beam => beam.Id).ToList());
                defaults.PreviewBeamSections = new List<BeamPreviewSection>();
                defaults.PreviewSectionDescription = beamRun == null
                    ? DetectSectionChanges(beams, doc, defaults.PreviewBeamSections) : DescribeBeamRun(beamRun);
                if (beamRun != null)
                {
                    // Preserve variable cross-sections *inside* each Family. The
                    // former BuildPreviewSections(run) only sampled one bounding
                    // rectangle per selected beam and silently lost local steps.
                    var mappedSections = new List<BeamPreviewSection>();
                    foreach (BeamRunSegment segment in beamRun.Segments.OrderBy(item => item.StartMm))
                    {
                        var local = new List<BeamPreviewSection>();
                        DetectSectionChanges(new List<FamilyInstance> { segment.Beam }, doc, local);
                        double length = segment.EndMm - segment.StartMm;
                        double localLength = UnitUtils.ConvertFromInternalUnits(
                            segment.Frame.HalfLength * 2, UnitTypeId.Millimeters);
                        double scale = localLength > 0 ? length / localLength : 1;
                        double elevationShift = UnitUtils.ConvertFromInternalUnits(
                            (segment.Frame.Origin - beamRun.Frame.Origin).DotProduct(beamRun.Frame.Up),
                            UnitTypeId.Millimeters);
                        double upSign = segment.Frame.Up.DotProduct(beamRun.Frame.Up);
                        foreach (BeamPreviewSection section in local)
                        {
                            double from = segment.Forward ? section.StartMm : localLength - section.EndMm;
                            double to = segment.Forward ? section.EndMm : localLength - section.StartMm;
                            double top = elevationShift + section.TopElevationMm * upSign;
                            double bottom = elevationShift + section.BottomElevationMm * upSign;
                            if (top < bottom) { double tmp = top; top = bottom; bottom = tmp; }
                            mappedSections.Add(new BeamPreviewSection
                            {
                                StartMm = segment.StartMm + from * scale,
                                EndMm = segment.StartMm + to * scale,
                                WidthMm = section.WidthMm, HeightMm = section.HeightMm,
                                TopElevationMm = top, BottomElevationMm = bottom,
                                Label = "Dầm " + segment.Beam.Id.Value + " · " + section.Label
                            });
                        }
                    }
                    defaults.PreviewBeamSections = mappedSections.Count > 0
                        ? mappedSections.OrderBy(section => section.StartMm).ToList()
                        : BuildPreviewSections(beamRun);
                    defaults.PreviewSectionDescription +=
                        " · " + defaults.PreviewBeamSections.Count + " đoạn tiết diện đo từ Solid";
                }
                // Reuse the previously proven section detection for the actual
                // bottom-bar 1:6 transitions. Dense triangulated samples serve
                // the visual preview only; feeding every sample into the old
                // ramp builder introduces artificial bends and Shape mismatches.
                defaults.RebarBeamSections = beamRun != null
                    ? BuildPreviewSections(beamRun)
                    : new List<BeamPreviewSection>();
                if (beamRun == null)
                    DetectLegacyRebarSectionChanges(new List<FamilyInstance> { beams[0] },
                        doc, defaults.RebarBeamSections);
                if (defaults.RebarBeamSections.Count == 0)
                    defaults.RebarBeamSections = defaults.PreviewBeamSections.ToList();
                if (defaults.PreviewBeamSections.Count == 0)
                    defaults.PreviewBeamSections.Add(new BeamPreviewSection {
                        StartMm = 0, EndMm = defaults.PreviewBeamLengthMm,
                        WidthMm = defaults.PreviewBeamWidthMm, HeightMm = defaults.PreviewBeamHeightMm,
                        TopElevationMm = UnitUtils.ConvertFromInternalUnits(previewFrame.HeightCenter + previewFrame.HalfHeight, UnitTypeId.Millimeters),
                        BottomElevationMm = UnitUtils.ConvertFromInternalUnits(previewFrame.HeightCenter - previewFrame.HalfHeight, UnitTypeId.Millimeters),
                        Label = "Tiết diện chưa phân đoạn"
                    });
                defaults.ProjectBreakLines = SDK_HD.KStruct.RevitPreview.RevitProjectBreakLineCatalog.Read(doc);
                Options options;
                while (true)
                {
                    options = BeamRebarEditorWindow.ShowQuick(data.Application.MainWindowHandle, types, hookTypes,
                        defaults, false, null, current => SaveSettings(doc, current));
                    if (options == null) return Result.Cancelled;
                    if (!options.PickSecondaryBeamsRequested) break;

                    options.PickSecondaryBeamsRequested = false;
                    IList<Reference> pickedSecondary;
                    try
                    {
                        pickedSecondary = ui.Selection.PickObjects(ObjectType.Element, new BeamFilter(),
                            "Chọn nhiều dầm phụ giao với dầm đang chọn, rồi nhấn Finish");
                    }
                    catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                    {
                        defaults = options;
                        continue;
                    }
                    var secondaryIds = pickedSecondary.Select(reference => reference.ElementId)
                        .Where(id => id != null && !beams.Any(beam => beam.Id == id)).Distinct().ToList();
                    options.SelectedSecondaryBeamIds = secondaryIds.Select(id => id.Value).ToList();
                    defaults = options;
                    Frame selectedFrame = beamRun?.Frame ?? GetFrame(beams[0], doc);
                    options.PreviewSupports = FindBeamPreviewSupports(doc, beams[0], selectedFrame,
                        beams.Select(beam => beam.Id).ToList(), secondaryIds);
                    int matchedSecondary = options.PreviewSupports.Count(s => s.Kind == "Dầm phụ giao" || s.Kind == "Dầm giao");
                    if (secondaryIds.Count > 0 && matchedSecondary == 0)
                    {
                        TaskDialog.Show("KStruct - Chọn dầm phụ giao",
                            "Không tìm thấy dầm phụ vuông góc hợp lệ trong " + secondaryIds.Count +
                            " dầm vừa chọn. Kiểm tra xem dầm có giao cắt và không song song với dầm chính không.");
                    }
                }
                options = BeamRebarShapeSelectionWindow.AutoAssign(doc, options);
                ValidateRequiredShapes(options);
                string settingSaveNotice = null;
                try { SaveSettings(doc, options); }
                catch (Exception saveError) { settingSaveNotice = "\nKhông lưu được setting cho project: " + saveError.Message; }

                int completed = 0, mainBars = 0, ties = 0, replacedBars = 0;
                var skipped = new List<string>();
                using (Transaction tx = new Transaction(doc, "KStruct - Cốt thép dầm thẳng"))
                {
                    tx.Start();
                    var previousByBeam = beams.ToDictionary(beam => beam.Id, beam => FindManagedBeamBars(doc, beam.Id));
                    bool continuousRunBarsCreated = false;
                    foreach (FamilyInstance beam in beams)
                    {
                        using (SubTransaction sub = new SubTransaction(doc))
                        {
                            sub.Start();
                            try
                            {
                                Frame frame = GetFrame(beam, doc);
                                List<ElementId> previousManagedBars = previousByBeam[beam.Id];
                                // Replace inside this SubTransaction: failures roll back both the deletion and the new set,
                                // while Revit never evaluates temporary old/new duplicates at the parent transaction commit.
                                if (previousManagedBars.Count > 0) DeleteManagedBarsSafely(doc, previousManagedBars);
                                List<BeamPreviewSupport> originalSupports = options.PreviewSupports;
                                List<DetailedBarSpec> originalBars = options.DetailedBars;
                                double originalLength = options.PreviewBeamLengthMm;
                                int[] originalCounts = { options.TopCount, options.BottomCount, options.TopLayer2Count, options.BottomLayer2Count,
                                    options.TopLayer3Count, options.BottomLayer3Count };
                                bool createRunBarsNow = beamRun != null && !continuousRunBarsCreated;
                                int tieCount;
                                // Restoring mutable settings must cover every operation,
                                // including continuous run bars and support detection.
                                // An exception in either step must not leak this beam's
                                // temporary segment values into the following beam.
                                try
                                {
                                    if (createRunBarsNow)
                                        CreateBeamRebar(doc, beam, BuildRunRebarEnvelope(beamRun), options, true, false);
                                    if (beamRun != null)
                                        ApplyRunSegmentOptions(options, beamRun, beamRun.Segments.First(segment => segment.Beam.Id == beam.Id));
                                    else
                                    {
                                        double beamLengthMm = UnitUtils.ConvertFromInternalUnits(frame.HalfLength * 2.0, UnitTypeId.Millimeters);
                                        if (options.DetailedBars != null && options.DetailedBars.Count > 0 &&
                                            options.PreviewBeamLengthMm > 1.0 &&
                                            Math.Abs(beamLengthMm - options.PreviewBeamLengthMm) > 1.0)
                                        {
                                            double ratio = beamLengthMm / options.PreviewBeamLengthMm;
                                            options.DetailedBars = options.DetailedBars
                                                .Select(bar =>
                                                {
                                                    bool isContinuousMain = bar.Key == "top" || bar.Key == "bottom";
                                                    double scaledStart = isContinuousMain ? 0.0 : Math.Max(0.0, Math.Min(beamLengthMm, bar.StartMm * ratio));
                                                    double scaledEnd = isContinuousMain ? beamLengthMm : Math.Max(scaledStart, Math.Min(beamLengthMm, bar.EndMm * ratio));
                                                    return new DetailedBarSpec
                                                    {
                                                        Key = bar.Key, Count = bar.Count, BarIndex = bar.BarIndex, BarGroupCount = bar.BarGroupCount,
                                                        Type = bar.Type, IsTop = bar.IsTop, StartMm = scaledStart, EndMm = scaledEnd,
                                                        SectionPosition = bar.SectionPosition,
                                                        LeftHookMm = bar.LeftHookMm, RightHookMm = bar.RightHookMm,
                                                        HookDownMm = bar.HookDownMm, StartPointIndex = bar.StartPointIndex, EndPointIndex = bar.EndPointIndex,
                                                        LeftRatio = bar.LeftRatio, RightRatio = bar.RightRatio,
                                                        StartHook = bar.StartHook, EndHook = bar.EndHook
                                                    };
                                                }).ToList();
                                        }
                                        options.PreviewBeamLengthMm = beamLengthMm;
                                        options.PreviewSupports = FindBeamPreviewSupports(doc, beam, frame, new[] { beam.Id },
                                            (options.SelectedSecondaryBeamIds ?? new List<long>()).Select(id => new ElementId(id)).ToList());
                                    }
                                    tieCount = CreateBeamRebar(doc, beam, frame, options, beamRun == null, true);
                                }
                                finally
                                {
                                    options.PreviewSupports = originalSupports;
                                    options.DetailedBars = originalBars;
                                    options.PreviewBeamLengthMm = originalLength;
                                    options.TopCount = originalCounts[0]; options.BottomCount = originalCounts[1];
                                    options.TopLayer2Count = originalCounts[2]; options.BottomLayer2Count = originalCounts[3];
                                    options.TopLayer3Count = originalCounts[4]; options.BottomLayer3Count = originalCounts[5];
                                }
                                if (tieCount <= 0) throw new InvalidOperationException("Không tạo được bộ thép mới; bộ KStruct cũ được giữ nguyên.");
                                if (sub.Commit() != TransactionStatus.Committed)
                                    throw new InvalidOperationException("Revit không chấp nhận cốt thép dầm.");
                                if (createRunBarsNow) continuousRunBarsCreated = true;
                                completed++;
                                replacedBars += previousManagedBars.Count;
                                if (beamRun == null || createRunBarsNow)
                                    mainBars += options.TopCount + options.BottomCount + options.TopLayer2Count + options.BottomLayer2Count + options.TopLayer3Count + options.BottomLayer3Count + options.SideBarCount * 2;
                                ties += tieCount;
                            }
                            catch (Exception ex)
                            {
                                if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                                skipped.Add("Dầm " + beam.Id.Value + ": " + ex.Message);
                            }
                        }
                    }
                    if (completed == 0)
                    {
                        tx.RollBack();
                        TaskDialog.Show("KStruct - Cốt thép dầm", "Không tạo được cốt thép cho dầm nào.\n" + string.Join("\n", skipped.Take(8)));
                        return Result.Cancelled;
                    }
                    if (tx.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit không chấp nhận cốt thép mới.");
                }
                string report = "Đã gia cường " + completed + "/" + beams.Count + " dầm. Thép dọc: " + mainBars + " thanh; đai: " + ties + " cái.";
                if (settingSaveNotice == null) report += " Đã nhớ cấu hình nhanh và các thanh chi tiết cho project này.";
                else report += settingSaveNotice;
                if (replacedBars > 0) report += " Đã thay " + replacedBars + " thanh KStruct cũ sau khi tạo bộ mới thành công.";
                if (options.UseZonedTies) report += " Đai dùng bước riêng cho vùng đầu và vùng giữa.";
                bool hasTcvnCuts = (options.DetailedBars ?? new List<DetailedBarSpec>()).Any(b => b.Count > 0 &&
                    (b.StartMm > 0 || b.EndMm < options.PreviewBeamLengthMm));
                if (options.TcvnCutoffEnabled && hasTcvnCuts)
                    report += " Điểm cắt nội bộ đã được kéo dài neo theo TCVN 5574:2018, 10.3.5; cần kiểm tra nội lực tại mặt cắt nghiêng theo 8.1.3.4 trong hồ sơ tính toán.";
                if (skipped.Count > 0) report += "\nBỏ qua " + skipped.Count + " dầm:\n" + string.Join("\n", skipped.Take(8));
                TaskDialog.Show("KStruct - Cốt thép dầm", report);
                return Result.Succeeded;
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Cốt thép dầm", ex.Message);
                return Result.Failed;
            }
        }

        // This must be called inside the owning SubTransaction. Revit may cascade-delete
        // tags, dimensions or other dependent elements when an existing Rebar is deleted.
        // Throwing here rolls back the whole beam replacement, including the new bars.
        private static void DeleteManagedBarsSafely(Document doc, IList<ElementId> managedBarIds)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (managedBarIds == null || managedBarIds.Count == 0) return;

            var expected = new HashSet<ElementId>(managedBarIds);
            ICollection<ElementId> deleted = doc.Delete(managedBarIds);
            List<ElementId> unexpected = deleted.Where(id => !expected.Contains(id)).ToList();
            if (unexpected.Count > 0)
                throw new InvalidOperationException(
                    "Không thể thay thép vì Revit sẽ xóa kèm " + unexpected.Count +
                    " phần tử phụ thuộc (Tag/Dimension hoặc đối tượng khác). " +
                    "Đã rollback dầm này để giữ nguyên hồ sơ.");
        }

        private static bool IsStructuralBeam(FamilyInstance beam) => beam.Category != null &&
            beam.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFraming;

        private static string DetectSectionChanges(IList<FamilyInstance> beams, Document doc,
            List<BeamPreviewSection> previewSections = null)
        {
            var descriptions = new List<string>();
            IEnumerable<Solid> ReadSolids(GeometryElement geometry)
            {
                if (geometry == null) yield break;
                foreach (GeometryObject item in geometry)
                {
                    if (item is Solid solid && solid.Volume > 1e-9) yield return solid;
                    if (item is GeometryInstance instance)
                        foreach (Solid nested in ReadSolids(instance.GetInstanceGeometry())) yield return nested;
                }
            }
            foreach (FamilyInstance beam in beams)
            {
                Frame frame = GetFrame(beam, doc);
                var geometry = beam.get_Geometry(new Autodesk.Revit.DB.Options
                {
                    DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false,
                    ComputeReferences = false
                });
                var solids = ReadSolids(geometry).ToList();
                // An edge-only scan misses internal section changes where a mesh
                // face crosses the sample plane without a solid edge. Triangulate
                // the real visible solids and intersect every triangle edge with
                // transverse station planes.
                var triangles = new List<XYZ[]>();
                var boundaries = new List<double> { -frame.HalfLength, frame.HalfLength };
                foreach (Solid solid in solids)
                    foreach (Face face in solid.Faces)
                    {
                        Mesh mesh;
                        try { mesh = face.Triangulate(); }
                        catch { continue; }
                        if (mesh == null) continue;
                        for (int t = 0; t < mesh.NumTriangles; t++)
                        {
                            MeshTriangle tri = mesh.get_Triangle(t);
                            XYZ[] vertices = { tri.get_Vertex(0), tri.get_Vertex(1), tri.get_Vertex(2) };
                            triangles.Add(vertices);
                            foreach (XYZ v in vertices)
                            {
                                double station = (v - frame.Origin).DotProduct(frame.Axis);
                                if (station > -frame.HalfLength && station < frame.HalfLength)
                                    boundaries.Add(station);
                            }
                        }
                    }
                double tolerance = UnitUtils.ConvertToInternalUnits(1, UnitTypeId.Millimeters);
                double maxStep = UnitUtils.ConvertToInternalUnits(200, UnitTypeId.Millimeters);
                int uniformCount = Math.Max(1, Math.Min(250,
                    (int)Math.Ceiling(2 * frame.HalfLength / Math.Max(tolerance, maxStep))));
                for (int i = 1; i < uniformCount; i++)
                    boundaries.Add(-frame.HalfLength + 2 * frame.HalfLength * i / uniformCount);
                var nodes = new List<double>();
                foreach (double station in boundaries.OrderBy(value => value))
                    if (nodes.Count == 0 || station - nodes[nodes.Count - 1] > tolerance)
                        nodes.Add(station);
                var sections = new List<string>();
                var dimensions = new List<string>();
                for (int interval = 0; interval + 1 < nodes.Count; interval++)
                {
                    if (nodes[interval + 1] - nodes[interval] < tolerance * 2) continue;
                    double station = (nodes[interval] + nodes[interval + 1]) / 2;
                    var intersections = new List<XYZ>();
                    foreach (XYZ[] tri in triangles)
                        for (int edge = 0; edge < 3; edge++)
                        {
                            XYZ p = tri[edge], q = tri[(edge + 1) % 3];
                            double from = (p - frame.Origin).DotProduct(frame.Axis);
                            double to = (q - frame.Origin).DotProduct(frame.Axis);
                            if (Math.Abs(to - from) < 1e-10 ||
                                station < Math.Min(from, to) || station > Math.Max(from, to)) continue;
                            intersections.Add(p + (q - p) * ((station - from) / (to - from)));
                        }
                    if (intersections.Count < 3) continue;
                    double minWidth = intersections.Min(p => (p - frame.Origin).DotProduct(frame.Width));
                    double maxWidth = intersections.Max(p => (p - frame.Origin).DotProduct(frame.Width));
                    double minHeight = intersections.Min(p => (p - frame.Origin).DotProduct(frame.Up));
                    double maxHeight = intersections.Max(p => (p - frame.Origin).DotProduct(frame.Up));
                    double width = UnitUtils.ConvertFromInternalUnits(maxWidth - minWidth, UnitTypeId.Millimeters);
                    double height = UnitUtils.ConvertFromInternalUnits(maxHeight - minHeight, UnitTypeId.Millimeters);
                    if (width <= 1 || height <= 1) continue;
                    string size = Math.Round(width) + " × " + Math.Round(height);
                    dimensions.Add(size);
                    double startMm = UnitUtils.ConvertFromInternalUnits(nodes[interval] + frame.HalfLength, UnitTypeId.Millimeters);
                    double endMm = UnitUtils.ConvertFromInternalUnits(nodes[interval + 1] + frame.HalfLength, UnitTypeId.Millimeters);
                    double topMm = UnitUtils.ConvertFromInternalUnits(maxHeight, UnitTypeId.Millimeters);
                    double bottomMm = UnitUtils.ConvertFromInternalUnits(minHeight, UnitTypeId.Millimeters);
                    if (previewSections != null && beam.Id == beams[0].Id)
                    {
                        var previous = previewSections.LastOrDefault();
                        // Merge tiny triangulation/sampling intervals that have the
                        // same measurable section; 2mm absorbs facet noise.
                        if (previous != null && Math.Abs(previous.EndMm - startMm) <= 2 &&
                            Math.Abs(previous.WidthMm - width) <= 2 && Math.Abs(previous.HeightMm - height) <= 2 &&
                            Math.Abs(previous.TopElevationMm - topMm) <= 2 &&
                            Math.Abs(previous.BottomElevationMm - bottomMm) <= 2)
                            previous.EndMm = endMm;
                        else
                            previewSections.Add(new BeamPreviewSection
                            {
                                StartMm = startMm, EndMm = endMm, WidthMm = width, HeightMm = height,
                                TopElevationMm = topMm, BottomElevationMm = bottomMm,
                                Label = "Đoạn " + (previewSections.Count + 1) + " · " + size + " mm"
                            });
                    }
                    sections.Add(startMm.ToString("0") + "–" + endMm.ToString("0") + " mm: " + size);
                }
                var uniqueSections = dimensions.Distinct().ToList();
                descriptions.Add("Dầm " + beam.Id.Value + " · " +
                    (uniqueSections.Count > 1 ? "thay đổi tiết diện " : "tiết diện ") +
                    (uniqueSections.Count > 0 ? string.Join(" | ", sections.Take(12)) + " mm" : "chưa đo được"));
            }
            return string.Join(" | ", descriptions);
        }

        private static string DetectLegacyRebarSectionChanges(IList<FamilyInstance> beams, Document doc,
            List<BeamPreviewSection> previewSections = null)
        {
            var descriptions = new List<string>();
            IEnumerable<Solid> ReadSolids(GeometryElement geometry)
            {
                if (geometry == null) yield break;
                foreach (GeometryObject item in geometry)
                {
                    if (item is Solid solid && solid.Volume > 1e-9) yield return solid;
                    if (item is GeometryInstance instance)
                        foreach (Solid nested in ReadSolids(instance.GetInstanceGeometry())) yield return nested;
                }
            }
            foreach (FamilyInstance beam in beams)
            {
                Frame frame = GetFrame(beam, doc);
                var solids = ReadSolids(beam.get_Geometry(new Autodesk.Revit.DB.Options {
                    DetailLevel = ViewDetailLevel.Fine })).ToList();
                var edgeSegments = new List<Tuple<XYZ, XYZ>>();
                var boundaries = new List<double> { -frame.HalfLength, frame.HalfLength };
                foreach (Solid solid in solids)
                    foreach (Edge edge in solid.Edges)
                    {
                        var points = edge.Tessellate();
                        for (int index = 0; index < points.Count; index++)
                        {
                            double station = (points[index] - frame.Origin).DotProduct(frame.Axis);
                            if (station > -frame.HalfLength && station < frame.HalfLength) boundaries.Add(station);
                            if (index > 0) edgeSegments.Add(Tuple.Create(points[index - 1], points[index]));
                        }
                    }
                double tolerance = UnitUtils.ConvertToInternalUnits(1, UnitTypeId.Millimeters);
                var nodes = new List<double>();
                foreach (double boundary in boundaries.OrderBy(value => value))
                    if (nodes.Count == 0 || boundary - nodes[nodes.Count - 1] > tolerance)
                        nodes.Add(boundary);
                var sections = new List<string>();
                var dimensions = new List<string>();
                for (int interval = 0; interval + 1 < nodes.Count; interval++)
                {
                    double station = (nodes[interval] + nodes[interval + 1]) / 2;
                    var intersections = new List<XYZ>();
                    foreach (var segment in edgeSegments)
                    {
                        double a = (segment.Item1 - frame.Origin).DotProduct(frame.Axis);
                        double b = (segment.Item2 - frame.Origin).DotProduct(frame.Axis);
                        if (Math.Abs(b - a) < 1e-9 || station < Math.Min(a, b) || station > Math.Max(a, b)) continue;
                        intersections.Add(segment.Item1 + (segment.Item2 - segment.Item1) * ((station - a) / (b - a)));
                    }
                    if (intersections.Count < 3) continue;
                    double width = UnitUtils.ConvertFromInternalUnits(
                        intersections.Max(point => point.DotProduct(frame.Width)) - intersections.Min(point => point.DotProduct(frame.Width)), UnitTypeId.Millimeters);
                    double height = UnitUtils.ConvertFromInternalUnits(
                        intersections.Max(point => point.DotProduct(frame.Up)) - intersections.Min(point => point.DotProduct(frame.Up)), UnitTypeId.Millimeters);
                    if (width > 1 && height > 1)
                    {
                        string size = Math.Round(width) + " × " + Math.Round(height);
                        dimensions.Add(size);
                        double startMm = UnitUtils.ConvertFromInternalUnits(nodes[interval] + frame.HalfLength, UnitTypeId.Millimeters);
                        double endMm = UnitUtils.ConvertFromInternalUnits(nodes[interval + 1] + frame.HalfLength, UnitTypeId.Millimeters);
                        if (previewSections != null && beam.Id == beams[0].Id)
                        {
                            double topMm = UnitUtils.ConvertFromInternalUnits(
                                intersections.Max(point => (point - frame.Origin).DotProduct(frame.Up)), UnitTypeId.Millimeters);
                            double bottomMm = UnitUtils.ConvertFromInternalUnits(
                                intersections.Min(point => (point - frame.Origin).DotProduct(frame.Up)), UnitTypeId.Millimeters);
                            var previous = previewSections.LastOrDefault();
                            if (previous != null && Math.Abs(previous.EndMm - startMm) <= 1 &&
                                Math.Abs(previous.WidthMm - width) <= 1 && Math.Abs(previous.HeightMm - height) <= 1 &&
                                Math.Abs(previous.TopElevationMm - topMm) <= 1 &&
                                Math.Abs(previous.BottomElevationMm - bottomMm) <= 1)
                                previous.EndMm = endMm;
                            else
                                previewSections.Add(new BeamPreviewSection {
                                    StartMm = startMm, EndMm = endMm, WidthMm = width, HeightMm = height,
                                    TopElevationMm = topMm, BottomElevationMm = bottomMm,
                                    Label = "Đoạn " + (previewSections.Count + 1) + " · " + size + " mm"
                                });
                        }
                        sections.Add(startMm.ToString("0") + "–" + endMm.ToString("0") + " mm: " + size);
                    }
                }
                var uniqueSections = dimensions.Distinct().ToList();
                descriptions.Add("Dầm " + beam.Id.Value + " · " +
                    (uniqueSections.Count > 1 ? "thay đổi tiết diện " : "tiết diện ") +
                    (uniqueSections.Count > 0 ? string.Join(" | ", sections) + " mm" : "chưa đo được"));
            }
            return string.Join(" | ", descriptions);
        }

        internal static string ApplySettingsToBeams(Document doc, IList<FamilyInstance> beams,
            Func<FamilyInstance, Options> settingsForBeam)
        {
            if (doc == null || beams == null || settingsForBeam == null) throw new ArgumentNullException();
            int completed = 0, mainBars = 0, ties = 0, replacedBars = 0;
            var skipped = new List<string>();
            using (Transaction tx = new Transaction(doc, "KStruct - Cốt thép dầm từ bảng Excel"))
            {
                tx.Start();
                foreach (FamilyInstance beam in beams.Distinct())
                {
                    using (SubTransaction sub = new SubTransaction(doc))
                    {
                        sub.Start();
                        try
                        {
                            if (!IsStructuralBeam(beam)) throw new InvalidOperationException("Cấu kiện không thuộc Structural Framing.");
                            Options options = settingsForBeam(beam);
                            if (options == null) throw new InvalidOperationException("Không có dòng cấu hình khớp Mark/ElementId của dầm.");
                            FillMissingShapesFromSavedSettings(doc, options);
                            BeamRebarShapeSelectionWindow.AutoAssign(doc, options);
                            ValidateRequiredShapes(options);
                            Frame frame = GetFrame(beam, doc);
                            List<ElementId> previousManagedBars = FindManagedBeamBars(doc, beam.Id);
                            if (previousManagedBars.Count > 0) DeleteManagedBarsSafely(doc, previousManagedBars);
                            List<BeamPreviewSupport> originalSupports = options.PreviewSupports;
                            double originalPreviewLength = options.PreviewBeamLengthMm;
                            List<DetailedBarSpec> originalDetailedBars = options.DetailedBars;
                            double beamLengthMm = UnitUtils.ConvertFromInternalUnits(2 * frame.HalfLength, UnitTypeId.Millimeters);
                            options.PreviewSupports = FindBeamPreviewSupports(doc, beam, frame, new[] { beam.Id });
                            options.PreviewBeamLengthMm = beamLengthMm;
                            if (originalDetailedBars != null && originalDetailedBars.Count > 0 &&
                                originalDetailedBars.Any(spec => spec.EndMm > beamLengthMm + 1.0))
                            {
                                options.DetailedBars = new List<DetailedBarSpec>();
                            }
                            int tieCount;
                            try { tieCount = CreateBeamRebar(doc, beam, frame, options); }
                            finally
                            {
                                options.PreviewSupports = originalSupports;
                                options.PreviewBeamLengthMm = originalPreviewLength;
                                options.DetailedBars = originalDetailedBars;
                            }
                            if (tieCount <= 0) throw new InvalidOperationException("Không tạo được bộ thép mới; bộ KStruct cũ được giữ nguyên.");
                            if (sub.Commit() != TransactionStatus.Committed)
                                throw new InvalidOperationException("Revit không chấp nhận cốt thép dầm.");
                            completed++;
                            replacedBars += previousManagedBars.Count;
                            mainBars += options.TopCount + options.BottomCount + options.TopLayer2Count + options.BottomLayer2Count + options.TopLayer3Count + options.BottomLayer3Count + options.SideBarCount * 2;
                            ties += tieCount;
                        }
                        catch (Exception ex)
                        {
                            if (sub.GetStatus() == TransactionStatus.Started) sub.RollBack();
                            skipped.Add("Dầm " + beam.Id.Value + ": " + ex.Message);
                        }
                    }
                }
                if (completed == 0)
                {
                    tx.RollBack();
                    throw new InvalidOperationException("Không tạo được cốt thép cho dầm nào.\n" + string.Join("\n", skipped.Take(8)));
                }
                if (tx.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Revit không chấp nhận cốt thép mới.");
            }
            string report = "Đã gia cường " + completed + "/" + beams.Count + " dầm. Thép dọc: " + mainBars + " thanh; đai: " + ties + " cái.";
            if (replacedBars > 0) report += " Đã thay " + replacedBars + " thanh KStruct cũ sau khi tạo bộ mới thành công.";
            if (skipped.Count > 0) report += "\nBỏ qua " + skipped.Count + " dầm:\n" + string.Join("\n", skipped.Take(8));
            return report;
        }

        private static List<ElementId> FindManagedBeamBars(Document doc, ElementId beamId)
        {
            return BeamRebarLifecycleStore.FindManagedBars(doc, beamId, "KSTR_BEAM_");
        }

        private static Frame GetFrame(FamilyInstance beam, Document doc)
        {
            LocationCurve location = beam.Location as LocationCurve;
            Line axisLine = location == null ? null : location.Curve as Line;
            BoundingBoxXYZ box = beam.get_BoundingBox(null);
            if (axisLine == null || box == null) throw new InvalidOperationException("Chỉ hỗ trợ dầm thẳng có bounding box.");
            XYZ axis = axisLine.Direction.Normalize();
            XYZ up = XYZ.BasisZ - axis * axis.DotProduct(XYZ.BasisZ);
            if (up.GetLength() < 1e-6) throw new InvalidOperationException("Trục dầm gần thẳng đứng; không xác định được tiết diện.");
            up = up.Normalize();
            XYZ width = up.CrossProduct(axis).Normalize();
            XYZ origin = axisLine.Evaluate(0.5, true);
            var points = new List<XYZ>();
            GeometryElement geometry = beam.get_Geometry(new Autodesk.Revit.DB.Options
            {
                ComputeReferences = false,
                // Hidden family solids (void helpers, alternate visibility states)
                // must not enlarge the physical host envelope used for rebar.
                IncludeNonVisibleObjects = false,
                DetailLevel = ViewDetailLevel.Fine
            });
            if (geometry != null) CollectBeamGeometryPoints(geometry, Transform.Identity, points);
            // A bounding box can include symbolic / invisible family geometry and
            // must never authorize structural rebar placement when no real solid exists.
            // Fail closed and keep old bars rather than guessing the concrete envelope.
            if (points.Count == 0)
                throw new InvalidOperationException("Dầm không có Solid hợp lệ để xác định tiết diện. Kiểm tra Geometry/Family trước khi tạo thép (không dùng BoundingBox thay thế).");
            double minW = points.Min(p => (p - origin).DotProduct(width));
            double maxW = points.Max(p => (p - origin).DotProduct(width));
            double minH = points.Min(p => (p - origin).DotProduct(up));
            double maxH = points.Max(p => (p - origin).DotProduct(up));
            // When a beam is joined with a floor slab, Revit cuts the slab thickness off the top of the
            // beam's visible Solid. Restore the real structural height from the symbol/bounding box so
            // stirrups and top main bars span the full beam depth instead of stopping below the slab.
            double solidH = maxH - minH;
            double boxH = Math.Abs(box.Max.Z - box.Min.Z);
            if (boxH > solidH + doc.Application.ShortCurveTolerance)
            {
                double symH = 0;
                if (beam.Symbol != null)
                {
                    foreach (string pName in new[] { "h", "H", "Height", "Depth", "Chiều cao" })
                    {
                        Parameter hp = beam.Symbol.LookupParameter(pName);
                        if (hp != null && hp.HasValue && hp.StorageType == StorageType.Double && hp.AsDouble() > symH)
                            symH = hp.AsDouble();
                    }
                }
                double targetH = symH > 0 ? Math.Min(symH, boxH) : boxH;
                if (targetH > solidH + doc.Application.ShortCurveTolerance)
                    maxH = minH + targetH;
            }
            double minAxis = points.Min(p => (p - origin).DotProduct(axis));
            double maxAxis = points.Max(p => (p - origin).DotProduct(axis));
            // When a joined floor slab takes join priority, Revit subtracts the slab thickness
            // from the top of the beam solid while the structural bottom remains at -h.
            // Restore the full structural beam depth so top bars and ties are not placed 100 mm low.
            Parameter heightParam = beam.Symbol?.LookupParameter("h") ?? beam.Symbol?.LookupParameter("Height");
            double symbolHeight = heightParam != null && heightParam.StorageType == StorageType.Double
                ? heightParam.AsDouble() : 0;
            double joinTol = UnitUtils.ConvertToInternalUnits(1, UnitTypeId.Millimeters);
            if (symbolHeight > doc.Application.ShortCurveTolerance &&
                maxH - minH < symbolHeight - joinTol &&
                maxH < -joinTol &&
                Math.Abs(minH + symbolHeight) <= joinTol &&
                JoinGeometryUtils.GetJoinedElements(doc, beam).Any(id =>
                {
                    Element joined = doc.GetElement(id);
                    return joined?.Category != null && joined.Category.Id.Value == (long)BuiltInCategory.OST_Floors;
                }))
            {
                maxH = Math.Max(maxH, minH + symbolHeight);
            }
            // When a beam is joined with footings, columns, or intersecting girders, Revit trims the
            // beam's visible Solid at the support faces. Expand the axis envelope to the structural
            // LocationCurve so longitudinal bars extend into the intersecting beam body / footing / column base.
            double lineHalfLength = axisLine.Length / 2.0;
            minAxis = Math.Min(minAxis, -lineHalfLength);
            maxAxis = Math.Max(maxAxis, lineHalfLength);
            if (maxAxis - minAxis < doc.Application.ShortCurveTolerance)
                throw new InvalidOperationException("Không xác định được chiều dài hình học thực của dầm.");
            origin += axis * ((minAxis + maxAxis) / 2.0);
            double halfLength = (maxAxis - minAxis) / 2.0;
            if (maxW - minW < doc.Application.ShortCurveTolerance || maxH - minH < doc.Application.ShortCurveTolerance)
                throw new InvalidOperationException("Không xác định được kích thước tiết diện dầm.");
            return new Frame
            {
                Origin = origin, Axis = axis, Width = width, Up = up, HalfLength = halfLength,
                WidthCenter = (minW + maxW) / 2.0, HeightCenter = (minH + maxH) / 2.0,
                HalfWidth = (maxW - minW) / 2.0, HalfHeight = (maxH - minH) / 2.0
            };
        }

        private static List<BeamPreviewSupport> FindBeamPreviewSupports(Document doc, FamilyInstance beam, Frame frame,
            IList<ElementId> selectedBeamIds, IList<ElementId> explicitSecondaryBeamIds = null)
        {
            var supports = new List<BeamPreviewSupport>();
            var selected = new HashSet<ElementId>(selectedBeamIds ?? new List<ElementId>());
            var explicitSecondary = explicitSecondaryBeamIds == null || explicitSecondaryBeamIds.Count == 0 ? null : new HashSet<ElementId>(explicitSecondaryBeamIds);
            double mainMinWidth = frame.WidthCenter - frame.HalfWidth;
            double mainMaxWidth = frame.WidthCenter + frame.HalfWidth;
            double mainMinHeight = frame.HeightCenter - frame.HalfHeight;
            double mainMaxHeight = frame.HeightCenter + frame.HalfHeight;
            double tol = UnitUtils.ConvertToInternalUnits(30, UnitTypeId.Millimeters);
            double totalLengthMm = defaultsLengthMm(frame);

            ElementFilter spatialFilter = null;
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            bool hasSpatialBox = false;
            IEnumerable<ElementId> spatialBeamIds = selected.Count > 0 ? (IEnumerable<ElementId>)selected : new[] { beam.Id };
            foreach (ElementId bid in spatialBeamIds)
            {
                BoundingBoxXYZ bb = doc.GetElement(bid)?.get_BoundingBox(null);
                if (bb == null) continue;
                hasSpatialBox = true;
                minX = Math.Min(minX, bb.Min.X); minY = Math.Min(minY, bb.Min.Y); minZ = Math.Min(minZ, bb.Min.Z);
                maxX = Math.Max(maxX, bb.Max.X); maxY = Math.Max(maxY, bb.Max.Y); maxZ = Math.Max(maxZ, bb.Max.Z);
            }
            if (hasSpatialBox)
            {
                double expand = UnitUtils.ConvertToInternalUnits(100, UnitTypeId.Millimeters);
                spatialFilter = new BoundingBoxIntersectsFilter(new Outline(
                    new XYZ(minX - expand, minY - expand, minZ - expand),
                    new XYZ(maxX + expand, maxY + expand, maxZ + expand)));
            }

            FilteredElementCollector familyCollector = new FilteredElementCollector(doc)
                .OfClass(typeof(FamilyInstance)).WhereElementIsNotElementType();
            if (spatialFilter != null) familyCollector = familyCollector.WherePasses(spatialFilter);

            foreach (FamilyInstance candidate in familyCollector.Cast<FamilyInstance>())
            {
                if (candidate.Id == beam.Id || selected.Contains(candidate.Id) || candidate.Category == null) continue;
                long categoryId = candidate.Category.Id.Value;
                bool isColumn = categoryId == (long)BuiltInCategory.OST_StructuralColumns || categoryId == (long)BuiltInCategory.OST_Columns;
                bool isBeam = categoryId == (long)BuiltInCategory.OST_StructuralFraming;
                bool isFooting = categoryId == (long)BuiltInCategory.OST_StructuralFoundation &&
                    candidate.SuperComponent == null;
                if (!isColumn && !isBeam && !isFooting) continue;
                bool isExplicitSecondary = isBeam && explicitSecondary != null && explicitSecondary.Contains(candidate.Id);
                if (isBeam && explicitSecondary != null && !isExplicitSecondary) continue;
                double matchTol = isExplicitSecondary
                    ? UnitUtils.ConvertToInternalUnits(150, UnitTypeId.Millimeters)
                    : tol;
                if (!TryProjectBounds(candidate, frame, out BeamLocalBounds bounds)) continue;

                if (bounds.MaxWidth < mainMinWidth - matchTol || bounds.MinWidth > mainMaxWidth + matchTol ||
                    bounds.MaxHeight < mainMinHeight - matchTol || bounds.MinHeight > mainMaxHeight + matchTol ||
                    bounds.MaxAxis < -frame.HalfLength - matchTol || bounds.MinAxis > frame.HalfLength + matchTol) continue;

                if (isBeam)
                {
                    LocationCurve curve = candidate.Location as LocationCurve;
                    Line axis = curve?.Curve as Line;
                    if (axis == null) continue;
                    double parallel = Math.Abs(axis.Direction.Normalize().DotProduct(frame.Axis));
                    // A secondary beam is a crossing member, not a collinear
                    // continuation of the selected beam at an end node.
                    if (parallel >= 0.985) continue;
                }

                // A rotated framing bounding box can overlap many unrelated spans.
                // Sample actual concrete across the beam, including T-junctions at either side.
                {
                    var solids = JointSolids(candidate).ToList();
                    double z = (Math.Max(mainMinHeight, bounds.MinHeight) + Math.Min(mainMaxHeight, bounds.MaxHeight)) / 2;
                    double epsilon = 1.0 / 304.8;
                    if (isFooting && Math.Min(mainMaxHeight, bounds.MaxHeight) -
                        Math.Max(mainMinHeight, bounds.MinHeight) < epsilon) continue;
                    z = Math.Max(bounds.MinHeight + epsilon, Math.Min(bounds.MaxHeight - epsilon, z));
                    // Joined beams can cut the whole column at beam elevation. Read its
                    // footprint immediately below/above, never use that projection for bar reach.
                    var elevations = isColumn
                        ? new[] { z, mainMinHeight - epsilon, mainMaxHeight + epsilon }
                        : new[] { z };
                    var probes = new[] { mainMinWidth - epsilon, frame.WidthCenter, mainMaxWidth + epsilon,
                        mainMinWidth + epsilon, mainMaxWidth - epsilon };
                    var hits = elevations.Where(level => level >= bounds.MinHeight && level <= bounds.MaxHeight)
                        .SelectMany(level => probes.SelectMany(w =>
                            JointIntervals(solids, frame, w, level, bounds.MinAxis, bounds.MaxAxis)))
                        .Where(hit => hit.Item2 >= -frame.HalfLength - epsilon && hit.Item1 <= frame.HalfLength + epsilon)
                        .ToList();
                    if (hits.Count == 0) continue;
                    bounds.MinAxis = hits.Min(hit => hit.Item1);
                    bounds.MaxAxis = hits.Max(hit => hit.Item2);
                }
                double startMm = UnitUtils.ConvertFromInternalUnits(Math.Max(-frame.HalfLength, bounds.MinAxis) + frame.HalfLength, UnitTypeId.Millimeters);
                double endMm = UnitUtils.ConvertFromInternalUnits(Math.Min(frame.HalfLength, bounds.MaxAxis) + frame.HalfLength, UnitTypeId.Millimeters);
                if (isBeam && endMm - startMm < 30)
                {
                    double center = (startMm + endMm) * 0.5;
                    startMm = Math.Max(0, center - 50); endMm = Math.Min(totalLengthMm, center + 50);
                }
                startMm = Math.Max(0, Math.Min(totalLengthMm, startMm));
                endMm = Math.Max(startMm, Math.Min(totalLengthMm, endMm));
                double candidateHeight = Math.Max(0, bounds.MaxHeight - bounds.MinHeight);
                double candidateWidthMm = UnitUtils.ConvertFromInternalUnits(Math.Max(0, bounds.MaxAxis - bounds.MinAxis), UnitTypeId.Millimeters);
                double candidateHeightMm = UnitUtils.ConvertFromInternalUnits(candidateHeight, UnitTypeId.Millimeters);
                double candidateBottomMm = UnitUtils.ConvertFromInternalUnits(bounds.MinHeight, UnitTypeId.Millimeters);
                double hostWidthMm = UnitUtils.ConvertFromInternalUnits(Math.Max(0, mainMaxWidth - mainMinWidth), UnitTypeId.Millimeters);
                double hostHeightMm = UnitUtils.ConvertFromInternalUnits(Math.Max(0, mainMaxHeight - mainMinHeight), UnitTypeId.Millimeters);
                double hostBottomMm = UnitUtils.ConvertFromInternalUnits(mainMinHeight, UnitTypeId.Millimeters);
                string kind;
                string label;
                if (isFooting)
                {
                    kind = "Móng giao";
                    label = "Móng · " + candidate.Name + " · " + candidate.Id.Value;
                }
                else if (isColumn)
                {
                    kind = "Cột giao";
                    label = candidate.Name + " · " + candidate.Id.Value;
                }
                else
                {
                    kind = BeamRebarMath.ClassifyCrossingBeam(
                        isExplicitSecondary,
                        hostWidthMm, hostHeightMm, hostBottomMm,
                        candidateWidthMm, candidateHeightMm, candidateBottomMm,
                        beam.Name, candidate.Name);
                    label = (kind == "Dầm chính gối" ? "Dầm chính · " : "Dầm phụ · ") + candidate.Name + " · " + candidate.Id.Value;
                }
                supports.Add(new BeamPreviewSupport
                {
                    ElementId = candidate.Id.Value, StartMm = startMm, EndMm = endMm,
                    WidthMm = candidateWidthMm,
                    HeightMm = candidateHeightMm,
                    Kind = kind, Label = label
                });
            }

            FilteredElementCollector wallCollector = new FilteredElementCollector(doc)
                .OfClass(typeof(Wall)).WhereElementIsNotElementType();
            if (spatialFilter != null) wallCollector = wallCollector.WherePasses(spatialFilter);
            foreach (Wall wall in wallCollector.Cast<Wall>())
            {
                if (wall.Id == beam.Id || selected.Contains(wall.Id)) continue;
                // Ignore non-structural architectural/brick walls (e.g. WA_B100/WA_B150/WA_B200).
                // Only real structural/bearing walls can act as beam supports.
                Parameter structuralParam = wall.get_Parameter(BuiltInParameter.WALL_STRUCTURAL_SIGNIFICANT);
                if (structuralParam == null || structuralParam.AsInteger() != 1 ||
                    wall.StructuralUsage == StructuralWallUsage.NonBearing) continue;
                if (!TryProjectBounds(wall, frame, out BeamLocalBounds bounds)) continue;
                if (bounds.MaxWidth < mainMinWidth - tol || bounds.MinWidth > mainMaxWidth + tol ||
                    bounds.MaxHeight < mainMinHeight - tol || bounds.MinHeight > mainMaxHeight + tol ||
                    bounds.MaxAxis < -frame.HalfLength - tol || bounds.MinAxis > frame.HalfLength + tol) continue;

                double startMm = UnitUtils.ConvertFromInternalUnits(Math.Max(-frame.HalfLength, bounds.MinAxis) + frame.HalfLength, UnitTypeId.Millimeters);
                double endMm = UnitUtils.ConvertFromInternalUnits(Math.Min(frame.HalfLength, bounds.MaxAxis) + frame.HalfLength, UnitTypeId.Millimeters);
                if (endMm - startMm < 30)
                {
                    double center = (startMm + endMm) * 0.5;
                    startMm = Math.Max(0, center - 50); endMm = Math.Min(totalLengthMm, center + 50);
                }
                supports.Add(new BeamPreviewSupport
                {
                    ElementId = wall.Id.Value, StartMm = startMm, EndMm = endMm,
                    WidthMm = UnitUtils.ConvertFromInternalUnits(Math.Max(0, bounds.MaxAxis - bounds.MinAxis), UnitTypeId.Millimeters),
                    HeightMm = UnitUtils.ConvertFromInternalUnits(Math.Max(0, bounds.MaxHeight - bounds.MinHeight), UnitTypeId.Millimeters),
                    Kind = "Vách giao", Label = "Vách · " + wall.Name + " · " + wall.Id.Value
                });
            }

            // Keep crossing members visible even when their station coincides with a column.
            foreach (BeamPreviewSupport support in supports)
                support.AxisLabel = FindNearestGridName(doc, frame, (support.StartMm + support.EndMm) * 0.5);
            return supports.OrderBy(s => s.StartMm).ToList();
        }

        private static IEnumerable<Solid> JointSolids(Element element)
        {
            IEnumerable<Solid> Read(GeometryElement geometry)
            {
                if (geometry == null) yield break;
                foreach (GeometryObject item in geometry)
                {
                    if (item is Solid solid && solid.Volume > 0) yield return solid;
                    if (item is GeometryInstance instance)
                        foreach (Solid nested in Read(instance.GetInstanceGeometry())) yield return nested;
                }
            }
            return Read(element.get_Geometry(new Autodesk.Revit.DB.Options()));
        }

        private static IEnumerable<Tuple<double, double>> JointIntervals(IEnumerable<Solid> solids,
            Frame frame, double width, double height, double min, double max)
        {
            using (var line = Line.CreateBound(Point(frame, width, height, min - 1), Point(frame, width, height, max + 1)))
            using (var settings = new SolidCurveIntersectionOptions())
            foreach (Solid solid in solids)
            using (var hit = solid.IntersectWithCurve(line, settings))
            {
                for (int i = 0; i < hit.SegmentCount; i++)
                using (var segment = hit.GetCurveSegment(i))
                {
                    double a = (segment.GetEndPoint(0) - frame.Origin).DotProduct(frame.Axis);
                    double b = (segment.GetEndPoint(1) - frame.Origin).DotProduct(frame.Axis);
                    yield return Tuple.Create(Math.Min(a, b), Math.Max(a, b));
                }
            }
        }

        private static double JointReach(Frame frame, IList<BeamPreviewSupport> supports,
            Document doc, double w, double h, double inset, double radius, int sign,
            Dictionary<long, List<Solid>> solidCache)
        {
            double reach = -inset;
            foreach (var support in supports)
            {
                var host = doc.GetElement(new ElementId(support.ElementId)) as FamilyInstance;
                if (host == null || (host.StructuralMaterialType != StructuralMaterialType.Concrete &&
                    !(support.Kind == "Móng giao" && host.StructuralMaterialType == StructuralMaterialType.Other)) ||
                    !TryProjectBounds(host, frame, out var box)) continue;
                double clearance = inset;
                double edge = radius;
                using (var data = RebarHostData.GetRebarHostData(host))
                {
                    if (data == null || !data.IsValidHost()) continue;
                    foreach (var face in data.GetExposedFaces())
                    {
                        var cover = data.GetCoverType(face);
                        if (cover == null || !(cover.CoverDistance > 0))
                            throw new InvalidOperationException("Không đọc được lớp bảo vệ nút " + host.Id);
                        edge = Math.Max(edge, cover.CoverDistance + radius);
                        clearance = Math.Max(clearance, edge);
                    }
                }
                if (!solidCache.TryGetValue(support.ElementId, out var solids))
                    solidCache[support.ElementId] = solids = JointSolids(host).ToList();
                // A centerline alone would accept a bar grazing the side of an offset column.
                double Available(double width, double height) =>
                    JointIntervals(solids, frame, width, height, box.MinAxis, box.MaxAxis)
                        .Select(range => BeamRebarMath.JointReach(range.Item1, range.Item2,
                            frame.HalfLength, sign, clearance, inset)).DefaultIfEmpty(-inset).Max();
                double available = Available(w, h);
                if (available <= reach) continue;
                available = Math.Min(available, Math.Min(Available(w - edge, h), Available(w + edge, h)));
                available = Math.Min(available, Math.Min(Available(w, h - edge), Available(w, h + edge)));
                reach = Math.Max(reach, available);
            }
            return reach;
        }

        private static bool IsPrimarySupport(BeamPreviewSupport support)
        {
            return support != null &&
                (support.Kind == "Móng giao" || support.Kind == "Cột giao" || support.Kind == "Vách giao");
        }

        private static string FindNearestGridName(Document doc, Frame frame, double axisMm)
        {
            double halfLengthMm = UnitUtils.ConvertFromInternalUnits(frame.HalfLength, UnitTypeId.Millimeters);
            double axisOffset = UnitUtils.ConvertToInternalUnits(axisMm - halfLengthMm, UnitTypeId.Millimeters);
            XYZ target = frame.Origin + frame.Axis * axisOffset;
            // Grid labels can be offset from the column centerline by the
            // column half-width or by modelling tolerance.
            double maxDistance = UnitUtils.ConvertToInternalUnits(500, UnitTypeId.Millimeters);
            Autodesk.Revit.DB.Grid nearest = null;
            double nearestDistance = double.PositiveInfinity;
            foreach (Autodesk.Revit.DB.Grid grid in new FilteredElementCollector(doc).OfClass(typeof(Autodesk.Revit.DB.Grid)).WhereElementIsNotElementType().Cast<Autodesk.Revit.DB.Grid>())
            {
                Curve curve = grid.Curve;
                if (curve == null) continue;
                XYZ tangent;
                try { tangent = curve.ComputeDerivatives(0.5, true).BasisX.Normalize(); }
                catch { continue; }
                if (Math.Abs(tangent.DotProduct(frame.Axis)) > 0.35) continue;
                IntersectionResult projection = curve.Project(target);
                if (projection == null) continue;
                XYZ planarDelta = projection.XYZPoint - target;
                double distance = Math.Sqrt(planarDelta.X * planarDelta.X + planarDelta.Y * planarDelta.Y);
                if (distance <= maxDistance && distance < nearestDistance)
                {
                    nearest = grid;
                    nearestDistance = distance;
                }
            }
            return nearest?.Name;
        }

        private static double defaultsLengthMm(Frame frame) => UnitUtils.ConvertFromInternalUnits(frame.HalfLength * 2.0, UnitTypeId.Millimeters);

        private static bool TryProjectBounds(Element element, Frame frame, out BeamLocalBounds bounds)
        {
            bounds = null;
            BoundingBoxXYZ box = element.get_BoundingBox(null);
            if (box == null) return false;
            Transform transform = box.Transform ?? Transform.Identity;
            var projected = new BeamLocalBounds();
            for (int x = 0; x < 2; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 2; z++)
            {
                XYZ point = transform.OfPoint(new XYZ(x == 0 ? box.Min.X : box.Max.X,
                    y == 0 ? box.Min.Y : box.Max.Y, z == 0 ? box.Min.Z : box.Max.Z));
                XYZ delta = point - frame.Origin;
                double along = delta.DotProduct(frame.Axis), across = delta.DotProduct(frame.Width), vertical = delta.DotProduct(frame.Up);
                projected.MinAxis = Math.Min(projected.MinAxis, along); projected.MaxAxis = Math.Max(projected.MaxAxis, along);
                projected.MinWidth = Math.Min(projected.MinWidth, across); projected.MaxWidth = Math.Max(projected.MaxWidth, across);
                projected.MinHeight = Math.Min(projected.MinHeight, vertical); projected.MaxHeight = Math.Max(projected.MaxHeight, vertical);
            }
            bounds = projected;
            return true;
        }

        private static void CollectBeamGeometryPoints(GeometryElement geometry, Transform transform, List<XYZ> points)
        {
            foreach (GeometryObject obj in geometry)
            {
                GeometryInstance instance = obj as GeometryInstance;
                if (instance != null)
                {
                    CollectBeamGeometryPoints(instance.GetSymbolGeometry(), transform.Multiply(instance.Transform), points);
                    continue;
                }
                Solid solid = obj as Solid;
                // Skip zero-volume helper/symbolic solids; these must not define
                // the host's reinforcement envelope.
                if (solid == null || solid.Faces.IsEmpty || solid.Volume <= 1e-9) continue;
                foreach (Face face in solid.Faces)
                {
                    Mesh mesh = face.Triangulate();
                    if (mesh == null) continue;
                    foreach (XYZ vertex in mesh.Vertices) points.Add(transform.OfPoint(vertex));
                }
            }
        }

        private static List<DetailedBarSpec> RemoveExactDuplicateDetailedBars(IEnumerable<DetailedBarSpec> source)
        {
            return (source ?? Enumerable.Empty<DetailedBarSpec>())
                .Where(bar => bar != null)
                .GroupBy(bar => new
                {
                    bar.Key,
                    TypeId = bar.Type == null ? 0L : bar.Type.Id.Value,
                    bar.Count,
                    bar.BarIndex,
                    bar.BarGroupCount,
                    bar.StartMm,
                    bar.EndMm,
                    bar.SectionPosition,
                    bar.LeftHookMm,
                    bar.RightHookMm,
                    bar.HookDownMm,
                    StartHookId = bar.StartHook == null ? 0L : bar.StartHook.Id.Value,
                    EndHookId = bar.EndHook == null ? 0L : bar.EndHook.Id.Value,
                    bar.StartPointIndex,
                    bar.EndPointIndex,
                    bar.LeftRatio,
                    bar.RightRatio
                })
                .Select(group => group.First())
                .ToList();
        }
        internal static RebarBarType TerminalBarType(Document doc, RebarBarType source)
        {
            double minimum = BeamRebarMath.MinimumHookBendMm(source.BarNominalDiameter * 304.8) / 304.8;
            if (source.StandardHookBendDiameter >= minimum - 1e-9) return source;
            // Do not change ties or other hosts sharing the source type.
            string name = source.Name + " - KStruct 90 D" + (minimum * 304.8).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            var result = new FilteredElementCollector(doc).OfClass(typeof(RebarBarType))
                .Cast<RebarBarType>().FirstOrDefault(x => x.Name == name);
            if (result == null)
            {
                result = (RebarBarType)source.Duplicate(name);
                result.StandardHookBendDiameter = minimum;
            }
            if (Math.Abs(result.BarNominalDiameter - source.BarNominalDiameter) > 1e-9 ||
                result.StandardHookBendDiameter < minimum - 1e-9)
                throw new InvalidOperationException("Loại thép neo không đúng đường kính thanh/gối uốn: " + name);
            return result;
        }

        internal static RebarHookType TerminalHook(Document doc, RebarBarType type, RebarHookType preferred,
            double clearCenters = 0)
        {
            bool Valid(RebarHookType hook) => hook != null && hook.Style == RebarStyle.Standard &&
                BeamRebarMath.IsRightAngle(hook.HookAngle) && type.GetHookPermission(hook.Id);
            bool Fits(RebarHookType hook)
            {
                if (clearCenters <= 0) return true;
                double projection = type.GetHookLength(hook.Id) - type.BarModelDiameter / 2;
                return projection > 0 && projection + type.BarModelDiameter < clearCenters;
            }
            if (Valid(preferred) && Fits(preferred)) return preferred;
            var candidates = new FilteredElementCollector(doc).OfClass(typeof(RebarHookType)).Cast<RebarHookType>()
                .Where(Valid).OrderByDescending(h => type.GetHookLength(h.Id)).ThenBy(h => h.Id.Value).ToList();
            return candidates.FirstOrDefault(Fits) ?? candidates.FirstOrDefault()
                ?? throw new InvalidOperationException("Thiếu móc Standard 90° tương thích với " + type.Name);
        }

        internal static double TerminalStagger(RebarBarType type, RebarHookType hook, double clearCenters)
        {
            double projection = type.GetHookLength(hook.Id) - type.BarModelDiameter / 2;
            if (projection <= 0 || projection + type.BarModelDiameter >= clearCenters)
                throw new InvalidOperationException("Móc 90° không vừa chiều cao dầm. Kiểm tra tiết diện và chiều dài móc.");
            // Offset opposing legs on shallow beams instead of shortening the hook.
            return BeamRebarMath.HookStaggerMm(projection * 304.8, type.BarModelDiameter * 304.8,
                clearCenters * 304.8) / 304.8;
        }

        // Test the actual distributed positions, not only the first curve of a Rebar Set.
        private static double AvoidAdjacentHooks(Document doc, FamilyInstance beam, Frame f,
            double station, int sign, double h, bool top, RebarBarType type, RebarHookType hook,
            double inset, int count, int index)
        {
            double diameter = type.BarModelDiameter;
            double radius = (type.StandardHookBendDiameter + diameter) / 2;
            double projection = type.GetHookLength(hook.Id) - diameter / 2;
            if (projection <= radius) throw new InvalidOperationException("Chân móc 90° quá ngắn.");
            XYZ center = Point(f, f.WidthCenter, h, station);
            double extent = f.HalfWidth + projection + 1;
            XYZ delta = new XYZ(extent, extent, extent);
            var nearby = new List<Tuple<XYZ, XYZ, double>>();
            using (var bounds = new Outline(center - delta, center + delta))
            using (var collector = new FilteredElementCollector(doc))
            foreach (Rebar other in collector.OfClass(typeof(Rebar))
                .WherePasses(new BoundingBoxIntersectsFilter(bounds)).Cast<Rebar>())
            {
                if (other.GetHostId() == beam.Id || !other.IsRebarShapeDriven() ||
                    !(doc.GetElement(other.GetHostId()) is FamilyInstance host) ||
                    host.StructuralType != StructuralType.Beam) continue;
                var otherType = doc.GetElement(other.GetTypeId()) as RebarBarType;
                if (otherType == null) continue;
                for (int end = 0; end < 2; end++)
                {
                    var otherHook = doc.GetElement(other.GetHookTypeId(end)) as RebarHookType;
                    if (otherHook?.Style != RebarStyle.Standard || !BeamRebarMath.IsRightAngle(otherHook.HookAngle)) continue;
                    for (int pos = 0; pos < other.NumberOfBarPositions; pos++)
                    {
                        if (!other.DoesBarExistAtPosition(pos)) continue;
                        var curves = other.GetCenterlineCurves(false, false, false,
                            MultiplanarOption.IncludeOnlyPlanarCurves, pos);
                        if (curves.Count == 0 || !((end == 0 ? curves.First() : curves.Last()) is Line leg) ||
                            Math.Abs(leg.Direction.DotProduct(f.Up)) < .99999) continue;
                        using (var accessor = other.GetShapeDrivenAccessor())
                        {
                            Transform move = accessor.GetBarPositionTransform(pos);
                            nearby.Add(Tuple.Create(move.OfPoint(leg.GetEndPoint(0)),
                                move.OfPoint(leg.GetEndPoint(1)), otherType.BarModelDiameter));
                        }
                    }
                }
            }
            if (nearby.Count == 0) return station;
            double half = f.HalfWidth - inset;
            double direction = top ? -1 : 1;
            for (int step = 0; step <= 50; step++)
            {
                double trial = station - sign * step * 5 / 304.8;
                if (sign * trial <= -f.HalfLength + inset) break;
                bool clear = true;
                for (int lane = 0; lane < (index >= 0 ? 1 : count) && clear; lane++)
                {
                    double w = f.WidthCenter + (count == 1 ? 0 :
                        half * (2.0 * (index >= 0 ? index : lane) / (count - 1) - 1));
                    XYZ root = Point(f, w, h, trial - sign * diameter / 2);
                    foreach (var leg in nearby)
                    {
                        XYZ a = leg.Item1 - root, b = leg.Item2 - root;
                        double za = direction * a.DotProduct(f.Up), zb = direction * b.DotProduct(f.Up);
                        double lateral = a.CrossProduct(f.Up).GetLength();
                        double pitch = (diameter + leg.Item3) / 2 + Math.Max(50 / 304.8, Math.Max(diameter, leg.Item3));
                        if (!BeamRebarMath.HookLegsClear(lateral, radius, projection, za, zb, pitch))
                        {
                            clear = false;
                            break;
                        }
                    }
                }
                if (clear) return trial;
            }
            throw new InvalidOperationException("Không đủ chỗ so le móc giữa hai dầm. Kiểm tra nút " + beam.Id);
        }

        private static int CreateBeamRebar(Document doc, FamilyInstance beam, Frame f, Options options,
            bool createLongitudinal = true, bool createTies = true)
        {
            // Read the real Rebar Cover Type references from the selected Revit host.
            // A single uniform setting cannot safely be smaller than any assigned face cover.
            // Ensure joined floor slabs do not cut the top of the beam solid;
            // otherwise Revit flags top longitudinal bars as outside their host.
            foreach (ElementId joinedId in JoinGeometryUtils.GetJoinedElements(doc, beam))
            {
                Element joined = doc.GetElement(joinedId);
                if (joined?.Category != null && joined.Category.Id.Value == (long)BuiltInCategory.OST_Floors &&
                    JoinGeometryUtils.IsCuttingElementInJoin(doc, joined, beam))
                {
                    JoinGeometryUtils.SwitchJoinOrder(doc, joined, beam);
                }
            }
            var hostCover = SDK_HD.KStruct.Core.V5.V5HostCoverInspector.Inspect(beam);
            // A joined beam may have no exposed top face and no top parameter value.
            // Check every exposed face instead; never infer a missing cover from another role.
            if (beam.get_Parameter(BuiltInParameter.CLEAR_COVER_TOP)?.HasValue == false &&
                hostCover.Warnings.Count == 1 && hostCover.CoverByFaceMm.Count == 2)
            {
                using (var hostData = RebarHostData.GetRebarHostData(beam))
                {
                    var faces = hostData?.GetExposedFaces();
                    if (faces != null && faces.Count > 0)
                    {
                        int faceIndex = 0;
                        foreach (var face in faces)
                        {
                            var type = hostData.GetCoverType(face);
                            double mm = type == null ? double.NaN : type.CoverDistance * 304.8;
                            if (!(mm > 0 && mm <= 500))
                                throw new InvalidOperationException("Invalid exposed face cover: " + beam.Id);
                            hostCover.CoverByFaceMm["face " + ++faceIndex] = mm;
                        }
                        hostCover.Warnings.Clear();
                    }
                }
            }
            if (hostCover.CoverByFaceMm.Count == 0 || hostCover.Warnings.Count > 0)
                throw new InvalidOperationException("Không xác minh được Rebar Cover Type của dầm " +
                    beam.Id.Value + ": " + string.Join("; ", hostCover.Warnings) +
                    ". Kiểm tra Cover Other/Top/Bottom trong Revit trước khi tạo thép.");
            if (double.IsNaN(options.CoverMm) || double.IsInfinity(options.CoverMm) || options.CoverMm <= 0)
                throw new InvalidOperationException("Lớp bảo vệ nhập liệu không hợp lệ.");
            foreach (var faceCover in hostCover.CoverByFaceMm)
                if (options.CoverMm + 0.01 < faceCover.Value)
                    throw new InvalidOperationException("Cover nhập (" + options.CoverMm.ToString("0.#") +
                        " mm) nhỏ hơn Revit Cover " + faceCover.Key + " (" +
                        faceCover.Value.ToString("0.#") + " mm). Tăng cover nhập hoặc kiểm tra Host.");
            double cover = UnitUtils.ConvertToInternalUnits(options.CoverMm, UnitTypeId.Millimeters);
            RebarBarType topType = options.TopType ?? options.MainType;
            RebarBarType bottomType = options.BottomType ?? options.MainType;
            double topDia = topType.BarNominalDiameter;
            double bottomDia = bottomType.BarNominalDiameter;
            double tieDia = options.TieType.BarNominalDiameter;
            double stirrupOuterHalfW = f.HalfWidth - cover;
            double stirrupOuterHalfH = f.HalfHeight - cover;
            double innerHalfW = f.HalfWidth - cover - tieDia;
            double innerHalfH = f.HalfHeight - cover - tieDia;
            double topInset = cover + tieDia + topDia / 2.0;
            double bottomInset = cover + tieDia + bottomDia / 2.0;
            double hTop = f.HeightCenter + f.HalfHeight - topInset;
            double hBottom = f.HeightCenter - f.HalfHeight + bottomInset;
            double tieStart = -f.HalfLength + cover + tieDia / 2.0;
            double tieEnd = f.HalfLength - cover - tieDia / 2.0;
            double topStart = -f.HalfLength + topInset, topEnd = f.HalfLength - topInset;
            double bottomStart = -f.HalfLength + bottomInset, bottomEnd = f.HalfLength - bottomInset;
            if (innerHalfW <= Math.Max(topDia, bottomDia) / 2.0 || innerHalfH <= Math.Max(topDia, bottomDia) / 2.0 ||
                tieEnd <= tieStart || topEnd <= topStart || bottomEnd <= bottomStart)
                throw new InvalidOperationException("Cover/thép không vừa tiết diện hoặc chiều dài dầm.");

            // Reject corrupt/legacy spacing values before converting units or placing Rebar.
            // NaN can bypass ordinary comparisons and produce invalid Revit geometry.
            if (double.IsNaN(options.LongitudinalLayerSpacingMm) ||
                double.IsInfinity(options.LongitudinalLayerSpacingMm) ||
                options.LongitudinalLayerSpacingMm < 0)
                throw new InvalidOperationException("Khoảng hở giữa các lớp thép phải là số hữu hạn không âm (mm).");
            bool hasMultipleLayers = options.TopLayer2Count > 0 || options.TopLayer3Count > 0 ||
                options.BottomLayer2Count > 0 || options.BottomLayer3Count > 0;
            if (createLongitudinal && hasMultipleLayers && options.LongitudinalLayerSpacingMm <= 0)
                throw new InvalidOperationException("Dầm có nhiều lớp thép phải nhập khoảng hở lớp lớn hơn 0 mm.");
            if (createLongitudinal && (options.TopLayer3Count > 0 && options.TopLayer2Count <= 0 ||
                options.BottomLayer3Count > 0 && options.BottomLayer2Count <= 0))
                throw new InvalidOperationException("Không được bố trí lớp thép thứ ba khi lớp thứ hai chưa có thép.");
            double layerGap = UnitUtils.ConvertToInternalUnits(options.LongitudinalLayerSpacingMm, UnitTypeId.Millimeters);
            List<DetailedBarSpec> Specs(string key) => RemoveExactDuplicateDetailedBars(
                (options.DetailedBars ?? new List<DetailedBarSpec>())
                    .Where(x => x.Key == key && x.Count > 0));
            DetailedBarSpec Spec(string key) => Specs(key).FirstOrDefault();
            double PositionOffset(string key) => Math.Max(0, (Spec(key)?.SectionPosition ?? 1) - 1) * layerGap;
            hTop -= PositionOffset("top");
            hBottom += PositionOffset("bottom");
            RebarBarType topLayer1Type = options.TopLayer2Type ?? topType;
            RebarBarType bottomLayer1Type = options.BottomLayer2Type ?? bottomType;
            RebarBarType topLayer2Type = options.TopLayer3Type ?? topLayer1Type;
            RebarBarType bottomLayer2Type = options.BottomLayer3Type ?? bottomLayer1Type;
            double topLayer1H = hTop - (topDia + topLayer1Type.BarNominalDiameter) / 2.0 - layerGap - PositionOffset("top1");
            double topLayer2H = topLayer1H - (topLayer1Type.BarNominalDiameter + topLayer2Type.BarNominalDiameter) / 2.0 - layerGap - PositionOffset("top2");
            double bottomLayer1H = hBottom + (bottomDia + bottomLayer1Type.BarNominalDiameter) / 2.0 + layerGap + PositionOffset("bottom1");
            double bottomLayer2H = bottomLayer1H + (bottomLayer1Type.BarNominalDiameter + bottomLayer2Type.BarNominalDiameter) / 2.0 + layerGap + PositionOffset("bottom2");
            var jointSolids = new Dictionary<long, List<Solid>>();
            var joints = (options.PreviewSupports ?? new List<BeamPreviewSupport>())
                .Where(s => s.Kind == "Cột giao" || s.Kind == "Móng giao" || s.Kind == "Dầm chính gối").ToList();
            var topRows = new List<Tuple<string, int, RebarBarType, double>> { Tuple.Create("top", options.TopCount, topType, hTop) };
            var bottomRows = new List<Tuple<string, int, RebarBarType, double>> { Tuple.Create("bottom", options.BottomCount, bottomType, hBottom) };
            if (options.TopLayer2Count > 0) topRows.Add(Tuple.Create("top1", options.TopLayer2Count, topLayer1Type, topLayer1H));
            if (options.TopLayer3Count > 0) topRows.Add(Tuple.Create("top2", options.TopLayer3Count, topLayer2Type, topLayer2H));
            if (options.BottomLayer2Count > 0) bottomRows.Add(Tuple.Create("bottom1", options.BottomLayer2Count, bottomLayer1Type, bottomLayer1H));
            if (options.BottomLayer3Count > 0) bottomRows.Add(Tuple.Create("bottom2", options.BottomLayer3Count, bottomLayer2Type, bottomLayer2H));
            if (createLongitudinal)
            foreach (var row in topRows.Concat(bottomRows))
            {
                // Equivalent inset calculations can differ by a few ULPs in internal feet.
                if (!BeamRebarMath.FitsLayer(row.Item4, f.HeightCenter, row.Item3.BarNominalDiameter, innerHalfH))
                    throw new InvalidOperationException("Các lớp thép dọc không vừa chiều cao tiết diện hoặc lớp bảo vệ.");
            }
            if (createLongitudinal)
            {
                // Check real clear spacing (surface-to-surface), not merely bar-center overlap.
                // The user-specified layer spacing is a minimum clear gap for active rows.
                // Prevent creating Rebar sets whose cross-section cannot accommodate layers.
                var activeRows = topRows.Concat(bottomRows)
                    .Where(row => row.Item2 > 0)
                    .OrderByDescending(row => row.Item4).ToList();
                for (int index = 1; index < activeRows.Count; index++)
                {
                    var upper = activeRows[index - 1];
                    var lower = activeRows[index];
                    double clearGap = upper.Item4 - lower.Item4 -
                        (upper.Item3.BarNominalDiameter + lower.Item3.BarNominalDiameter) / 2.0;
                    if (double.IsNaN(clearGap) || double.IsInfinity(clearGap) ||
                        clearGap + 1e-8 < layerGap)
                        throw new InvalidOperationException("Khoảng hở giữa lớp " + upper.Item1 +
                            " và " + lower.Item1 + " nhỏ hơn khoảng cách lớp đã nhập.");
                }
            }
            if (createLongitudinal)
            foreach (var row in topRows.Concat(bottomRows))
            {
                if (row.Item2 <= 0) continue;
                double defaultInset = cover + tieDia + row.Item3.BarNominalDiameter / 2.0;
                double totalLengthMm = UnitUtils.ConvertFromInternalUnits(2 * f.HalfLength, UnitTypeId.Millimeters);
                List<DetailedBarSpec> barSpecs = Specs(row.Item1);
                // Respect edited top-bar intervals from the WPF elevation.
                // The default full-span interval is added only when no detailed
                // specification exists; never overwrite the user's cut points.
                if (barSpecs.Count == 0)
                    barSpecs.Add(new DetailedBarSpec { Key = row.Item1, Count = row.Item2, Type = row.Item3,
                        StartMm = 0, EndMm = totalLengthMm, SectionPosition = 1,
                        StartHook = row.Item1.StartsWith("top", StringComparison.Ordinal) ? options.TopStartHook : options.BottomStartHook,
                        EndHook = row.Item1.StartsWith("top", StringComparison.Ordinal) ? options.TopEndHook : options.BottomEndHook });
                // Top support bars are continuous through a column/support. The other
                // reinforcement groups are clipped to individual spans at construction.
                if (row.Item1 == "top2" || row.Item1 == "bottom1" || row.Item1 == "bottom2")
                    barSpecs = SplitReinforcementBarsBySpans(barSpecs, options, totalLengthMm);
                foreach (var matchingBars in barSpecs.GroupBy(bar => new
                {
                    TypeId = (bar.Type ?? row.Item3).Id,
                    bar.StartMm, bar.EndMm, bar.SectionPosition, bar.LeftHookMm, bar.RightHookMm, bar.HookDownMm,
                    StartHookId = bar.StartHook?.Id, EndHookId = bar.EndHook?.Id, bar.BarGroupCount
                }))
                {
                bool completeSet = matchingBars.Key.BarGroupCount > 1 &&
                    matchingBars.All(bar => bar.Count == 1) &&
                    matchingBars.Select(bar => bar.BarIndex).OrderBy(index => index)
                        .SequenceEqual(Enumerable.Range(0, matchingBars.Key.BarGroupCount));
                foreach (DetailedBarSpec spec in completeSet ? matchingBars.Take(1) : matchingBars.AsEnumerable())
                {
                    RebarBarType barType = spec.Type ?? row.Item3;
                    if (barType == null) throw new InvalidOperationException("Chưa chọn đường kính cho thanh " + row.Item1 + ".");
                    double inset = cover + tieDia + barType.BarNominalDiameter / 2.0;
                    double requestedStartMm = spec.StartMm;
                    double requestedEndMm = spec.EndMm;
                    bool invalidStoredRange = double.IsNaN(requestedStartMm) || double.IsInfinity(requestedStartMm) ||
                        double.IsNaN(requestedEndMm) || double.IsInfinity(requestedEndMm) ||
                        requestedEndMm <= requestedStartMm || requestedStartMm < 0 ||
                        requestedEndMm > totalLengthMm || requestedEndMm <= 0 || requestedStartMm >= totalLengthMm;
                    if (invalidStoredRange)
                    {
                        throw new InvalidOperationException("Khoảng thanh " + row.Item1 + " (" +
                            requestedStartMm.ToString("0.##") + "–" + requestedEndMm.ToString("0.##") +
                            " mm) không nằm hợp lệ trong dầm dài " + totalLengthMm.ToString("0.##") + " mm.");
                    }
                    requestedStartMm = Math.Max(0, Math.Min(totalLengthMm, requestedStartMm));
                    requestedEndMm = Math.Max(requestedStartMm, Math.Min(totalLengthMm, requestedEndMm));
                    double start = Math.Max(-f.HalfLength + inset, -f.HalfLength + UnitUtils.ConvertToInternalUnits(requestedStartMm, UnitTypeId.Millimeters));
                    double end = Math.Min(f.HalfLength - inset, -f.HalfLength + UnitUtils.ConvertToInternalUnits(requestedEndMm, UnitTypeId.Millimeters));
                    if (options.TcvnCutoffEnabled && (requestedStartMm > 1.0 || requestedEndMm < totalLengthMm - 1.0))
                    {
                        double anchorageMm = CalculateTcvnRequiredAnchorageMm(barType, options.TcvnConcreteRbtMpa, options.TcvnSteelRsMpa,
                            options.TcvnBondEta1, options.TcvnAreaRatio, options.TcvnAlpha);
                        double anchorage = UnitUtils.ConvertToInternalUnits(anchorageMm, UnitTypeId.Millimeters);
                        if (requestedStartMm > 1.0)
                        {
                            start -= anchorage;
                            if (start < -f.HalfLength + inset)
                            {
                                requestedStartMm = 0;
                                start = -f.HalfLength + inset;
                            }
                        }
                        if (requestedEndMm < totalLengthMm - 1.0)
                        {
                            end += anchorage;
                            if (end > f.HalfLength - inset)
                            {
                                requestedEndMm = totalLengthMm;
                                end = f.HalfLength - inset;
                            }
                        }
                    }
                    bool isTopBar = row.Item1.StartsWith("top", StringComparison.Ordinal);
                    double hookDownMm = isTopBar ? Math.Max(0, spec.HookDownMm) : 0;
                    RebarHookType startHook = hookDownMm > 0 ? null : spec.StartHook;
                    RebarHookType endHook = hookDownMm > 0 ? null : spec.EndHook;
                    if (end <= start)
                        throw new InvalidOperationException("Khoảng thanh " + row.Item1 + " sau khi áp lớp bảo vệ/neo không còn chiều dài hợp lệ (" +
                            requestedStartMm.ToString("0.##") + "–" + requestedEndMm.ToString("0.##") + " mm trên dầm dài " +
                            totalLengthMm.ToString("0.##") + " mm).");
                    int groupCount = Math.Max(1, spec.BarGroupCount > 0 ? spec.BarGroupCount : spec.Count);
                    int barIndex = !completeSet && spec.BarIndex >= 0 ? Math.Min(groupCount - 1, spec.BarIndex) : -1;
                    double barHeight = row.Item4;
                    double baseSectionPosition = Spec(row.Item1)?.SectionPosition ?? 1.0;
                    double positionOffset = UnitUtils.ConvertToInternalUnits((spec.SectionPosition - baseSectionPosition) * options.LongitudinalLayerSpacingMm, UnitTypeId.Millimeters);
                    barHeight += isTopBar ? -positionOffset : positionOffset;
                    if (barType.BarNominalDiameter != row.Item3.BarNominalDiameter)
                        barHeight += (isTopBar ? 1 : -1) * (row.Item3.BarNominalDiameter - barType.BarNominalDiameter) / 2.0;
                    // Locate the end inside the joint before bending. Do not hook internal cuts.
                    if (row.Item1 == "top" || row.Item1 == "bottom")
                    {
                        double Reach(int sign, double stagger)
                        {
                            var ends = joints.Where(s => sign < 0 ? s.StartMm <= 1 : s.EndMm >= totalLengthMm - 1).ToList();
                            // A joined column may be cut by the main girder at this elevation.
                            if (!ends.Any(s => s.Kind == "Cột giao" || s.Kind == "Móng giao" || s.Kind == "Dầm chính gối")) return -inset;
                            double half = f.HalfWidth - inset;
                            // A Rebar Set must fit every lane, not just its first bar.
                            return Enumerable.Range(0, barIndex >= 0 ? 1 : groupCount).Min(i =>
                            {
                                double w = f.WidthCenter + (groupCount == 1 ? 0 :
                                    half * (2.0 * (barIndex >= 0 ? barIndex : i) / (groupCount - 1) - 1));
                                double radius = barType.BarModelDiameter / 2;
                                double reach = JointReach(f, ends, doc, w, barHeight, inset, radius, sign, jointSolids);
                                // The beam tie does not continue across the far face of the column.
                                // For a shallow joint, use the actual face cover rather than losing
                                // the entire engagement of the staggered leg to a fictitious tie.
                                if (stagger > 0 && reach > 0 && reach <= stagger + radius + 1e-6)
                                    reach = JointReach(f, ends, doc, w, barHeight, cover + radius, radius, sign, jointSolids);
                                return reach;
                            });
                        }
                        bool atStart = requestedStartMm <= 1e-6;
                        bool atEnd = requestedEndMm >= totalLengthMm - 1e-6;
                        if ((atStart || atEnd) && hookDownMm <= 0)
                        {
                            barType = TerminalBarType(doc, barType);
                            double centers = hTop - hBottom;
                            if (atStart)
                            {
                                startHook = TerminalHook(doc, barType, startHook, centers);
                                double stagger = TerminalStagger(barType, startHook, centers);
                                start = Math.Min(start, -f.HalfLength - Reach(-1, stagger)) + (isTopBar ? 0 : stagger);
                            }
                            if (atEnd)
                            {
                                endHook = TerminalHook(doc, barType, endHook, centers);
                                double stagger = TerminalStagger(barType, endHook, centers);
                                end = Math.Max(end, f.HalfLength + Reach(1, stagger)) - (isTopBar ? 0 : stagger);
                            }
                            // Revit trims each leg by the centerline radius plus the bar radius.
                            double trim = barType.StandardHookBendDiameter / 2 + barType.BarModelDiameter;
                            double minimum = (atStart && atEnd ? 2 : 1) * trim + doc.Application.ShortCurveTolerance;
                            if (atStart && atEnd && end - start <= minimum && (isTopBar || TerminalStagger(barType, startHook, centers) == 0))
                            {
                                // On short returns, the end face needs clear cover, not a second tie inset.
                                double endCover = cover + barType.BarModelDiameter / 2;
                                start = Math.Min(start, -f.HalfLength + endCover);
                                end = Math.Max(end, f.HalfLength - endCover);
                            }
                            if (atStart) start = AvoidAdjacentHooks(doc, beam, f, start, -1, barHeight,
                                isTopBar, barType, startHook, inset, groupCount, barIndex);
                            if (atEnd) end = AvoidAdjacentHooks(doc, beam, f, end, 1, barHeight,
                                isTopBar, barType, endHook, inset, groupCount, barIndex);
                            if (end - start <= minimum)
                                throw new InvalidOperationException("Không đủ chiều dài đặt móc neo 90°.");
                        }
                    }
                    CreateLongitudinalRow(doc, beam, f, barType, ShapeForGroup(options, row.Item1),
                        "Thép dọc nhóm " + row.Item1, completeSet ? groupCount : spec.Count, cover, tieDia, barHeight, start, end, startHook, endHook, isTopBar, barIndex, groupCount,
                        isTopBar && spec.StartMm <= 1 ? hookDownMm : 0,
                        isTopBar && spec.EndMm >= totalLengthMm - 1 ? hookDownMm : 0,
                        isTopBar ? spec.LeftHookMm : 0, isTopBar ? spec.RightHookMm : 0,
                        (row.Item1 == "bottom" || row.Item1 == "bottom1" || row.Item1 == "bottom2")
                            ? (options.RebarBeamSections != null && options.RebarBeamSections.Count > 0
                                ? options.RebarBeamSections : options.PreviewBeamSections) : null);
                }
                }
            }
            if (createLongitudinal && options.SideBarCount > 0)
                CreateSideBars(doc, beam, f, options.SideBarType ?? topType, options.SideBarShape, options.SideBarCount, cover, tieDia, hBottom, hTop, tieStart, tieEnd,
                    options.SideBarMinimumHeightMm, options.SideBarSpacingMm, options.SideBarAnchorageMm);

            if (!createTies) return 0;

            double requestedSpacing = UnitUtils.ConvertToInternalUnits(options.TieSpacingMm, UnitTypeId.Millimeters);
            List<Tuple<double, double>> supportSpans = BuildSupportedTieSpans(doc, options, f, tieStart, tieEnd);
            var stations = new List<double>();
            foreach (Tuple<double, double> span in supportSpans)
                stations.AddRange(BuildTieStations(doc, options, span.Item1, span.Item2, requestedSpacing));
            var supplementaryZones = new List<Tuple<double, double>>();
            var supplementaryStations = BuildSecondaryBeamSupplementaryStations(doc, options, f, tieStart, tieEnd, supplementaryZones)
                .Where(station => supportSpans.Any(span => station >= span.Item1 && station <= span.Item2)).ToList();
            if (supplementaryZones.Count > 0)
            {
                double zonePad = UnitUtils.ConvertToInternalUnits(10, UnitTypeId.Millimeters);
                stations.RemoveAll(s => supplementaryZones.Any(z => s >= z.Item1 - zonePad && s <= z.Item2 + zonePad));
                stations.AddRange(supplementaryStations);
            }
            double minTieSpacing = options.UseZonedTies && options.TieEndSpacingMm > 0
                ? Math.Min(requestedSpacing, UnitUtils.ConvertToInternalUnits(options.TieEndSpacingMm, UnitTypeId.Millimeters))
                : requestedSpacing;
            if (supplementaryZones.Count > 0)
                minTieSpacing = Math.Min(minTieSpacing, UnitUtils.ConvertToInternalUnits(50, UnitTypeId.Millimeters));
            double stationMergeTol = Math.Max(doc.Application.ShortCurveTolerance * 4,
                Math.Min(UnitUtils.ConvertToInternalUnits(50, UnitTypeId.Millimeters), minTieSpacing * 0.45));
            stations = BeamRebarMath.DeduplicateStations(stations, stationMergeTol);
            if (stations.Count > 1000) throw new InvalidOperationException("Bước đai tạo ra hơn 1000 đai cho một dầm.");
            int tieIndex = 0;
            for (int stationIndex = 0; stationIndex < stations.Count;)
            {
                int runEnd = stationIndex;
                double spacing = 0;
                if (stationIndex + 1 < stations.Count)
                {
                    spacing = stations[stationIndex + 1] - stations[stationIndex];
                    runEnd = stationIndex + 1;
                    double tolerance = Math.Max(doc.Application.ShortCurveTolerance, spacing * 1e-6);
                    while (runEnd + 1 < stations.Count &&
                        Math.Abs((stations[runEnd + 1] - stations[runEnd]) - spacing) <= tolerance)
                        runEnd++;
                }
                int positions = runEnd - stationIndex + 1;
                tieIndex += positions;
                double station = stations[stationIndex];
                double halfW = stirrupOuterHalfW;
                double halfH = stirrupOuterHalfH;
                XYZ tieBase = Point(f, f.WidthCenter - halfW, f.HeightCenter - halfH, station);
                XYZ tieWidth = f.Width * (2 * halfW);
                XYZ tieHeight = f.Up * (2 * halfH);
                Rebar tie = CreateBeamStirrupFromShape(doc, options, beam, tieBase, tieWidth, tieHeight,
                    "Đai dầm " + beam.Id.Value + " / vị trí " + tieIndex);
                if (tie == null) throw new InvalidOperationException("Revit không tạo được đai số " + tieIndex + ".");
                double expectedArrayLength = positions > 1 ? stations[runEnd] - station : 0;
                if (positions > 1)
                {
                    try
                    {
                        using (RebarShapeDrivenAccessor accessor = tie.GetShapeDrivenAccessor())
                            accessor.SetLayoutAsMaximumSpacing(spacing, expectedArrayLength, true, true, true);
                        doc.Regenerate();
                        if (tie.NumberOfBarPositions != positions)
                        {
                            using (RebarShapeDrivenAccessor accessor = tie.GetShapeDrivenAccessor())
                                accessor.SetLayoutAsFixedNumber(positions, expectedArrayLength, true, true, true);
                            doc.Regenerate();
                        }
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException("Không thể gom nhóm " + positions + " đai liên tiếp thành Rebar Set: " + ex.Message, ex);
                    }
                }
                bool layoutMatches = positions == 1;
                if (!layoutMatches)
                {
                    using (RebarShapeDrivenAccessor accessor = tie.GetShapeDrivenAccessor())
                        layoutMatches = Math.Abs(accessor.ArrayLength - expectedArrayLength) <=
                            Math.Max(doc.Application.ShortCurveTolerance * 4, expectedArrayLength * 1e-6);
                }
                bool validRule = positions == 1
                    ? tie.LayoutRule == RebarLayoutRule.Single
                    : (tie.LayoutRule == RebarLayoutRule.MaximumSpacing || tie.LayoutRule == RebarLayoutRule.FixedNumber);
                if (!tie.IsRebarShapeDriven() || tie.NumberOfBarPositions != positions || !validRule || !layoutMatches)
                    throw new InvalidOperationException("Shape đai " + options.TieShape.Name + " không tạo được layout có " + positions + " vị trí đúng yêu cầu.");
                SetPartition(tie, beam.Id);
                stationIndex = runEnd + 1;
            }
            return stations.Count;
        }

        private static List<DetailedBarSpec> SplitReinforcementBarsBySpans(
            IList<DetailedBarSpec> source, Options options, double totalLengthMm)
        {
            var spans = BuildBeamAxisSpans(options, totalLengthMm);
            if (spans.Count <= 1) return source.ToList();

            var result = new List<DetailedBarSpec>();
            foreach (DetailedBarSpec bar in source)
            {
                bool createdSegment = false;
                foreach (Tuple<double, double> span in spans)
                {
                    double start = Math.Max(Math.Max(0, bar.StartMm), span.Item1);
                    double end = Math.Min(Math.Min(totalLengthMm, bar.EndMm), span.Item2);
                    if (end - start < 50) continue;
                    result.Add(new DetailedBarSpec
                    {
                        Key = bar.Key, Count = bar.Count, BarIndex = bar.BarIndex, BarGroupCount = bar.BarGroupCount,
                        Type = bar.Type, IsTop = bar.IsTop, StartMm = start, EndMm = end,
                        SectionPosition = bar.SectionPosition, LeftHookMm = bar.LeftHookMm, RightHookMm = bar.RightHookMm, HookDownMm = bar.HookDownMm,
                        StartPointIndex = bar.StartPointIndex, EndPointIndex = bar.EndPointIndex, LeftRatio = bar.LeftRatio, RightRatio = bar.RightRatio,
                        StartHook = Math.Abs(start - bar.StartMm) < 1 ? bar.StartHook : null,
                        EndHook = Math.Abs(end - bar.EndMm) < 1 ? bar.EndHook : null
                    });
                    createdSegment = true;
                }
                if (!createdSegment) result.Add(bar);
            }
            return result;
        }

        internal static List<Tuple<double, double>> BuildSupportReinforcementRanges(IList<Tuple<double, double>> spans)
        {
            var ordered = (spans ?? new List<Tuple<double, double>>())
                .Where(span => span != null && span.Item2 - span.Item1 >= 250)
                .OrderBy(span => span.Item1).ToList();
            var ranges = new List<Tuple<double, double>>();
            if (ordered.Count == 0) return ranges;

            // One range per support: end supports receive a bar into the adjacent span;
            // each internal support receives one bar that continues through the support.
            for (int supportIndex = 0; supportIndex <= ordered.Count; supportIndex++)
            {
                double start = supportIndex == 0
                    ? ordered[0].Item1
                    : ordered[supportIndex - 1].Item2 - (ordered[supportIndex - 1].Item2 - ordered[supportIndex - 1].Item1) / 4.0;
                double end = supportIndex == ordered.Count
                    ? ordered[ordered.Count - 1].Item2
                    : ordered[supportIndex].Item1 + (ordered[supportIndex].Item2 - ordered[supportIndex].Item1) / 4.0;
                if (end - start >= 50) ranges.Add(Tuple.Create(start, end));
            }
            return ranges;
        }

        private static bool IsColumnOrWallSupport(BeamPreviewSupport support)
        {
            return support != null && (support.Kind == "Cột giao" || support.Kind == "Vách giao");
        }

        private static List<Tuple<double, double>> BuildBeamAxisSpans(Options options, double totalLengthMm)
        {
            var nodes = new List<double> { 0, totalLengthMm };
            // Do not split longitudinal rebar at perpendicular beams that are not at a column/wall node.
            foreach (BeamPreviewSupport support in (options.PreviewSupports ?? new List<BeamPreviewSupport>())
                .Where(IsColumnOrWallSupport).OrderBy(s => s.StartMm))
            {
                if (support.StartMm <= 1 || support.EndMm >= totalLengthMm - 1) continue;
                double center = (support.StartMm + support.EndMm) * 0.5;
                if (center <= 150 || center >= totalLengthMm - 150) continue;
                if (!nodes.Any(node => Math.Abs(node - center) < 80)) nodes.Add(center);
            }
            nodes = nodes.OrderBy(node => node).ToList();
            var spans = new List<Tuple<double, double>>();
            for (int i = 0; i < nodes.Count - 1; i++)
                if (nodes[i + 1] - nodes[i] > 150)
                    spans.Add(Tuple.Create(nodes[i], nodes[i + 1]));
            return spans.Count > 0 ? spans : new List<Tuple<double, double>> { Tuple.Create(0.0, totalLengthMm) };
        }

        private static List<Tuple<double, double>> BuildSupportedTieSpans(Document doc, Options options, Frame frame, double fallbackStart, double fallbackEnd)
        {
            double totalMm = UnitUtils.ConvertFromInternalUnits(2 * frame.HalfLength, UnitTypeId.Millimeters);
            double offsetMm = Math.Max(0, options.StirrupSupportOffsetMm);
            double edgeMm = UnitUtils.ConvertFromInternalUnits(fallbackStart + frame.HalfLength, UnitTypeId.Millimeters);
            var columns = (options.PreviewSupports ?? new List<BeamPreviewSupport>())
                .Where(s => IsPrimarySupport(s) && s.EndMm > 0 && s.StartMm < totalMm)
                .OrderBy(s => s.StartMm).ToList();
            if (columns.Count == 0) return new List<Tuple<double, double>> { Tuple.Create(fallbackStart, fallbackEnd) };

            var spans = new List<Tuple<double, double>>();
            double startMm = edgeMm;
            double minGap = Math.Max(50, options.CoverMm * 2);
            foreach (BeamPreviewSupport support in columns)
            {
                double supportStart = Math.Max(0, support.StartMm), supportEnd = Math.Min(totalMm, support.EndMm);
                double endMm = Math.Max(0, supportStart - offsetMm);
                if (endMm - startMm >= minGap) spans.Add(Tuple.Create(
                    -frame.HalfLength + UnitUtils.ConvertToInternalUnits(startMm, UnitTypeId.Millimeters),
                    -frame.HalfLength + UnitUtils.ConvertToInternalUnits(endMm, UnitTypeId.Millimeters)));
                startMm = Math.Max(startMm, Math.Min(totalMm, supportEnd + offsetMm));
            }
            double end = totalMm - edgeMm;
            if (end - startMm >= minGap) spans.Add(Tuple.Create(
                -frame.HalfLength + UnitUtils.ConvertToInternalUnits(startMm, UnitTypeId.Millimeters),
                -frame.HalfLength + UnitUtils.ConvertToInternalUnits(end, UnitTypeId.Millimeters)));
            return spans.Count == 0 ? new List<Tuple<double, double>> { Tuple.Create(fallbackStart, fallbackEnd) } : spans;
        }

        private static List<double> BuildTieStations(Document doc, Options options, double start, double end, double uniformSpacing)
        {
            if (!options.UseZonedTies)
            {
                var uniform = new List<double>();
                AddStations(uniform, start, end, uniformSpacing, doc.Application.ShortCurveTolerance);
                return uniform;
            }

            double zone = UnitUtils.ConvertToInternalUnits(options.TieEndZoneLengthMm, UnitTypeId.Millimeters);
            double endSpacing = UnitUtils.ConvertToInternalUnits(options.TieEndSpacingMm, UnitTypeId.Millimeters);
            double middleSpacing = UnitUtils.ConvertToInternalUnits(options.TieMiddleSpacingMm, UnitTypeId.Millimeters);
            double span = end - start;
            if (zone <= 0 || span <= doc.Application.ShortCurveTolerance)
                throw new InvalidOperationException("Chiều dài vùng đầu đai và đoạn đặt đai phải lớn hơn 0.");
            if (endSpacing <= 0 || middleSpacing <= 0)
                throw new InvalidOperationException("Bước đai vùng đầu và vùng giữa phải lớn hơn 0.");

            // Short spans can be shorter than the sum of both configured end zones.
            // In that case the two dense end zones meet at midspan and cover the span;
            // they must not make the entire beam transaction fail.
            zone = Math.Min(zone, span / 2.0);
            double leftEnd = start + zone;
            double rightStart = end - zone;
            var stations = new List<double>();
            AddStations(stations, start, leftEnd, endSpacing, doc.Application.ShortCurveTolerance);
            if (rightStart - leftEnd > doc.Application.ShortCurveTolerance)
                AddStations(stations, leftEnd, rightStart, middleSpacing, doc.Application.ShortCurveTolerance);
            AddStations(stations, rightStart, end, endSpacing, doc.Application.ShortCurveTolerance);
            return stations;
        }

        private static List<double> BuildSecondaryBeamSupplementaryStations(Document doc, Options options, Frame f,
            double start, double end, List<Tuple<double, double>> zonesOut = null)
        {
            const double supplementarySpacingMm = 50.0; // Stirrup strengthening zone a50 at perpendicular secondary beams.
            var stations = new List<double>();
            double startMm = UnitUtils.ConvertFromInternalUnits(start + f.HalfLength, UnitTypeId.Millimeters);
            double endMm = UnitUtils.ConvertFromInternalUnits(end + f.HalfLength, UnitTypeId.Millimeters);
            foreach (BeamPreviewSupport support in (options.PreviewSupports ?? new List<BeamPreviewSupport>())
                .Where(item => item != null && (item.Kind == "Dầm phụ giao" || item.Kind == "Dầm giao")))
            {
                double centerMm = (support.StartMm + support.EndMm) * 0.5;
                double widthMm = support.WidthMm > 0 ? support.WidthMm : 300;
                double heightMm = support.HeightMm > 0 ? support.HeightMm : 400;
                double zoneMm = widthMm + 2 * heightMm;
                double zoneStartMm = Math.Max(startMm, centerMm - zoneMm / 2.0);
                double zoneEndMm = Math.Min(endMm, centerMm + zoneMm / 2.0);
                if (zoneEndMm <= zoneStartMm) continue;
                double zStart = -f.HalfLength + UnitUtils.ConvertToInternalUnits(zoneStartMm, UnitTypeId.Millimeters);
                double zEnd = -f.HalfLength + UnitUtils.ConvertToInternalUnits(zoneEndMm, UnitTypeId.Millimeters);
                zonesOut?.Add(Tuple.Create(zStart, zEnd));
                var local = new List<double>();
                AddStations(local, zStart, zEnd,
                    UnitUtils.ConvertToInternalUnits(supplementarySpacingMm, UnitTypeId.Millimeters),
                    doc.Application.ShortCurveTolerance);
                stations.AddRange(local);
            }
            return stations;
        }

        private static void AddStations(List<double> stations, double start, double end, double maxSpacing, double tolerance)
        {
            if (maxSpacing <= 0 || end < start) throw new InvalidOperationException("Bước đai không hợp lệ.");
            double requestedIntervals = Math.Ceiling((end - start) / maxSpacing);
            if (requestedIntervals > 1000) throw new InvalidOperationException("Một vùng tạo ra hơn 1000 khoảng đai.");
            int intervals = Math.Max(1, (int)requestedIntervals);
            for (int i = 0; i <= intervals; i++)
            {
                double station = start + (end - start) * i / intervals;
                if (stations.Count == 0 || Math.Abs(stations[stations.Count - 1] - station) > tolerance / 10.0)
                    stations.Add(station);
            }
        }

        private static void CreateLongitudinalRow(Document doc, FamilyInstance beam, Frame f, RebarBarType type, RebarShape shape,
            string groupName,
            int count, double cover, double tieDia, double h, double start, double end,
            RebarHookType startHook, RebarHookType endHook, bool isTopBar, int fixedIndex = -1, int fixedCount = 0,
            double startHookDownMm = 0, double endHookDownMm = 0, double leftHookFootMm = 0, double rightHookFootMm = 0,
            IList<BeamPreviewSection> bottomSections = null)
        {
            double inset = cover + tieDia + type.BarNominalDiameter / 2.0;
            double minW = f.WidthCenter - f.HalfWidth + inset;
            double maxW = f.WidthCenter + f.HalfWidth - inset;
            int distributionCount = fixedCount > 0 ? fixedCount : count;
            if (maxW < minW || (distributionCount > 1 && maxW - minW < type.BarNominalDiameter))
                throw new InvalidOperationException("Không đủ bề rộng tiết diện cho lớp thép dọc " + type.Name + ".");
            if (distributionCount > 1)
            {
                // TCVN 5574:2018 §10.3.5: clear horizontal spacing between bars in one layer >= max(25 mm, d).
                double clearWidth = (f.HalfWidth - cover - tieDia) * 2.0;
                double clearGap = (clearWidth - distributionCount * type.BarNominalDiameter) / (distributionCount - 1);
                double minClearGap = Math.Max(UnitUtils.ConvertToInternalUnits(25.0, UnitTypeId.Millimeters), type.BarNominalDiameter);
                if (clearGap + 1e-6 < minClearGap)
                {
                    double gapMm = UnitUtils.ConvertFromInternalUnits(clearGap, UnitTypeId.Millimeters);
                    double minMm = UnitUtils.ConvertFromInternalUnits(minClearGap, UnitTypeId.Millimeters);
                    throw new InvalidOperationException("Khoảng hở ngang giữa các thanh " + type.Name +
                        " (" + distributionCount + " thanh) là " + gapMm.ToString("0.#") +
                        " mm < tối thiểu " + minMm.ToString("0.#") + " mm (TCVN 5574:2018). Giảm số thanh hoặc tách thành 2 lớp.");
                }
            }
            bool hasVariableSectionPath = bottomSections != null && bottomSections.Count > 1 &&
                bottomSections.Max(section => section.BottomElevationMm) -
                bottomSections.Min(section => section.BottomElevationMm) > 0.5;
            // A varying-depth path is kept as separate bars; Rebar Sets cannot safely
            // distribute a FreeForm transition bar across the changing section.
            bool makeDistributedSet = fixedIndex < 0 && count > 1 && !hasVariableSectionPath;
            int createCount = makeDistributedSet ? 1 : count;
            for (int i = 0; i < createCount; i++)
            {
                int laneCount = fixedCount > 0 ? fixedCount : count;
                int laneIndex = fixedCount > 0 && fixedIndex >= 0 ? fixedIndex : makeDistributedSet ? 0 : i;
                double w = laneCount == 1 ? (minW + maxW) / 2.0 : minW + (maxW - minW) * laneIndex / (laneCount - 1.0);
                XYZ a = Point(f, w, h, start), b = Point(f, w, h, end);
                double startDown = UnitUtils.ConvertToInternalUnits(Math.Max(0, startHookDownMm), UnitTypeId.Millimeters);
                double endDown = UnitUtils.ConvertToInternalUnits(Math.Max(0, endHookDownMm), UnitTypeId.Millimeters);
                double leftFoot = UnitUtils.ConvertToInternalUnits(Math.Max(0, leftHookFootMm), UnitTypeId.Millimeters);
                double rightFoot = UnitUtils.ConvertToInternalUnits(Math.Max(0, rightHookFootMm), UnitTypeId.Millimeters);
                if (startDown > 0 && endDown > 0 && start + leftFoot + rightFoot >= end)
                    throw new InvalidOperationException("Neo X trái/phải làm chồng lấn móc thép chủ trên. Giảm chiều dài neo X.");
                double bottomLimit = f.HeightCenter - f.HalfHeight + cover + tieDia + type.BarNominalDiameter / 2.0;
                if ((startDown > 0 && h - startDown < bottomLimit) || (endDown > 0 && h - endDown < bottomLimit))
                    throw new InvalidOperationException("Móc xuống thép chủ trên dài quá tiết diện. Giảm Ly hoặc tăng chiều cao dầm.");
                var curves = new List<Curve>();
                if (startDown > doc.Application.ShortCurveTolerance)
                {
                    XYZ leftDown = Point(f, w, h - startDown, start);
                    if (leftFoot > doc.Application.ShortCurveTolerance)
                        curves.Add(Line.CreateBound(Point(f, w, h - startDown, start + leftFoot), leftDown));
                    curves.Add(Line.CreateBound(leftDown, a));
                }
                curves.Add(Line.CreateBound(a, b));
                if (endDown > doc.Application.ShortCurveTolerance)
                {
                    XYZ rightDown = Point(f, w, h - endDown, end);
                    curves.Add(Line.CreateBound(b, rightDown));
                    if (rightFoot > doc.Application.ShortCurveTolerance)
                        curves.Add(Line.CreateBound(rightDown, Point(f, w, h - endDown, end - rightFoot)));
                }
                if (bottomSections != null && bottomSections.Count > 1)
                {
                    var profiles = bottomSections.Where(section =>
                        section.EndMm > UnitUtils.ConvertFromInternalUnits(start + f.HalfLength, UnitTypeId.Millimeters) &&
                        section.StartMm < UnitUtils.ConvertFromInternalUnits(end + f.HalfLength, UnitTypeId.Millimeters))
                        .OrderBy(section => section.StartMm).ToList();
                    if (profiles.Count > 0)
                    {
                        double layerOffset = h - (f.HeightCenter - f.HalfHeight + inset);
                        double BottomHeight(BeamPreviewSection section) =>
                            UnitUtils.ConvertToInternalUnits(section.BottomElevationMm, UnitTypeId.Millimeters) + inset + layerOffset;
                        var path = new List<XYZ> { Point(f, w, BottomHeight(profiles[0]), start) };
                        double lastStation = start;
                        for (int sectionIndex = 1; sectionIndex < profiles.Count; sectionIndex++)
                        {
                            double beforeHeight = BottomHeight(profiles[sectionIndex - 1]);
                            double afterHeight = BottomHeight(profiles[sectionIndex]);
                            double difference = afterHeight - beforeHeight;
                            if (Math.Abs(difference) < doc.Application.ShortCurveTolerance) continue;
                            double boundary = -f.HalfLength + UnitUtils.ConvertToInternalUnits(
                                profiles[sectionIndex].StartMm, UnitTypeId.Millimeters);
                            // The sloped transition stays in the deeper section.
                            double transitionLength = Math.Abs(difference) * 6;
                            double rampStart = difference > 0 ? boundary - transitionLength : boundary;
                            double rampEnd = difference > 0 ? boundary : boundary + transitionLength;
                            if (rampStart <= lastStation + doc.Application.ShortCurveTolerance ||
                                rampEnd >= end - doc.Application.ShortCurveTolerance)
                                throw new InvalidOperationException("Không đủ chiều dài đoạn dầm để uốn chuyển tiếp thép đáy với tỷ lệ ngang/đứng 6:1.");
                            path.Add(Point(f, w, beforeHeight, rampStart));
                            path.Add(Point(f, w, afterHeight, rampEnd));
                            lastStation = rampEnd;
                        }
                        path.Add(Point(f, w, BottomHeight(profiles[profiles.Count - 1]), end));
                        curves.Clear();
                        for (int pointIndex = 1; pointIndex < path.Count; pointIndex++)
                            if (path[pointIndex].DistanceTo(path[pointIndex - 1]) > doc.Application.ShortCurveTolerance)
                                curves.Add(Line.CreateBound(path[pointIndex - 1], path[pointIndex]));
                    }
                }
                // At real section changes, create a continuous necked bar from
                // the computed 1:6 curves. Let Revit match an already-loaded
                // RebarShape if the explicit shape resolver cannot recognize
                // a valid bent bar. Never generate a new project Shape.
                bool allowFreeForm = (bottomSections != null && bottomSections.Count > 1 || startDown > 0 || endDown > 0) &&
                    curves.Count > 1 &&
                    curves.Zip(curves.Skip(1), (first, next) =>
                        first.GetEndPoint(1).IsAlmostEqualTo(next.GetEndPoint(0))).All(value => value);
                RebarHookOrientation startOrient = isTopBar ? RebarHookOrientation.Left : RebarHookOrientation.Right;
                // Revit interprets both ends relative to the same bar plane.
                RebarHookOrientation endOrient = startOrient;
                Rebar bar = CreateFromSelectedBeamShape(doc, shape, RebarStyle.Standard, type,
                    startDown > 0 || endDown > 0 ? null : startHook,
                    startDown > 0 || endDown > 0 ? null : endHook, beam, f.Width,
                    curves, startOrient, endOrient, groupName + " dầm " + beam.Id.Value,
                    allowFreeForm);
                if (bar == null) throw new InvalidOperationException("Revit không tạo được thép dọc.");
                if (curves.Count == 1 && (startHook != null || endHook != null))
                {
                    doc.Regenerate();
                    var actual = bar.GetCenterlineCurves(false, false, false,
                        MultiplanarOption.IncludeOnlyPlanarCurves, 0);
                    double inward = isTopBar ? -1 : 1;
                    if (actual.Count == 0 ||
                        (startHook != null && BeamRebarMath.IsRightAngle(startHook.HookAngle) &&
                            inward * (actual.First().GetEndPoint(0) - a).DotProduct(f.Up) <= 0) ||
                        (endHook != null && BeamRebarMath.IsRightAngle(endHook.HookAngle) &&
                            inward * (actual.Last().GetEndPoint(1) - b).DotProduct(f.Up) <= 0))
                        throw new InvalidOperationException("Không xác minh được hướng móc neo vào lõi dầm.");
                }
                if (makeDistributedSet)
                {
                    if (!bar.IsRebarShapeDriven())
                    {
                        // FreeForm fallback (e.g., bent/hooked top bar without a matching project Shape)
                        // cannot use RebarShapeDrivenAccessor; place the remaining lanes as individual bars.
                        SetPartition(bar, beam.Id);
                        for (int extraLane = 1; extraLane < count; extraLane++)
                        {
                            double extraW = minW + (maxW - minW) * extraLane / (count - 1.0);
                            XYZ extraOffset = f.Width * (extraW - w);
                            Transform shift = Transform.CreateTranslation(extraOffset);
                            var shiftedCurves = curves.Select(c => c.CreateTransformed(shift)).ToList();
                            Rebar extraBar = CreateFromSelectedBeamShape(doc, shape, RebarStyle.Standard, type,
                                startDown > 0 || endDown > 0 ? null : startHook,
                                startDown > 0 || endDown > 0 ? null : endHook, beam, f.Width,
                                shiftedCurves, startOrient, endOrient, groupName + " dầm " + beam.Id.Value,
                                allowFreeForm);
                            if (extraBar == null) throw new InvalidOperationException("Revit không tạo được thép dọc.");
                            SetPartition(extraBar, beam.Id);
                        }
                        continue;
                    }
                    try
                    {
                        using (RebarShapeDrivenAccessor accessor = bar.GetShapeDrivenAccessor())
                            accessor.SetLayoutAsFixedNumber(count, maxW - minW, true, true, true);
                        // FixedNumber exposes its count immediately; geometry is regenerated by Revit on commit.
                        if (bar.NumberOfBarPositions != count)
                            throw new InvalidOperationException("Số vị trí sau khi đặt layout không khớp yêu cầu.");
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException("Không thể gom nhóm " + count + " thanh dọc thành Rebar Set: " + ex.Message, ex);
                    }
                }
                SetPartition(bar, beam.Id);
            }
        }

        internal static double CalculateTcvnRequiredAnchorageMm(RebarBarType barType, double concreteRbtMpa,
            double steelRsMpa, double bondEta1, double areaRatio, double alpha)
        {
            if (barType == null)
                throw new InvalidOperationException("Nhập Rbt, Rs, η1, As,cal/As,ef và α dương để tính neo TCVN 5574:2018.");
            double d = UnitUtils.ConvertFromInternalUnits(barType.BarNominalDiameter, UnitTypeId.Millimeters);
            return BeamRebarMath.CalculateTcvnRequiredAnchorageMm(d, concreteRbtMpa, steelRsMpa, bondEta1, areaRatio, alpha);
        }

        private static void CreateSideBars(Document doc, FamilyInstance beam, Frame f, RebarBarType type, RebarShape shape, int count,
            double cover, double tieDia, double bottom, double top, double start, double end,
            double minimumHeightMm, double spacingMm, double anchorageMm)
        {
            double clearHeightMm = UnitUtils.ConvertFromInternalUnits(2 * f.HalfHeight, UnitTypeId.Millimeters);
            if (minimumHeightMm > 0 && clearHeightMm < minimumHeightMm) return;
            double sideInset = cover + tieDia + type.BarNominalDiameter / 2.0;
            double left = f.WidthCenter - f.HalfWidth + sideInset;
            double right = f.WidthCenter + f.HalfWidth - sideInset;
            List<double> heights = BeamRebarMath.CalculateSideBarElevations(bottom, top, type.BarNominalDiameter, spacingMm, count);
            if (right <= left || heights.Count == 0)
                throw new InvalidOperationException("Thép chống phình không vừa chiều rộng hoặc chiều cao tiết diện.");
            double anchorage = UnitUtils.ConvertToInternalUnits(Math.Max(0, anchorageMm), UnitTypeId.Millimeters);
            start = Math.Max(-f.HalfLength + cover, start - anchorage);
            end = Math.Min(f.HalfLength - cover, end + anchorage);
            foreach (double height in heights)
            {
                foreach (double width in new[] { left, right })
                {
                    XYZ a = Point(f, width, height, start), b = Point(f, width, height, end);
                    Rebar bar = CreateFromSelectedBeamShape(doc, shape, RebarStyle.Standard, type, null, null, beam, f.Width,
                        new List<Curve> { Line.CreateBound(a, b) }, RebarHookOrientation.Left, RebarHookOrientation.Right,
                        "Thép chống phình dầm " + beam.Id.Value);
                    if (bar == null) throw new InvalidOperationException("Revit không tạo được thép chống phình.");
                    SetPartition(bar, beam.Id);
                }
            }
        }

        private static RebarShape ShapeForGroup(Options options, string key)
        {
            if (key == "top") return options.TopBarShape;
            if (key == "bottom") return options.BottomBarShape;
            if (key == "top1") return options.TopLayer2Shape;
            if (key == "top2") return options.TopLayer3Shape;
            if (key == "bottom1") return options.BottomLayer2Shape;
            if (key == "bottom2") return options.BottomLayer3Shape;
            return options.TopBarShape;
        }

        private static RebarShape ResolveExistingLongitudinalShape(Document doc, RebarShape preferred,
            RebarStyle expectedStyle, RebarBarType type, XYZ normal, IList<Curve> curves,
            RebarHookType startHook, RebarHookType endHook,
            RebarHookOrientation startOrientation, RebarHookOrientation endOrientation, string groupName)
        {
            if (doc == null || type == null || normal == null || curves == null || curves.Count == 0)
                throw new InvalidOperationException(groupName + ": thiếu hình học/loại thép để nhận diện Shape.");
            bool Matches(RebarShape candidate)
            {
                if (candidate == null || candidate.RebarStyle != expectedStyle) return false;
                try
                {
                    return Rebar.RebarShapeMatchesCurvesAndHooks(candidate, type, normal, curves,
                        startHook, endHook, startOrientation, endOrientation);
                }
                catch (Exception ex)
                {
                    // A malformed project Shape must not block evaluating other
                    // existing candidates, but a failed preflight must never pass.
                    System.Diagnostics.Debug.WriteLine("KStruct Beam Shape " + candidate.Id.Value +
                        " preflight failed: " + ex.Message);
                    return false;
                }
            }

            if (Matches(preferred)) return preferred;
            var matches = new FilteredElementCollector(doc).OfClass(typeof(RebarShape))
                .Cast<RebarShape>()
                .Where(candidate => candidate != null && candidate.RebarStyle == expectedStyle &&
                    (preferred == null || candidate.Id != preferred.Id))
                .Where(Matches).ToList();
            if (matches.Count == 0)
            {
                string original = preferred == null ? "(chưa chọn)" :
                    preferred.Name + " [Id " + preferred.Id.Value + "]";
                throw new InvalidOperationException(groupName + ": không tìm thấy RebarShape " +
                    expectedStyle + " tương thích với đường thép và HookType thực tế. Shape trước đó: " +
                    original + ". Hãy nạp Shape đúng hoặc điều chỉnh hình học.");
            }

            // Every candidate below passed Revit's exact curve/HookType matcher.
            // If the saved/name-suggested Shape was incompatible, choose a stable
            // project-preferred candidate instead of rejecting multiple valid options.
            RebarShape selected = matches
                .OrderByDescending(candidate => BeamRebarShapeSelectionWindow.ScoreShapeName(candidate, expectedStyle))
                .ThenBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(candidate => candidate.Id.Value)
                .First();
            System.Diagnostics.Debug.WriteLine("KStruct Beam Shape " + groupName + ": selected compatible Shape " +
                selected.Name + " [Id " + selected.Id.Value + "] from " + matches.Count + " valid candidates.");
            return selected;
        }

        private static Rebar CreateFromSelectedBeamShape(Document doc, RebarShape shape, RebarStyle expectedStyle,
            RebarBarType type, RebarHookType startHook, RebarHookType endHook, Element host, XYZ normal,
            IList<Curve> curves, RebarHookOrientation startOrientation, RebarHookOrientation endOrientation,
            string groupName, bool allowVaryingSectionFallback = false)
        {
            // Match actual requested curves and HookTypes first. Name or RebarStyle
            // alone cannot tell a straight bar from an L/U/stepped profile.
            // The currently selected Shape has priority only if it truly matches.
            // When multiple candidates pass, use the stable project preference
            // ranking; never create a new Shape or bypass Revit's geometry check.
            try
            {
                shape = ResolveExistingLongitudinalShape(doc, shape, expectedStyle, type,
                    normal, curves, startHook, endHook, startOrientation, endOrientation, groupName);
            }
            catch (InvalidOperationException selectionError)
            {
                // Do not bypass an ambiguous manual choice, malformed input
                // or other preflight failures; only retry a verified zero-match.
                if (!allowVaryingSectionFallback || expectedStyle != RebarStyle.Standard ||
                    !selectionError.Message.Contains("không tìm thấy RebarShape"))
                    throw;
                if (allowVaryingSectionFallback)
                    return CreateNeckedFreeForm(doc, type, host, curves, startHook, endHook,
                        groupName, selectionError);
                // Revit's native existing-shape matcher is the final arbiter of
                // curve topology. Its strict adapter sets
                // createNewShape=false and verifies the returned ShapeId is
                // loaded in the current document.
                Rebar native = ExistingProjectRebar.Create(doc, expectedStyle, type,
                    startHook, endHook, host, normal, curves, startOrientation, endOrientation,
                    groupName + " (thép nhấn tự động)");
                if (native == null || !native.IsRebarShapeDriven() ||
                    native.GetHookTypeId(0) != (startHook?.Id ?? ElementId.InvalidElementId) ||
                    native.GetHookTypeId(1) != (endHook?.Id ?? ElementId.InvalidElementId))
                    throw new InvalidOperationException(groupName +
                        ": Revit không xác nhận ShapeDriven/HookType của thép nhấn. " +
                        selectionError.Message);
                return native;
            }

            Rebar rebar;
            try
            {
                rebar = Rebar.CreateFromCurvesAndShape(doc, shape, type, startHook, endHook, host, normal,
                    curves, startOrientation, endOrientation);
            }
            catch (Exception ex)
            {
                if (allowVaryingSectionFallback && expectedStyle == RebarStyle.Standard)
                    return CreateNeckedFreeForm(doc, type, host, curves, startHook, endHook,
                        groupName, ex);
                throw new InvalidOperationException(groupName + ": Revit không đặt được shape có sẵn \"" +
                    shape.Name + "\" cho loại thép " + type.Name + ". " + ex.Message, ex);
            }
            if (rebar == null || rebar.GetShapeId() != shape.Id)
                throw new InvalidOperationException(groupName + ": Revit trả về shape khác với \"" + shape.Name + "\"; đã hủy tạo thép.");
            if (!rebar.IsRebarShapeDriven())
                throw new InvalidOperationException(groupName + ": Rebar Shape \"" + shape.Name + "\" không tạo đối tượng Shape Driven.");
            ElementId actualStart = rebar.GetHookTypeId(0);
            ElementId actualEnd = rebar.GetHookTypeId(1);
            ElementId expectedStart = startHook?.Id ?? ElementId.InvalidElementId;
            ElementId expectedEnd = endHook?.Id ?? ElementId.InvalidElementId;
            if (actualStart != expectedStart || actualEnd != expectedEnd)
                throw new InvalidOperationException(groupName + ": Hook đầu/cuối sau khi đặt shape \"" + shape.Name +
                    "\" không khớp cấu hình đã chọn.");
            return rebar;
        }

        private static Rebar CreateNeckedFreeForm(Document doc, RebarBarType type, Element host,
            IList<Curve> curves, RebarHookType startHook, RebarHookType endHook, string groupName,
            Exception shapeError)
        {
            if (startHook != null || endHook != null)
                throw new InvalidOperationException(groupName +
                    ": đường thép chuyển tiết diện không khớp Shape có sẵn và FreeForm không giữ HookType; " +
                    "hãy bỏ Hook đầu/cuối hoặc nạp Shape tương thích. " + shapeError.Message, shapeError);
            try
            {
                Rebar freeForm = ExistingProjectRebar.CreateFreeForm(doc, type, host, curves,
                    groupName + " (FreeForm chuyển tiết diện)");
                if (freeForm == null || freeForm.IsRebarShapeDriven())
                    throw new InvalidOperationException("Revit không trả về một thanh FreeForm hợp lệ.");
                return freeForm;
            }
            catch (Exception freeFormError)
            {
                throw new InvalidOperationException(groupName +
                    ": không tạo được Shape có sẵn hay FreeForm cho đường thép chuyển tiết diện. Shape: " +
                    shapeError.Message + " FreeForm: " + freeFormError.Message, freeFormError);
            }
        }

        internal static Rebar CreateBeamStirrupFromShape(Document doc, Options options, FamilyInstance beam,
            XYZ basePoint, XYZ widthVector, XYZ heightVector, string description)
        {
            RebarShape shape = options.TieShape;
            if (shape == null || shape.RebarStyle != RebarStyle.StirrupTie)
                throw new InvalidOperationException(description + ": cần chọn Rebar Shape có sẵn thuộc style StirrupTie.");
            Rebar rebar = null;
            string step = "CreateFromRebarShape";
            try
            {
                try
                {
                    rebar = Rebar.CreateFromRebarShape(doc, shape, options.TieType, beam, basePoint, widthVector, heightVector);
                    if (rebar == null) throw new InvalidOperationException("Revit không tạo đối tượng Rebar.");
                    doc.Regenerate();
                    if (rebar.GetShapeId() != shape.Id || !rebar.IsRebarShapeDriven())
                        throw new InvalidOperationException("Đối tượng trả về không giữ ShapeId đã chọn hoặc không phải Shape Driven.");
                    step = "ScaleToBox";
                    using (RebarShapeDrivenAccessor accessor = rebar.GetShapeDrivenAccessor())
                        accessor.ScaleToBox(basePoint, widthVector, heightVector);
                }
                catch (Autodesk.Revit.Exceptions.InternalException)
                {
                    // Revit 2024 can throw InternalException when instantiating/scaling certain StirrupTie
                    // shapes (e.g. BS_M_T1). Fall back to explicit closed curves so hooks turn inward.
                    if (rebar != null) { try { doc.Delete(rebar.Id); } catch { } rebar = null; }
                    step = "CreateFromCurves (fallback)";
                    XYZ p0 = basePoint;
                    XYZ p1 = basePoint + widthVector;
                    XYZ p2 = basePoint + widthVector + heightVector;
                    XYZ p3 = basePoint + heightVector;
                    XYZ normal = widthVector.CrossProduct(heightVector).Normalize();
                    var curves = new List<Curve>
                    {
                        Line.CreateBound(p0, p1),
                        Line.CreateBound(p1, p2),
                        Line.CreateBound(p2, p3),
                        Line.CreateBound(p3, p0)
                    };
                    rebar = ExistingProjectRebar.Create(doc, RebarStyle.StirrupTie, options.TieType,
                        options.TieStartHook, options.TieEndHook, beam, normal, curves,
                        RebarHookOrientation.Left, RebarHookOrientation.Left, description);
                    if (rebar == null || !rebar.IsRebarShapeDriven())
                        throw new InvalidOperationException("Revit không tạo được đai từ đường biên kín.");
                    doc.Regenerate();
                    ValidateStirrupEnvelope(rebar, basePoint, widthVector, heightVector, description, shape);
                    return rebar;
                }

                if (options.TieStartHook != null)
                {
                    step = "SetHookTypeId(0)";
                    if (options.TieStartHook.Style != RebarStyle.StirrupTie ||
                        !options.TieType.GetHookPermission(options.TieStartHook.Id) ||
                        !rebar.CanUseHookType(options.TieStartHook.Id))
                        throw new InvalidOperationException("Hook đầu \"" + options.TieStartHook.Name + "\" không tương thích với loại thép/shape đã chọn.");
                    rebar.SetHookTypeId(0, options.TieStartHook.Id);
                    if (!rebar.HookAngleMatchesRebarShapeDefinition(0, options.TieStartHook.Id))
                        throw new InvalidOperationException("Góc Hook đầu \"" + options.TieStartHook.Name + "\" không khớp định nghĩa shape đai.");
                }
                if (options.TieEndHook != null)
                {
                    step = "SetHookTypeId(1)";
                    if (options.TieEndHook.Style != RebarStyle.StirrupTie ||
                        !options.TieType.GetHookPermission(options.TieEndHook.Id) ||
                        !rebar.CanUseHookType(options.TieEndHook.Id))
                        throw new InvalidOperationException("Hook cuối \"" + options.TieEndHook.Name + "\" không tương thích với loại thép/shape đã chọn.");
                    rebar.SetHookTypeId(1, options.TieEndHook.Id);
                    if (!rebar.HookAngleMatchesRebarShapeDefinition(1, options.TieEndHook.Id))
                        throw new InvalidOperationException("Góc Hook cuối \"" + options.TieEndHook.Name + "\" không khớp định nghĩa shape đai.");
                }
                step = "Regenerate";
                doc.Regenerate();

                if (rebar.GetShapeId() != shape.Id || rebar.GetHookTypeId(0) != (options.TieStartHook?.Id ?? ElementId.InvalidElementId) ||
                    rebar.GetHookTypeId(1) != (options.TieEndHook?.Id ?? ElementId.InvalidElementId))
                    throw new InvalidOperationException("ShapeId hoặc HookTypeId thực tế không khớp lựa chọn.");
                step = "ValidateStirrupEnvelope";
                ValidateStirrupEnvelope(rebar, basePoint, widthVector, heightVector, description, shape);
                return rebar;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(description + ": không đặt được shape đai có sẵn \"" +
                    (shape?.Name ?? "(chưa chọn)") + "\" [bước " + step + "] với HookType đầu/cuối " +
                    (options.TieStartHook?.Name ?? "không chọn") + " / " +
                    (options.TieEndHook?.Name ?? "không chọn") + ". " + ex.Message, ex);
            }
        }

        private static void ValidateStirrupEnvelope(Rebar rebar, XYZ basePoint, XYZ widthVector,
            XYZ heightVector, string description, RebarShape shape)
        {
            IList<Curve> curves = rebar.GetCenterlineCurves(false, false, false, MultiplanarOption.IncludeOnlyPlanarCurves, 0);
            if (curves == null || curves.Count == 0)
                throw new InvalidOperationException(description + ": shape \"" + shape.Name + "\" trả về hình học rỗng.");
            var points = curves.SelectMany(curve => curve.Tessellate()).ToList();
            if (points.Count < 4)
                throw new InvalidOperationException(description + ": shape \"" + shape.Name + "\" không tạo đủ cạnh đai.");
            XYZ widthAxis = widthVector.Normalize(), heightAxis = heightVector.Normalize();
            double width = points.Max(point => (point - basePoint).DotProduct(widthAxis)) -
                points.Min(point => (point - basePoint).DotProduct(widthAxis));
            double height = points.Max(point => (point - basePoint).DotProduct(heightAxis)) -
                points.Min(point => (point - basePoint).DotProduct(heightAxis));
            double tolerance = Math.Max(rebar.Document.Application.ShortCurveTolerance * 4,
                rebar.GetBendData().BarModelDiameter * 4);
            if (Math.Abs(width - widthVector.GetLength()) > tolerance ||
                Math.Abs(height - heightVector.GetLength()) > tolerance)
                throw new InvalidOperationException(description + ": kích thước thực của shape \"" + shape.Name +
                    "\" (" + UnitUtils.ConvertFromInternalUnits(width, UnitTypeId.Millimeters).ToString("0.#") +
                    " × " + UnitUtils.ConvertFromInternalUnits(height, UnitTypeId.Millimeters).ToString("0.#") +
                    " mm) không khớp khung yêu cầu.");
        }

        private static void ValidateRequiredShapes(Options options)
        {
            if (options.TieShape == null)
                throw new InvalidOperationException("Project chưa có Rebar Shape style StirrupTie cho đai. Nạp shape đai có sẵn rồi chạy lại; lệnh không tự sinh shape.");
            ValidateShapeStyle(options.TieShape, RebarStyle.StirrupTie, "đai");
            // Longitudinal shapes are optional here: when null, the real curves and hooks
            // select an existing project Shape at creation time (ResolveExistingLongitudinalShape).
            foreach (var group in new[]
            {
                Tuple.Create("thép chủ trên", options.TopCount, options.TopBarShape),
                Tuple.Create("thép chủ dưới", options.BottomCount, options.BottomBarShape),
                Tuple.Create("thép gia cường trên lớp 2", options.TopLayer2Count, options.TopLayer2Shape),
                Tuple.Create("thép gia cường trên lớp 3", options.TopLayer3Count, options.TopLayer3Shape),
                Tuple.Create("thép gia cường dưới lớp 2", options.BottomLayer2Count, options.BottomLayer2Shape),
                Tuple.Create("thép gia cường dưới lớp 3", options.BottomLayer3Count, options.BottomLayer3Shape),
                Tuple.Create("thép chống phình", options.SideBarCount, options.SideBarShape)
            })
                if (group.Item2 > 0 && group.Item3 != null) ValidateShapeStyle(group.Item3, RebarStyle.Standard, group.Item1);
        }

        private static void ValidateShapeStyle(RebarShape shape, RebarStyle style, string group)
        {
            if (shape == null || shape.RebarStyle != style)
                throw new InvalidOperationException("Rebar Shape nhóm " + group + " không hợp lệ; cần shape style " + style + ".");
        }

        internal static void FillMissingShapesFromSavedSettings(Document doc, Options options)
        {
            var types = new FilteredElementCollector(doc).OfClass(typeof(RebarBarType)).Cast<RebarBarType>().ToList();
            var hooks = new FilteredElementCollector(doc).OfClass(typeof(RebarHookType)).Cast<RebarHookType>().ToList();
            Options saved = LoadSettings(doc, types, hooks);
            if (saved == null) return;
            options.TieShape = options.TieShape ?? saved.TieShape;
            options.TieStartHook = options.TieStartHook ?? saved.TieStartHook;
            options.TieEndHook = options.TieEndHook ?? saved.TieEndHook;
            options.TopBarShape = options.TopBarShape ?? saved.TopBarShape;
            options.BottomBarShape = options.BottomBarShape ?? saved.BottomBarShape;
            options.TopLayer2Shape = options.TopLayer2Shape ?? saved.TopLayer2Shape;
            options.TopLayer3Shape = options.TopLayer3Shape ?? saved.TopLayer3Shape;
            options.BottomLayer2Shape = options.BottomLayer2Shape ?? saved.BottomLayer2Shape;
            options.BottomLayer3Shape = options.BottomLayer3Shape ?? saved.BottomLayer3Shape;
            options.SideBarShape = options.SideBarShape ?? saved.SideBarShape;
        }

        private static XYZ Point(Frame f, double width, double height, double station) =>
            f.Origin + f.Width * width + f.Up * height + f.Axis * station;

        private static void SetPartition(Rebar rebar, ElementId beamId)
        {
            BeamRebarLifecycleStore.TagManagedBar(rebar, "KSTR_BEAM_" + beamId.Value, beamId);
        }

        internal static Options ChooseOptions(IntPtr owner, IList<RebarBarType> types, IList<RebarHookType> hookTypes,
            Options defaults, bool settingsOnly, string titleOverride = null, Document doc = null)
        {
            if (doc != null && defaults != null && defaults.ProjectBreakLines == null)
            {
                defaults.ProjectBreakLines = SDK_HD.KStruct.RevitPreview.RevitProjectBreakLineCatalog.Read(doc);
                if (string.IsNullOrWhiteSpace(defaults.SelectedBreakLineLabel))
                    defaults.SelectedBreakLineLabel = defaults.ProjectBreakLines.DefaultLabel;
            }
            Options options = BeamRebarEditorWindow.ShowQuick(owner, types, hookTypes, defaults, settingsOnly, titleOverride);
            return options == null || doc == null ? options : BeamRebarShapeSelectionWindow.AutoAssign(doc, options);
#pragma warning disable CS0162
            List<BarChoice> choices = types.Select(t => new BarChoice(t)).ToList();
            int mainIndex = defaults == null ? 0 : choices.FindIndex(c => c.Type.Id == defaults.MainType.Id);
            int topIndex = defaults == null ? mainIndex : choices.FindIndex(c => c.Type.Id == (defaults.TopType ?? defaults.MainType).Id);
            int bottomIndex = defaults == null ? mainIndex : choices.FindIndex(c => c.Type.Id == (defaults.BottomType ?? defaults.MainType).Id);
            int tieIndex = defaults == null ? Math.Min(1, choices.Count - 1) : choices.FindIndex(c => c.Type.Id == defaults.TieType.Id);
            if (mainIndex < 0) mainIndex = 0;
            if (topIndex < 0) topIndex = mainIndex;
            if (bottomIndex < 0) bottomIndex = mainIndex;
            if (tieIndex < 0) tieIndex = Math.Min(1, choices.Count - 1);
            var window = new Window
            {
                Title = titleOverride ?? (settingsOnly ? "Cài đặt cốt thép dầm - KStruct" : "Cốt thép dầm thẳng - KStruct"),
                Width = 430,
                Height = 620,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.ToolWindow,
                ShowInTaskbar = false
            };
            var root = new StackPanel { Margin = new Thickness(12) };
            var topCombo = AddType(root, "Thép chủ trên:", choices, topIndex);
            var bottomCombo = AddType(root, "Thép chủ dưới:", choices, bottomIndex);
            List<HookChoice> hookChoices = new[] { new HookChoice(null) }.Concat((hookTypes ?? new List<RebarHookType>()).Select(t => new HookChoice(t))).ToList();
            var topStartHookCombo = AddHookType(root, "Móc đầu trái thép trên:", hookChoices, defaults?.TopStartHook);
            var topEndHookCombo = AddHookType(root, "Móc đầu phải thép trên:", hookChoices, defaults?.TopEndHook);
            var bottomStartHookCombo = AddHookType(root, "Móc đầu trái thép dưới:", hookChoices, defaults?.BottomStartHook);
            var bottomEndHookCombo = AddHookType(root, "Móc đầu phải thép dưới:", hookChoices, defaults?.BottomEndHook);
            var tieCombo = AddType(root, "Đai:", choices, tieIndex);
            var topBox = AddInput(root, "Số thanh lớp trên:", defaults == null ? "2" : defaults.TopCount.ToString());
            var bottomBox = AddInput(root, "Số thanh lớp dưới:", defaults == null ? "2" : defaults.BottomCount.ToString());
            var topLayer2Box = AddInput(root, "Số thanh lớp trên thứ hai (0 = tắt):", defaults == null ? "0" : defaults.TopLayer2Count.ToString());
            int topLayerTypeIndex = defaults == null ? topIndex : choices.FindIndex(choice => choice.Type.Id == (defaults.TopLayer2Type ?? defaults.TopType ?? defaults.MainType).Id);
            if (topLayerTypeIndex < 0) topLayerTypeIndex = mainIndex;
            var topLayerTypeCombo = AddType(root, "Loại thép lớp trên thứ hai:", choices, topLayerTypeIndex);
            var bottomLayer2Box = AddInput(root, "Số thanh lớp dưới thứ hai (0 = tắt):", defaults == null ? "0" : defaults.BottomLayer2Count.ToString());
            int bottomLayerTypeIndex = defaults == null ? bottomIndex : choices.FindIndex(choice => choice.Type.Id == (defaults.BottomLayer2Type ?? defaults.BottomType ?? defaults.MainType).Id);
            if (bottomLayerTypeIndex < 0) bottomLayerTypeIndex = mainIndex;
            var bottomLayerTypeCombo = AddType(root, "Loại thép lớp dưới thứ hai:", choices, bottomLayerTypeIndex);
            var layerSpacingBox = AddInput(root, "Khoảng hở giữa hai lớp dọc (mm):", defaults == null ? "30" : (defaults.LongitudinalLayerSpacingMm > 0 ? defaults.LongitudinalLayerSpacingMm : 30).ToString());
            var coverBox = AddInput(root, "Lớp bảo vệ (mm):", defaults == null ? "30" : defaults.CoverMm.ToString());
            var spacingBox = AddInput(root, "Bước đai tối đa (mm):", defaults == null ? "150" : defaults.TieSpacingMm.ToString());
            var zonedBox = new CheckBox { Content = "Chia bước đai vùng đầu / vùng giữa", IsChecked = defaults != null && defaults.UseZonedTies, Margin = new Thickness(0, 3, 0, 2) };
            root.Children.Add(zonedBox);
            var zoneLengthBox = AddInput(root, "Chiều dài mỗi vùng đầu đai (mm):", defaults == null ? "600" : (defaults.TieEndZoneLengthMm > 0 ? defaults.TieEndZoneLengthMm : 600).ToString());
            var endSpacingBox = AddInput(root, "Bước đai vùng đầu (mm):", defaults == null ? "100" : (defaults.TieEndSpacingMm > 0 ? defaults.TieEndSpacingMm : defaults.TieSpacingMm).ToString());
            var middleSpacingBox = AddInput(root, "Bước đai vùng giữa (mm):", defaults == null ? "150" : (defaults.TieMiddleSpacingMm > 0 ? defaults.TieMiddleSpacingMm : defaults.TieSpacingMm).ToString());
            zoneLengthBox.IsEnabled = endSpacingBox.IsEnabled = middleSpacingBox.IsEnabled = zonedBox.IsChecked == true;
            zonedBox.Checked += (sender, args) => zoneLengthBox.IsEnabled = endSpacingBox.IsEnabled = middleSpacingBox.IsEnabled = true;
            zonedBox.Unchecked += (sender, args) => zoneLengthBox.IsEnabled = endSpacingBox.IsEnabled = middleSpacingBox.IsEnabled = false;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            var ok = new Button { Content = settingsOnly ? "Lưu cài đặt" : "Tạo thép", Width = 92, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Hủy", Width = 72, IsCancel = true };
            ok.Click += (sender, args) =>
            {
                int top, bottom, topLayer2, bottomLayer2;
                double cover, spacing, zoneLength, endSpacing, middleSpacing, layerSpacing;
                if (topCombo.SelectedItem == null || bottomCombo.SelectedItem == null || tieCombo.SelectedItem == null ||
                    topLayerTypeCombo.SelectedItem == null || bottomLayerTypeCombo.SelectedItem == null ||
                    !int.TryParse(topBox.Text, out top) || top < 1 || top > 12 ||
                    !int.TryParse(bottomBox.Text, out bottom) || bottom < 1 || bottom > 12 ||
                    !int.TryParse(topLayer2Box.Text, out topLayer2) || topLayer2 < 0 || topLayer2 > 12 ||
                    !int.TryParse(bottomLayer2Box.Text, out bottomLayer2) || bottomLayer2 < 0 || bottomLayer2 > 12 ||
                    !double.TryParse(layerSpacingBox.Text, out layerSpacing) || layerSpacing <= 0 ||
                    !double.TryParse(coverBox.Text, out cover) || cover <= 0 ||
                    !double.TryParse(spacingBox.Text, out spacing) || spacing <= 0 ||
                    !double.TryParse(zoneLengthBox.Text, out zoneLength) || zoneLength <= 0 ||
                    !double.TryParse(endSpacingBox.Text, out endSpacing) || endSpacing <= 0 ||
                    !double.TryParse(middleSpacingBox.Text, out middleSpacing) || middleSpacing <= 0)
                {
                    TaskDialog.Show("KStruct - Cốt thép dầm", "Số thanh chính phải từ 1 đến 12; số thanh lớp phụ từ 0 đến 12; cover, khoảng hở lớp và bước đai phải lớn hơn 0.");
                    return;
                }
                window.DialogResult = true;
            };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            root.Children.Add(buttons);
            window.Content = new ScrollViewer
            {
                Content = root,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            new WindowInteropHelper(window).Owner = owner;
            if (window.ShowDialog() != true) return null;
            return new Options
            {
                MainType = ((BarChoice)topCombo.SelectedItem).Type,
                TopType = ((BarChoice)topCombo.SelectedItem).Type,
                BottomType = ((BarChoice)bottomCombo.SelectedItem).Type,
                TopStartHook = ((HookChoice)topStartHookCombo.SelectedItem).Type,
                TopEndHook = ((HookChoice)topEndHookCombo.SelectedItem).Type,
                BottomStartHook = ((HookChoice)bottomStartHookCombo.SelectedItem).Type,
                BottomEndHook = ((HookChoice)bottomEndHookCombo.SelectedItem).Type,
                TieType = ((BarChoice)tieCombo.SelectedItem).Type,
                TopCount = int.Parse(topBox.Text), BottomCount = int.Parse(bottomBox.Text),
                TopLayer2Count = int.Parse(topLayer2Box.Text), BottomLayer2Count = int.Parse(bottomLayer2Box.Text),
                TopLayer2Type = ((BarChoice)topLayerTypeCombo.SelectedItem).Type,
                BottomLayer2Type = ((BarChoice)bottomLayerTypeCombo.SelectedItem).Type,
                LongitudinalLayerSpacingMm = double.Parse(layerSpacingBox.Text),
                CoverMm = double.Parse(coverBox.Text), TieSpacingMm = double.Parse(spacingBox.Text),
                UseZonedTies = zonedBox.IsChecked == true, TieEndZoneLengthMm = double.Parse(zoneLengthBox.Text),
                TieEndSpacingMm = double.Parse(endSpacingBox.Text), TieMiddleSpacingMm = double.Parse(middleSpacingBox.Text)
            };
#pragma warning restore CS0162
        }

        internal static Options LoadSettings(Document doc, IList<RebarBarType> types, IList<RebarHookType> hookTypes)
        {
            string path = SettingsPath(doc);
            if (!File.Exists(path)) return null;
            try
            {
                BeamRebarSettingsFile saved;
                using (var input = File.OpenRead(path))
                    saved = (BeamRebarSettingsFile)new XmlSerializer(typeof(BeamRebarSettingsFile)).Deserialize(input);
                RebarBarType main = types.FirstOrDefault(t => t.Name == saved.MainTypeName);
                RebarBarType tie = types.FirstOrDefault(t => t.Name == saved.TieTypeName);
                RebarBarType top = string.IsNullOrWhiteSpace(saved.TopTypeName) ? main : types.FirstOrDefault(t => t.Name == saved.TopTypeName);
                RebarBarType bottom = string.IsNullOrWhiteSpace(saved.BottomTypeName) ? main : types.FirstOrDefault(t => t.Name == saved.BottomTypeName);
                RebarBarType topLayer = string.IsNullOrWhiteSpace(saved.TopLayer2TypeName) ? top : types.FirstOrDefault(t => t.Name == saved.TopLayer2TypeName);
                RebarBarType bottomLayer = string.IsNullOrWhiteSpace(saved.BottomLayer2TypeName) ? bottom : types.FirstOrDefault(t => t.Name == saved.BottomLayer2TypeName);
                RebarBarType topLayer3 = string.IsNullOrWhiteSpace(saved.TopLayer3TypeName) ? topLayer : types.FirstOrDefault(t => t.Name == saved.TopLayer3TypeName);
                RebarBarType bottomLayer3 = string.IsNullOrWhiteSpace(saved.BottomLayer3TypeName) ? bottomLayer : types.FirstOrDefault(t => t.Name == saved.BottomLayer3TypeName);
                RebarBarType sideBarType = string.IsNullOrWhiteSpace(saved.SideBarTypeName) ? top : types.FirstOrDefault(t => t.Name == saved.SideBarTypeName);
                RebarHookType topStartHook = ResolveHook(hookTypes, saved.TopStartHookTypeName);
                RebarHookType topEndHook = ResolveHook(hookTypes, saved.TopEndHookTypeName);
                RebarHookType bottomStartHook = ResolveHook(hookTypes, saved.BottomStartHookTypeName);
                RebarHookType bottomEndHook = ResolveHook(hookTypes, saved.BottomEndHookTypeName);
                RebarShape tieShape = ResolveShape(doc, saved.TieShapeUniqueId, RebarStyle.StirrupTie);
                RebarShape topBarShape = ResolveShape(doc, saved.TopBarShapeUniqueId, RebarStyle.Standard);
                RebarShape bottomBarShape = ResolveShape(doc, saved.BottomBarShapeUniqueId, RebarStyle.Standard);
                RebarShape topLayer2Shape = ResolveShape(doc, saved.TopLayer2ShapeUniqueId, RebarStyle.Standard);
                RebarShape topLayer3Shape = ResolveShape(doc, saved.TopLayer3ShapeUniqueId, RebarStyle.Standard);
                RebarShape bottomLayer2Shape = ResolveShape(doc, saved.BottomLayer2ShapeUniqueId, RebarStyle.Standard);
                RebarShape bottomLayer3Shape = ResolveShape(doc, saved.BottomLayer3ShapeUniqueId, RebarStyle.Standard);
                RebarShape sideBarShape = ResolveShape(doc, saved.SideBarShapeUniqueId, RebarStyle.Standard);
                RebarHookType tieStartHook = ResolveHookByUniqueId(hookTypes, saved.TieStartHookUniqueId);
                RebarHookType tieEndHook = ResolveHookByUniqueId(hookTypes, saved.TieEndHookUniqueId);
                if (HasMissingShape(doc, saved.TieShapeUniqueId, tieShape) ||
                    HasMissingShape(doc, saved.TopBarShapeUniqueId, topBarShape) ||
                    HasMissingShape(doc, saved.BottomBarShapeUniqueId, bottomBarShape) ||
                    HasMissingShape(doc, saved.TopLayer2ShapeUniqueId, topLayer2Shape) ||
                    HasMissingShape(doc, saved.TopLayer3ShapeUniqueId, topLayer3Shape) ||
                    HasMissingShape(doc, saved.BottomLayer2ShapeUniqueId, bottomLayer2Shape) ||
                    HasMissingShape(doc, saved.BottomLayer3ShapeUniqueId, bottomLayer3Shape) ||
                    HasMissingShape(doc, saved.SideBarShapeUniqueId, sideBarShape) ||
                    HasMissingHookId(hookTypes, saved.TieStartHookUniqueId, tieStartHook) ||
                    HasMissingHookId(hookTypes, saved.TieEndHookUniqueId, tieEndHook)) return null;
                if (HasMissingHook(hookTypes, saved.TopStartHookTypeName, topStartHook) || HasMissingHook(hookTypes, saved.TopEndHookTypeName, topEndHook) ||
                    HasMissingHook(hookTypes, saved.BottomStartHookTypeName, bottomStartHook) || HasMissingHook(hookTypes, saved.BottomEndHookTypeName, bottomEndHook)) return null;
                if (topLayer == null && saved.TopLayer2Count == 0) topLayer = top;
                if (bottomLayer == null && saved.BottomLayer2Count == 0) bottomLayer = bottom;
                if (topLayer3 == null && saved.TopLayer3Count == 0) topLayer3 = topLayer;
                if (bottomLayer3 == null && saved.BottomLayer3Count == 0) bottomLayer3 = bottomLayer;
                var detailedBars = new List<DetailedBarSpec>();
                foreach (BeamRebarDetailedBarSettings item in saved.DetailedBars ?? new List<BeamRebarDetailedBarSettings>())
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Key) || item.Count < 1) continue;
                    RebarBarType itemType = string.IsNullOrWhiteSpace(item.TypeName) ? null : types.FirstOrDefault(t => string.Equals(t.Name, item.TypeName, StringComparison.OrdinalIgnoreCase));
                    if (itemType == null)
                    {
                        if (item.Key == "top") itemType = top;
                        else if (item.Key == "bottom") itemType = bottom;
                        else if (item.Key == "top1") itemType = topLayer;
                        else if (item.Key == "top2") itemType = topLayer3;
                        else if (item.Key == "bottom1") itemType = bottomLayer;
                        else if (item.Key == "bottom2") itemType = bottomLayer3;
                    }
                    if (itemType == null) continue;
                    RebarHookType itemStartHook = ResolveHook(hookTypes, item.StartHookTypeName);
                    RebarHookType itemEndHook = ResolveHook(hookTypes, item.EndHookTypeName);
                    if (HasMissingHook(hookTypes, item.StartHookTypeName, itemStartHook) || HasMissingHook(hookTypes, item.EndHookTypeName, itemEndHook)) continue;
                    detailedBars.Add(new DetailedBarSpec { Key = item.Key, Count = item.Count, BarIndex = item.BarIndex, BarGroupCount = item.BarGroupCount,
                        Type = itemType, IsTop = item.Key.StartsWith("top", StringComparison.Ordinal), StartMm = item.StartMm, EndMm = item.EndMm, HookDownMm = item.HookDownMm,
                        SectionPosition = item.SectionPosition > 0 ? item.SectionPosition : 1, LeftHookMm = item.LeftHookMm, RightHookMm = item.RightHookMm,
                        StartPointIndex = item.StartPointIndex, EndPointIndex = item.EndPointIndex, LeftRatio = item.LeftRatio, RightRatio = item.RightRatio,
                        StartHook = itemStartHook, EndHook = itemEndHook });
                }
                if (main == null || tie == null || saved.TopCount < 1 || saved.TopCount > 12 ||
                    saved.BottomCount < 1 || saved.BottomCount > 12 || saved.TopLayer2Count < 0 || saved.TopLayer2Count > 12 ||
                    saved.BottomLayer2Count < 0 || saved.BottomLayer2Count > 12 || saved.TopLayer3Count < 0 || saved.TopLayer3Count > 12 ||
                    saved.BottomLayer3Count < 0 || saved.BottomLayer3Count > 12 || top == null || bottom == null || topLayer == null || bottomLayer == null || topLayer3 == null || bottomLayer3 == null ||
                    saved.CoverMm <= 0 || saved.TieSpacingMm <= 0)
                    return null;
                return new Options
                {
                    MainType = top, TopType = top, BottomType = bottom, TieType = tie, TopCount = saved.TopCount, BottomCount = saved.BottomCount,
                    TopLayer2Count = Math.Max(0, saved.TopLayer2Count), BottomLayer2Count = Math.Max(0, saved.BottomLayer2Count),
                    TopLayer3Count = Math.Max(0, saved.TopLayer3Count), BottomLayer3Count = Math.Max(0, saved.BottomLayer3Count),
                    TopLayer2Type = topLayer, BottomLayer2Type = bottomLayer,
                    TopLayer3Type = topLayer3, BottomLayer3Type = bottomLayer3,
                    TieShape = tieShape, TopBarShape = topBarShape, BottomBarShape = bottomBarShape,
                    TieStartHook = tieStartHook, TieEndHook = tieEndHook,
                    TopLayer2Shape = topLayer2Shape, TopLayer3Shape = topLayer3Shape,
                    BottomLayer2Shape = bottomLayer2Shape, BottomLayer3Shape = bottomLayer3Shape,
                    SideBarShape = sideBarShape,
                    SideBarCount = Math.Max(0, saved.SideBarCount), SideBarType = sideBarType ?? top,
                    TopStartHook = topStartHook, TopEndHook = topEndHook, BottomStartHook = bottomStartHook, BottomEndHook = bottomEndHook,
                    LongitudinalLayerSpacingMm = saved.LongitudinalLayerSpacingMm > 0 ? saved.LongitudinalLayerSpacingMm : 30,
                    CoverMm = saved.CoverMm, TieSpacingMm = saved.TieSpacingMm,
                    UseZonedTies = saved.UseZonedTies,
                    TieEndZoneLengthMm = saved.TieEndZoneLengthMm > 0 ? saved.TieEndZoneLengthMm : 600,
                    TieEndSpacingMm = saved.TieEndSpacingMm > 0 ? saved.TieEndSpacingMm : saved.TieSpacingMm,
                    TieMiddleSpacingMm = saved.TieMiddleSpacingMm > 0 ? saved.TieMiddleSpacingMm : saved.TieSpacingMm,
                    StirrupSupportOffsetMm = saved.StirrupSupportOffsetMm > 0 ? saved.StirrupSupportOffsetMm : 50,
                    SideBarMinimumHeightMm = saved.SideBarMinimumHeightMm > 0 ? saved.SideBarMinimumHeightMm : 700,
                    SideBarSpacingMm = saved.SideBarSpacingMm > 0 ? saved.SideBarSpacingMm : 400,
                    SideBarAnchorageMm = saved.SideBarAnchorageMm > 0 ? saved.SideBarAnchorageMm : 100,
                    TcvnCutoffEnabled = saved.TcvnCutoffEnabled,
                    TcvnConcreteRbtMpa = Math.Max(0,saved.TcvnConcreteRbtMpa), TcvnSteelRsMpa = Math.Max(0,saved.TcvnSteelRsMpa),
                    TcvnBondEta1 = saved.TcvnBondEta1 > 0 ? saved.TcvnBondEta1 : 2.5,
                    TcvnAreaRatio = saved.TcvnAreaRatio > 0 ? saved.TcvnAreaRatio : 1.0, TcvnAlpha = saved.TcvnAlpha > 0 ? saved.TcvnAlpha : 1.0,
                    DetailedBars = detailedBars,
                    DeletedReinforcementRanges = saved.DeletedReinforcementRanges ?? new List<string>()
                };
            }
            catch { return null; }
        }

        internal static void SaveSettings(Document doc, Options options)
        {
            string path = SettingsPath(doc);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var saved = new BeamRebarSettingsFile
            {
                DeletedReinforcementRanges = options.DeletedReinforcementRanges,
                MainTypeName = (options.TopType ?? options.MainType).Name,
                TopTypeName = (options.TopType ?? options.MainType).Name,
                BottomTypeName = (options.BottomType ?? options.MainType).Name,
                TopStartHookTypeName = options.TopStartHook?.Name,
                TopEndHookTypeName = options.TopEndHook?.Name,
                BottomStartHookTypeName = options.BottomStartHook?.Name,
                BottomEndHookTypeName = options.BottomEndHook?.Name,
                TieTypeName = options.TieType.Name,
                TieShapeUniqueId = options.TieShape?.UniqueId,
                TieStartHookUniqueId = options.TieStartHook?.UniqueId,
                TieEndHookUniqueId = options.TieEndHook?.UniqueId,
                TopBarShapeUniqueId = options.TopBarShape?.UniqueId,
                BottomBarShapeUniqueId = options.BottomBarShape?.UniqueId,
                TopLayer2ShapeUniqueId = options.TopLayer2Shape?.UniqueId,
                TopLayer3ShapeUniqueId = options.TopLayer3Shape?.UniqueId,
                BottomLayer2ShapeUniqueId = options.BottomLayer2Shape?.UniqueId,
                BottomLayer3ShapeUniqueId = options.BottomLayer3Shape?.UniqueId,
                SideBarShapeUniqueId = options.SideBarShape?.UniqueId,
                TopCount = options.TopCount,
                BottomCount = options.BottomCount,
                TopLayer2Count = options.TopLayer2Count,
                BottomLayer2Count = options.BottomLayer2Count,
                TopLayer3Count = options.TopLayer3Count,
                BottomLayer3Count = options.BottomLayer3Count,
                TopLayer2TypeName = options.TopLayer2Type?.Name ?? (options.MainType ?? options.TopType)?.Name,
                BottomLayer2TypeName = options.BottomLayer2Type?.Name ?? (options.MainType ?? options.BottomType)?.Name,
                TopLayer3TypeName = options.TopLayer3Type?.Name ?? options.TopLayer2Type?.Name ?? (options.MainType ?? options.TopType)?.Name,
                BottomLayer3TypeName = options.BottomLayer3Type?.Name ?? options.BottomLayer2Type?.Name ?? (options.MainType ?? options.BottomType)?.Name,
                SideBarCount = options.SideBarCount,
                SideBarTypeName = options.SideBarType?.Name ?? (options.MainType ?? options.TopType)?.Name,
                LongitudinalLayerSpacingMm = options.LongitudinalLayerSpacingMm,
                CoverMm = options.CoverMm,
                TieSpacingMm = options.TieSpacingMm,
                UseZonedTies = options.UseZonedTies,
                TieEndZoneLengthMm = options.TieEndZoneLengthMm,
                TieEndSpacingMm = options.TieEndSpacingMm,
                TieMiddleSpacingMm = options.TieMiddleSpacingMm,
                StirrupSupportOffsetMm = options.StirrupSupportOffsetMm,
                SideBarMinimumHeightMm = options.SideBarMinimumHeightMm,
                SideBarSpacingMm = options.SideBarSpacingMm,
                SideBarAnchorageMm = options.SideBarAnchorageMm,
                TcvnCutoffEnabled = options.TcvnCutoffEnabled,
                TcvnConcreteRbtMpa = options.TcvnConcreteRbtMpa,
                TcvnSteelRsMpa = options.TcvnSteelRsMpa,
                TcvnBondEta1 = options.TcvnBondEta1,
                TcvnAreaRatio = options.TcvnAreaRatio,
                TcvnAlpha = options.TcvnAlpha,
                DetailedBars = RemoveExactDuplicateDetailedBars(options.DetailedBars).Select(bar => new BeamRebarDetailedBarSettings
                {
                    Key = bar.Key, TypeName = bar.Type?.Name, Count = bar.Count, BarIndex = bar.BarIndex, BarGroupCount = bar.BarGroupCount,
                    StartMm = bar.StartMm, EndMm = bar.EndMm, SectionPosition = bar.SectionPosition, LeftHookMm = bar.LeftHookMm, RightHookMm = bar.RightHookMm, HookDownMm = bar.HookDownMm,
                    StartPointIndex = bar.StartPointIndex, EndPointIndex = bar.EndPointIndex, LeftRatio = bar.LeftRatio, RightRatio = bar.RightRatio,
                    StartHookTypeName = bar.StartHook?.Name, EndHookTypeName = bar.EndHook?.Name
                }).ToList()
            };
            string temporary = path + ".tmp";
            using (var output = File.Create(temporary))
                new XmlSerializer(typeof(BeamRebarSettingsFile)).Serialize(output, saved);
            File.Copy(temporary, path, true);
            File.Delete(temporary);
        }

        private static string SettingsPath(Document doc)
        {
            string key = doc.ProjectInformation?.UniqueId ?? (string.IsNullOrWhiteSpace(doc.PathName) ? doc.Title : doc.PathName) ?? "DEFAULT";
            using (var sha = SHA256.Create())
                key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "");
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "KStruct", "BeamRebarSettings", key + ".xml");
        }

        private static System.Windows.Controls.ComboBox AddType(System.Windows.Controls.Panel root, string label, IList<BarChoice> choices, int selected)
        {
            root.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 2) });
            var combo = new System.Windows.Controls.ComboBox { MinWidth = 390, MinHeight = 24, DisplayMemberPath = "Display", ItemsSource = choices, SelectedIndex = selected, Margin = new Thickness(0, 0, 0, 5) };
            root.Children.Add(combo);
            return combo;
        }

        private static System.Windows.Controls.ComboBox AddHookType(System.Windows.Controls.Panel root, string label,
            IList<HookChoice> choices, RebarHookType selected)
        {
            root.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 2) });
            var combo = new System.Windows.Controls.ComboBox { MinWidth = 390, MinHeight = 24, DisplayMemberPath = "Display",
                ItemsSource = choices, SelectedIndex = Math.Max(0, choices.ToList().FindIndex(c => c.Type?.Id == selected?.Id)), Margin = new Thickness(0, 0, 0, 5) };
            root.Children.Add(combo);
            return combo;
        }

        private static RebarHookType ResolveHook(IList<RebarHookType> hookTypes, string name) =>
            string.IsNullOrWhiteSpace(name) ? null : hookTypes?.FirstOrDefault(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase));

        private static RebarHookType ResolveHookByUniqueId(IList<RebarHookType> hookTypes, string uniqueId) =>
            string.IsNullOrWhiteSpace(uniqueId) ? null : hookTypes?.FirstOrDefault(h => string.Equals(h.UniqueId, uniqueId, StringComparison.Ordinal));

        private static bool HasMissingHookId(IList<RebarHookType> hooks, string uniqueId, RebarHookType resolved) =>
            !string.IsNullOrWhiteSpace(uniqueId) && (hooks == null || resolved == null);

        private static RebarShape ResolveShape(Document doc, string uniqueId, RebarStyle expectedStyle)
        {
            if (string.IsNullOrWhiteSpace(uniqueId)) return null;
            RebarShape shape = doc.GetElement(uniqueId) as RebarShape;
            return shape != null && shape.RebarStyle == expectedStyle ? shape : null;
        }

        private static bool HasMissingShape(Document doc, string uniqueId, RebarShape resolved) =>
            !string.IsNullOrWhiteSpace(uniqueId) && (doc == null || resolved == null);

        private static bool HasMissingHook(IList<RebarHookType> hookTypes, string name, RebarHookType resolved) =>
            !string.IsNullOrWhiteSpace(name) && (hookTypes == null || resolved == null);

        private static System.Windows.Controls.TextBox AddInput(System.Windows.Controls.Panel root, string label, string value)
        {
            root.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 3, 0, 2) });
            var box = new System.Windows.Controls.TextBox { MinWidth = 390, MinHeight = 22, Text = value };
            root.Children.Add(box);
            return box;
        }
    }
}
