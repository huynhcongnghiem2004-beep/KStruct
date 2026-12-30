using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace KL.SlabRebar.Revit2024.Rebar
{
    public sealed class DetectedProjectShapes
    {
        public string StraightNoHook { get; set; } = string.Empty;      // e.g. M_00
        public string StraightHook180Both { get; set; } = string.Empty; // e.g. M_01
        public string StraightHook90Both { get; set; } = string.Empty;  // e.g. M_02
        public string HatTwoLegs90 { get; set; } = string.Empty;        // e.g. M_17 (U/C hat)
        public string HatOneLeg90 { get; set; } = string.Empty;         // e.g. M_17A (L hat)
        public string ZBar90 { get; set; } = string.Empty;              // e.g. M_20 (chair/step)
    }

    /// <summary>
    /// Automatically inspects RebarShape definitions and 2D browser curves in the active
    /// Revit project so straight, hooked, 2-leg hat (C/U), 1-leg hat (L), and Z shapes
    /// are recognized by geometry rather than hardcoded names.
    /// </summary>
    public static class ProjectRebarShapeScanner
    {
        public static DetectedProjectShapes Scan(Document doc)
        {
            var detected = new DetectedProjectShapes();
            if (doc == null) return detected;

            var shapes = new FilteredElementCollector(doc)
                .OfClass(typeof(RebarShape))
                .Cast<RebarShape>()
                .Where(s => s.RebarStyle == RebarStyle.Standard)
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var shape in shapes)
            {
                var bySeg = shape.GetRebarShapeDefinition() as RebarShapeDefinitionBySegments;
                if (bySeg == null) continue;

                int segCount = bySeg.NumberOfSegments;
                int h0 = shape.GetDefaultHookAngle(0);
                int h1 = shape.GetDefaultHookAngle(1);
                var lines = GetBrowserLineDirections(shape);

                if (segCount == 1 && lines.Count == 1)
                {
                    if (h0 == 0 && h1 == 0 && string.IsNullOrEmpty(detected.StraightNoHook))
                        detected.StraightNoHook = shape.Name;
                    else if (h0 == 180 && h1 == 180 && string.IsNullOrEmpty(detected.StraightHook180Both))
                        detected.StraightHook180Both = shape.Name;
                    else if (h0 == 90 && h1 == 90 && string.IsNullOrEmpty(detected.StraightHook90Both))
                        detected.StraightHook90Both = shape.Name;
                }
                else if (segCount == 2 && h0 == 0 && h1 == 0 && lines.Count == 2)
                {
                    // L-shape: two perpendicular segments
                    if (Math.Abs(lines[0].DotProduct(lines[1])) < 0.15 && string.IsNullOrEmpty(detected.HatOneLeg90))
                        detected.HatOneLeg90 = shape.Name;
                }
                else if (segCount == 3 && h0 == 0 && h1 == 0 && lines.Count == 3)
                {
                    bool perp01 = Math.Abs(lines[0].DotProduct(lines[1])) < 0.15;
                    bool perp12 = Math.Abs(lines[1].DotProduct(lines[2])) < 0.15;
                    if (perp01 && perp12)
                    {
                        double endDot = lines[0].DotProduct(lines[2]);
                        // U / C hat: seg 0 goes down (0,-1), seg 1 goes right (1,0), seg 2 goes up (0,1) => dot ~ -1
                        if (endDot < -0.85 && string.IsNullOrEmpty(detected.HatTwoLegs90))
                            detected.HatTwoLegs90 = shape.Name;
                        // Z bar: seg 0 goes down (0,-1), seg 1 goes right (1,0), seg 2 goes down (0,-1) => dot ~ +1
                        else if (endDot > 0.85 && string.IsNullOrEmpty(detected.ZBar90))
                            detected.ZBar90 = shape.Name;
                    }
                }
            }

            return detected;
        }

        private static List<XYZ> GetBrowserLineDirections(RebarShape shape)
        {
            var dirs = new List<XYZ>();
            try
            {
                var curves = shape.GetCurvesForBrowser();
                if (curves == null) return dirs;
                foreach (var c in curves)
                {
                    if (c is Line ln && ln.Length > 1e-6)
                        dirs.Add(ln.Direction.Normalize());
                }
            }
            catch
            {
                // Ignore malformed custom shapes.
            }
            return dirs;
        }
    }
}
