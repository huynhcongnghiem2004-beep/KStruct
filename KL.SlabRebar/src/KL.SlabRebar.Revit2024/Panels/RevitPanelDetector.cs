using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Geometry;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Revit2024.Panels
{
    public sealed class RevitPanelDetector : IPanelDetector
    {
        private readonly Document _doc;
        private readonly PanelDetector _coreDetector = new PanelDetector();

        public RevitPanelDetector(Document doc)
        {
            _doc = doc;
        }

        public List<PanelDto> DetectPanels(SlabGeometryDto slab)
        {
            var supports = new List<SupportLine2D>();
            var framing = new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .WhereElementIsNotElementType()
                .Cast<FamilyInstance>();

            foreach (var beam in framing)
            {
                if (beam.Location is LocationCurve lc && lc.Curve != null)
                {
                    var p0 = lc.Curve.GetEndPoint(0);
                    var p1 = lc.Curve.GetEndPoint(1);
                    supports.Add(new SupportLine2D
                    {
                        SupportId = beam.UniqueId,
                        Segment = new Segment2D(
                            new Point2D(UnitConverter.FeetToMm(p0.X), UnitConverter.FeetToMm(p0.Y)),
                            new Point2D(UnitConverter.FeetToMm(p1.X), UnitConverter.FeetToMm(p1.Y)))
                    });
                }
            }

            return _coreDetector.DetectGridPanels(slab, supports, slab.Tolerance);
        }
    }
}
