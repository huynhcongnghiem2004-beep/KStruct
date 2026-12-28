using System;
using System.Collections.Generic;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Documentation
{
    public sealed class TagLayoutEngine
    {
        /// <summary>
        /// Places tags using deterministic paper-mm offsets converted to view coordinates by viewScale.
        /// If no non-overlapping slot exists, marks ReviewRequired=true instead of claiming zero overlap.
        /// </summary>
        public List<TagPlacement> Layout(
            IReadOnlyList<TagPlacement> requests,
            double viewScale,
            double paperStepMm = 6.0)
        {
            var placed = new List<TagPlacement>();
            if (requests == null) return placed;
            double scale = Math.Max(1.0, viewScale);
            double stepView = paperStepMm * scale;

            var candidateOffsets = new[]
            {
                (0.0, 0.0),
                (0.0, stepView),
                (0.0, -stepView),
                (stepView, 0.0),
                (-stepView, 0.0),
                (stepView, stepView),
                (-stepView, stepView),
                (stepView, -stepView),
                (-stepView, -stepView),
                (0.0, 2 * stepView),
                (0.0, -2 * stepView)
            };

            var occupied = new List<BoundingBox2D>();
            foreach (var req in requests)
            {
                double halfW = Math.Max(1.0, req.WidthViewMm * 0.5);
                double halfH = Math.Max(1.0, req.HeightViewMm * 0.5);
                bool found = false;
                Point2D bestPt = req.AnchorViewMm;

                foreach (var (ox, oy) in candidateOffsets)
                {
                    var pt = new Point2D(req.AnchorViewMm.X + ox, req.AnchorViewMm.Y + oy);
                    var box = new BoundingBox2D(pt.X - halfW, pt.Y - halfH, pt.X + halfW, pt.Y + halfH);
                    bool collides = false;
                    foreach (var occ in occupied)
                    {
                        if (box.Intersects(occ, padding: 0.5 * scale))
                        {
                            collides = true;
                            break;
                        }
                    }
                    if (!collides)
                    {
                        bestPt = pt;
                        occupied.Add(box);
                        found = true;
                        break;
                    }
                }

                placed.Add(new TagPlacement
                {
                    TargetElementId = req.TargetElementId,
                    LabelText = req.LabelText,
                    AnchorViewMm = req.AnchorViewMm,
                    PlacedViewMm = bestPt,
                    WidthViewMm = req.WidthViewMm,
                    HeightViewMm = req.HeightViewMm,
                    ReviewRequired = !found,
                    Diagnostic = found ? string.Empty : "Không tìm được vị trí tag không chồng lấn; cần rà soát thủ công."
                });
            }

            return placed;
        }
    }
}
