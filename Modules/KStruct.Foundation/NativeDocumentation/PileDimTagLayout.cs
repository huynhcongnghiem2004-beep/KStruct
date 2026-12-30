extern alias ColumnModule;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Autodesk.Revit.DB;
using Point = System.Windows.Point;
using V3StructuralPlanDimensionCommand = ColumnModule::ColumnRebarPro.V3.V3StructuralPlanDimensionCommand;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal sealed class PileDimTagLayout
    {
        internal sealed class Pile
        {
            internal FamilyInstance Element;
            internal Rect Bounds;
            internal Point Center;
            internal double Size;
            internal string Mark;
            internal List<V3StructuralPlanDimensionCommand.FaceRef> Faces;
            internal List<V3StructuralPlanDimensionCommand.FaceRef> CenterReferences;
        }

        internal sealed class Axis
        {
            internal Grid Element;
            internal Point Start;
            internal Point End;
            internal Vector Direction => (End - Start) / (End - Start).Length;
        }

        internal sealed class Annotation
        {
            internal Pile TagTarget;
            internal Pile[] Piles;
            internal Reference[] References;
            internal Point[] Witnesses;
            internal Point[] ReferencePoints;
            internal int GridSide;
            internal Point Anchor;
            internal Vector Offset;
            internal bool IsTag => TagTarget != null;
            internal Vector Direction => (Witnesses[Witnesses.Length - 1] - Witnesses[0]) /
                (Witnesses[Witnesses.Length - 1] - Witnesses[0]).Length;
            internal Vector Normal => new Vector(-Direction.Y, Direction.X);
            internal Annotation Copy() => (Annotation)MemberwiseClone();
        }

        internal readonly List<Pile> Piles = new List<Pile>();
        internal readonly List<Axis> Axes = new List<Axis>();
        internal readonly List<Pile[]> Groups = new List<Pile[]>();
        internal readonly Dictionary<ElementId, string> Marks = new Dictionary<ElementId, string>();
        internal List<Annotation> Items = new List<Annotation>();
        private readonly XYZ origin;
        private readonly XYZ right;
        private readonly XYZ up;
        private readonly double paperUnit;
        internal double TypicalSize { get; }

        internal PileDimTagLayout(Document doc, ViewPlan view, IEnumerable<FamilyInstance> targets)
        {
            origin = new XYZ(0, 0, view.GenLevel?.ProjectElevation ?? view.Origin.Z);
            right = view.RightDirection;
            up = view.UpDirection;
            paperUnit = Millimetres(view.Scale);
            foreach (FamilyInstance element in targets)
            {
                BoundingBoxXYZ box = element.get_BoundingBox(view);
                if (box == null) continue;
                var points = from x in new[] { box.Min.X, box.Max.X }
                             from y in new[] { box.Min.Y, box.Max.Y }
                             from z in new[] { box.Min.Z, box.Max.Z }
                             select Project(box.Transform.OfPoint(new XYZ(x, y, z)));
                var outline = points.ToArray();
                var min = new Point(outline.Min(p => p.X), outline.Min(p => p.Y));
                var max = new Point(outline.Max(p => p.X), outline.Max(p => p.Y));
                Point center = element.Location is LocationPoint location
                    ? Project(location.Point) : min + (max - min) * 0.5;
                string mark = element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
                Piles.Add(new Pile
                {
                    Element = element, Center = center, Bounds = new Rect(min, max), Mark = mark,
                    Size = Math.Max(0.01, Math.Min(max.X - min.X, max.Y - min.Y)),
                    Faces = V3StructuralPlanDimensionCommand.GetVerticalFaces(element),
                    CenterReferences = V3StructuralPlanDimensionCommand.GetFamilyCenterReferences(element).ToList()
                });
            }
            TypicalSize = Piles.Count == 0 ? 0 : Piles.Select(p => p.Size).OrderBy(x => x).ElementAt(Piles.Count / 2);
            foreach (Grid grid in new FilteredElementCollector(doc, view.Id).OfClass(typeof(Grid)).Cast<Grid>())
            {
                if (!(grid.Curve is Line modelLine) || !grid.CanBeVisibleInView(view)) continue;
                var line = grid.GetCurvesInView(DatumExtentType.ViewSpecific, view).OfType<Line>().FirstOrDefault() ?? modelLine;
                if (line == null || !line.IsBound) continue;
                Point start = Project(line.GetEndPoint(0));
                Point end = Project(line.GetEndPoint(1));
                if ((end - start).Length > 0.001) Axes.Add(new Axis { Element = grid, Start = start, End = end });
            }
        }

        internal Point Project(XYZ world) => new Point((world - origin).DotProduct(right), (world - origin).DotProduct(up));
        internal XYZ World(Point point) => origin + point.X * right + point.Y * up;
        internal static double Millimetres(double value) => UnitUtils.ConvertToInternalUnits(value, UnitTypeId.Millimeters);
        internal static string InMillimetres(double value) => UnitUtils.ConvertFromInternalUnits(value, UnitTypeId.Millimeters).ToString("0");

        internal void Arrange(double multiplier, double gap, double step, bool columns, bool avoid, bool gridDims,
            string prefix, int start)
        {
            Groups.Clear();
            var remaining = Piles.OrderBy(p => p.Element.Id.Value).ToList();
            while (remaining.Count != 0)
            {
                var group = new List<Pile> { remaining[0] };
                remaining.RemoveAt(0);
                for (int i = 0; i < group.Count; i++)
                {
                    Pile member = group[i];
                    var adjacent = remaining.Where(p => (p.Center - member.Center).Length <=
                        multiplier * Math.Max(p.Size, member.Size)).ToArray();
                    group.AddRange(adjacent);
                    foreach (Pile pile in adjacent) remaining.Remove(pile);
                }
                Groups.Add(group.ToArray());
            }

            var groups = columns
                ? Groups.OrderBy(g => Band(g.Average(p => p.Center.X))).ThenByDescending(g => g.Average(p => p.Center.Y))
                : Groups.OrderByDescending(g => Band(g.Average(p => p.Center.Y))).ThenBy(g => g.Average(p => p.Center.X));
            Marks.Clear();
            Items.Clear();
            var occupied = Piles.Select(p => p.Bounds).ToList();
            var axisFamilies = new List<List<Axis>>();
            foreach (Axis axis in Axes.OrderBy(a => a.Element.Id.Value))
            {
                var parallel = axisFamilies.FirstOrDefault(g => Math.Abs(Vector.CrossProduct(g[0].Direction, axis.Direction)) < 0.0001);
                if (parallel == null) axisFamilies.Add(new List<Axis> { axis });
                else parallel.Add(axis);
            }

            foreach (Pile[] group in groups)
            {
                var center = new Point(group.Average(p => p.Center.X), group.Average(p => p.Center.Y));
                foreach (var axes in axisFamilies)
                {
                    Vector along = axes[0].Direction;
                    var normal = new Vector(-along.Y, along.X);
                    Axis nearest = axes.OrderBy(a => Math.Abs((a.Start - center) * normal)).First();
                    Point gridPoint = nearest.Start + along * ((center - nearest.Start) * along);
                    var references = new List<(Reference Reference, Point Point)> { (new Reference(nearest.Element), gridPoint) };
                    XYZ modelNormal = right * normal.X + up * normal.Y;
                    foreach (Pile pile in group)
                    {
                        var faceRef = pile.Faces.Where(face => Math.Abs(face.Normal.DotProduct(modelNormal)) > 0.9999)
                            .OrderBy(face => Math.Abs((Project(face.Point) - gridPoint) * normal)).FirstOrDefault()
                            ?? pile.CenterReferences.FirstOrDefault(face => Math.Abs(face.Normal.DotProduct(modelNormal)) > 0.9999);
                        if (faceRef != null)
                        {
                            Point onFace = pile.Center + normal * ((Project(faceRef.Point) - pile.Center) * normal);
                            references.Add((faceRef.Reference, onFace));
                        }
                    }
                    double edge = group.Max(p => (p.Center - center) * along + (Math.Abs(along.X) * p.Bounds.Width +
                        Math.Abs(along.Y) * p.Bounds.Height) * 0.5);
                    AddDimension(group, references, center, normal, along * (edge + gap), 0, avoid, step, occupied);
                }

                foreach (Pile pile in columns ? group.OrderBy(p => p.Center.X).ThenByDescending(p => p.Center.Y)
                    : group.OrderByDescending(p => Band(p.Center.Y)).ThenBy(p => p.Center.X))
                {
                    Marks.Add(pile.Element.Id, prefix + start++);
                    var item = new Annotation { TagTarget = pile, Piles = new[] { pile }, Anchor = pile.Center,
                        Offset = new Vector(pile.Bounds.Width / 2 + gap, pile.Bounds.Height / 2 + gap) };
                    if (avoid)
                    {
                        for (int i = 0; i < 40 && occupied.Any(r => r.IntersectsWith(TagBounds(item))); i++)
                            item.Offset += new Vector(0, step);
                    }
                    occupied.Add(TagBounds(item));
                    Items.Add(item);
                }
            }

            if (!gridDims || Piles.Count == 0) return;
            var centerOfPlan = new Point(Piles.Average(p => p.Center.X), Piles.Average(p => p.Center.Y));
            foreach (var axes in axisFamilies.Where(g => g.Count >= 2))
            {
                Vector along = axes[0].Direction;
                var normal = new Vector(-along.Y, along.X);
                var refs = axes.Select(axis => (new Reference(axis.Element), axis.Start)).ToList();
                foreach (int side in new[] { -1, 1 })
                {
                    double edge = axes.SelectMany(a => new[] { a.Start, a.End }).Max(p => (p - centerOfPlan) * along * side);
                    AddDimension(Piles.ToArray(), refs, centerOfPlan, normal, along * side * (edge + gap), side, avoid, step, occupied);
                }
            }
        }

        private double Band(double value) => Math.Round(value / Math.Max(TypicalSize, 0.01));

        private void AddDimension(Pile[] group, List<(Reference Reference, Point Point)> refs, Point center,
            Vector direction, Vector offset, int gridSide, bool avoid, double step, List<Rect> occupied)
        {
            var ordered = refs.OrderBy(r => (r.Point - center) * direction).ToList();
            for (int i = ordered.Count - 1; i > 0; i--)
                if (Math.Abs((ordered[i].Point - ordered[i - 1].Point) * direction) < 0.0001)
                    ordered.RemoveAt(i);
            if (ordered.Count < 2) return;
            var item = new Annotation
            {
                Piles = group, References = ordered.Select(r => r.Reference).ToArray(), GridSide = gridSide, Anchor = center,
                ReferencePoints = ordered.Select(r => r.Point).ToArray(),
                Witnesses = ordered.Select(r => center + direction * ((r.Point - center) * direction)).ToArray(), Offset = offset
            };
            if (avoid)
            {
                Vector stepVector = offset;
                stepVector.Normalize();
                for (int i = 0; i < 40 && occupied.Any(r => r.IntersectsWith(DimBounds(item))); i++)
                    item.Offset += stepVector * step;
            }
            occupied.Add(DimBounds(item));
            Items.Add(item);
        }

        private Rect TagBounds(Annotation item)
        {
            string text = Marks[item.TagTarget.Element.Id];
            Point point = item.Anchor + item.Offset;
            var bounds = new Rect(point, new Size(Math.Max(6, text.Length * 2) * paperUnit, 3 * paperUnit));
            bounds.Offset(-bounds.Width / 2, -bounds.Height / 2);
            return bounds;
        }

        private Rect DimBounds(Annotation item)
        {
            var bounds = new Rect(item.Witnesses.First() + item.Offset, item.Witnesses.Last() + item.Offset);
            bounds.Inflate(paperUnit, paperUnit);
            return bounds;
        }
    }
}
