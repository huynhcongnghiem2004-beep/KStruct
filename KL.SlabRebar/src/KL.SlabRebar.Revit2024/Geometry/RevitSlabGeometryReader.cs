using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Ownership;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Revit2024.Geometry
{
    public sealed class RevitSlabGeometryReader : ISlabGeometryReader
    {
        private readonly Document _doc;

        public RevitSlabGeometryReader(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
        }

        public SlabGeometryDto ReadSlab(string hostUniqueId)
        {
            var floor = _doc.GetElement(hostUniqueId) as Floor;
            if (floor == null)
                return new SlabGeometryDto { HostUniqueId = hostUniqueId, SupportStatus = SlabSupportStatus.InvalidGeometry };

            var dto = new SlabGeometryDto
            {
                HostUniqueId = floor.UniqueId,
                LevelUniqueId = _doc.GetElement(floor.LevelId)?.UniqueId ?? string.Empty,
                DocumentIdentity = _doc.PathName ?? _doc.Title,
                SupportStatus = SlabSupportStatus.Supported
            };

            var thickParam = floor.get_Parameter(BuiltInParameter.FLOOR_ATTR_THICKNESS_PARAM);
            if (thickParam != null)
            {
                dto.ThicknessMm = UnitConverter.FeetToMm(thickParam.AsDouble());
                dto.MinThicknessMm = dto.ThicknessMm;
                dto.MaxThicknessMm = dto.ThicknessMm;
            }

            var shapeEditor = floor.GetSlabShapeEditor();
            if (shapeEditor != null && shapeEditor.IsEnabled)
            {
                dto.SupportStatus = SlabSupportStatus.UnsupportedShapeEdited;
                dto.Warnings.Add("Sàn có chỉnh sửa shape (SlabShapeEditor); chưa được hỗ trợ.");
                return dto;
            }

            var topRefs = HostObjectUtils.GetTopFaces(floor);
            if (topRefs == null || topRefs.Count == 0)
            {
                dto.SupportStatus = SlabSupportStatus.InvalidGeometry;
                dto.Warnings.Add("Không đọc được mặt trên của sàn.");
                return dto;
            }

            var topFace = floor.GetGeometryObjectFromReference(topRefs[0]) as PlanarFace;
            if (topFace == null)
            {
                dto.SupportStatus = SlabSupportStatus.UnsupportedNonPlanar;
                dto.Warnings.Add("Mặt trên sàn không phẳng.");
                return dto;
            }

            if (Math.Abs(topFace.FaceNormal.Normalize().Z - 1.0) > 1e-4)
            {
                dto.SupportStatus = SlabSupportStatus.UnsupportedNonPlanar;
                dto.Warnings.Add("Sàn nghiêng chưa được hỗ trợ trong phiên bản preview này.");
                return dto;
            }

            var bottomZ = topFace.Origin.Z - UnitConverter.MmToFeet(dto.ThicknessMm);
            dto.LocalFrame = LocalFrame.WorldXY(UnitConverter.FeetToMm(bottomZ));

            var rawLoops = new List<PolygonLoop>();
            int loopIdx = 0;
            foreach (CurveLoop curveLoop in topFace.GetEdgesAsCurveLoops())
            {
                var poly = new PolygonLoop { Id = $"L{loopIdx++}" };
                foreach (Curve curve in curveLoop)
                {
                    if (curve is Arc) poly.IsFromArcTessellation = true;
                    var pts = curve.Tessellate();
                    int count = pts.Count > 1 ? pts.Count - 1 : pts.Count;
                    for (int i = 0; i < count; i++)
                    {
                        var pt = pts[i];
                        poly.Vertices.Add(new Point2D(UnitConverter.FeetToMm(pt.X), UnitConverter.FeetToMm(pt.Y)));
                    }
                }
                rawLoops.Add(poly);
            }

            var classified = new KL.SlabRebar.Core.Geometry.BoundaryProcessor().ClassifyLoops(rawLoops, dto.Tolerance);
            dto.OuterLoops.AddRange(classified.Outers);
            dto.InnerLoops.AddRange(classified.Holes);
            foreach (var diag in classified.Diagnostics)
                dto.Warnings.Add($"{diag.Code}: {diag.Message}");

            dto.GeometryHash = OwnershipHasher.ComputeGeometryHash(dto);
            return dto;
        }
    }
}
