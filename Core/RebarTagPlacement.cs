using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace KStruct.Core
{
    public static partial class RebarTagPlacement
    {
        public static XYZ ProjectToView(View view, XYZ point)
        {
            XYZ normal = view.ViewDirection.Normalize();
            return point - normal * (point - view.Origin).DotProduct(normal);
        }

        public static XYZ HeadPosition(View view, FamilySymbol symbol, XYZ anchor, double gapMm, int fallback = 1)
        {
            if (gapMm <= 0 || double.IsNaN(gapMm) || double.IsInfinity(gapMm))
                throw new ArgumentOutOfRangeException(nameof(gapMm));
            int side = ResolveSide(symbol.FamilyName, symbol.Name, fallback);
            return ProjectToView(view, anchor) + view.RightDirection.Normalize() *
                (side * PaperMillimetres(view, gapMm));
        }

        public static XYZ AvoidVerticalCollision(View view, XYZ desiredHead,
            IEnumerable<XYZ> occupiedHeads, double paperSpacingMm = 5.0)
        {
            if (view == null) throw new ArgumentNullException(nameof(view));
            if (desiredHead == null) throw new ArgumentNullException(nameof(desiredHead));
            if (occupiedHeads == null) throw new ArgumentNullException(nameof(occupiedHeads));
            XYZ head = ProjectToView(view, desiredHead);
            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            double u = head.DotProduct(right);
            double spacing = PaperMillimetres(view, paperSpacingMm);
            double originalV = head.DotProduct(up);
            double targetV = originalV;
            const double tolerance = 1e-9;
            var occupiedLevels = new List<double>();
            foreach (XYZ occupied in occupiedHeads)
            {
                if (occupied == null) continue;
                XYZ other = ProjectToView(view, occupied);
                if (Math.Abs(other.DotProduct(right) - u) > spacing * 0.5) continue;
                occupiedLevels.Add(other.DotProduct(up));
            }
            occupiedLevels.Sort();
            foreach (double otherV in occupiedLevels)
            {
                double delta = targetV - otherV;
                if (Math.Abs(delta) < spacing - tolerance)
                    targetV = otherV + spacing;
            }
            return head + up * (targetV - originalV);
        }

        public static double PaperMillimetres(View view, double paperMm)
        {
            if (view == null) throw new ArgumentNullException(nameof(view));
            if (paperMm <= 0 || double.IsNaN(paperMm) || double.IsInfinity(paperMm))
                throw new ArgumentOutOfRangeException(nameof(paperMm));
            return UnitUtils.ConvertToInternalUnits(paperMm * view.Scale, UnitTypeId.Millimeters);
        }

        public static XYZ AlignedHead(View view, XYZ anchor, double columnMinU, double columnMaxU,
            double paperOffsetMm, int side)
        {
            if (anchor == null) throw new ArgumentNullException(nameof(anchor));
            if (double.IsNaN(columnMinU) || double.IsInfinity(columnMinU) ||
                double.IsNaN(columnMaxU) || double.IsInfinity(columnMaxU) || columnMaxU <= columnMinU)
                throw new ArgumentOutOfRangeException(nameof(columnMaxU));
            XYZ onView = ProjectToView(view, anchor);
            XYZ right = view.RightDirection.Normalize();
            double anchorU = onView.DotProduct(right);
            double targetU = side < 0
                ? columnMinU - PaperMillimetres(view, paperOffsetMm)
                : columnMaxU + PaperMillimetres(view, paperOffsetMm);
            return onView + right * (targetU - anchorU);
        }

        public static void ApplyHorizontalFreeEnd(Document doc, View view, IndependentTag tag,
            Reference reference, XYZ anchor, XYZ head)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (view == null) throw new ArgumentNullException(nameof(view));
            if (tag == null) throw new ArgumentNullException(nameof(tag));
            if (reference == null) throw new ArgumentNullException(nameof(reference));
            if (anchor == null) throw new ArgumentNullException(nameof(anchor));
            if (head == null) throw new ArgumentNullException(nameof(head));
            if (!doc.IsModifiable) throw new InvalidOperationException("An active transaction is required.");
            if (!tag.IsValidObject)
                throw new InvalidOperationException("The Rebar Tag is no longer valid.");
            // Revit may return distinct managed wrappers for the same native document.
            if (!doc.Equals(tag.Document))
                throw new InvalidOperationException("The Rebar Tag belongs to a different document.");
            if (tag.OwnerViewId != view.Id)
                throw new InvalidOperationException("The Rebar Tag belongs to a different view.");
            if (!tag.HasTagBehavior())
                throw new InvalidOperationException("The selected element does not have Revit tag behavior.");
            if (!tag.CanLeaderEndConditionBeAssigned(LeaderEndCondition.Free))
                throw new InvalidOperationException("The selected Rebar Tag does not support a Free End leader.");

            XYZ right = view.RightDirection.Normalize();
            XYZ up = view.UpDirection.Normalize();
            anchor = ProjectToView(view, anchor);
            head = ProjectToView(view, head);
            tag.HasLeader = true;
            tag.LeaderEndCondition = LeaderEndCondition.Free;
            tag.SetLeaderEnd(reference, anchor);
            tag.TagHeadPosition = head;
            doc.Regenerate();

            double deltaV = (head - anchor).DotProduct(up);
            if (Math.Abs(deltaV) > 1e-8)
            {
                double deltaU = (head - anchor).DotProduct(right);
                // Keep the first segment perpendicular to the horizontal tag row:
                // leader end -> elbow follows View.UpDirection, then elbow -> head
                // follows View.RightDirection. This produces an exact 90-degree L.
                XYZ elbow = head - right * deltaU;
                tag.SetLeaderElbow(reference, elbow);
            }
            tag.SetLeaderEnd(reference, anchor);
            tag.TagHeadPosition = head;
        }

        /// <summary>Requires an open Revit transaction and a valid reference.
        /// Anchor is supplied by the caller at the desired physical bar position.
        /// Gap is paper millimetres and is scaled for the target view.</summary>
        public static IndependentTag CreateHorizontal(Document doc, View view, FamilySymbol symbol,
            Reference reference, XYZ anchor, double gapMm = 15, int fallback = 1)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (view == null) throw new ArgumentNullException(nameof(view));
            if (symbol == null) throw new ArgumentNullException(nameof(symbol));
            if (reference == null) throw new ArgumentNullException(nameof(reference));
            if (anchor == null) throw new ArgumentNullException(nameof(anchor));
            if (!doc.IsModifiable) throw new InvalidOperationException("An active transaction is required.");
            if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }
            anchor = ProjectToView(view, anchor);
            int side = ResolveSide(symbol.FamilyName, symbol.Name, fallback);
            XYZ head = anchor + view.RightDirection.Normalize() * (side * PaperMillimetres(view, gapMm));
            var tag = IndependentTag.Create(doc, symbol.Id, view.Id, reference, true, TagOrientation.Horizontal, anchor);
            if (tag == null) throw new InvalidOperationException("Cannot create Rebar Tag.");
            ApplyHorizontalFreeEnd(doc, view, tag, reference, anchor, head);
            return tag;
        }
    }
}
