using System;
using System.Globalization;
using Autodesk.Revit.DB;
using KStruct.Core;

namespace ColumnRebarPro.V3
{
    internal static class V3TagValidator
    {
        private static InvalidOperationException Error(View view, IndependentTag tag, string reason)
        {
            return new InvalidOperationException("KStruct Tag Validator V1.0 | View: " +
                view.Name + " | Tag: " + (tag == null || !tag.IsValidObject ? "invalid" :
                tag.Id.Value.ToString(CultureInfo.InvariantCulture)) + " | " + reason);
        }

        private static void CheckPoint(View view, IndependentTag tag, XYZ actual,
            XYZ expected, double tolerance, string name)
        {
            if (actual == null || expected == null)
                throw Error(view, tag, name + ": missing point.");
            XYZ delta = actual - expected;
            double u = delta.DotProduct(view.RightDirection.Normalize());
            double v = delta.DotProduct(view.UpDirection.Normalize());
            if (!V3TagValidationPolicy.Near(u, 0, tolerance) ||
                !V3TagValidationPolicy.Near(v, 0, tolerance))
                throw Error(view, tag, name + ": coordinate mismatch (dU=" +
                    u.ToString("G6", CultureInfo.InvariantCulture) + ", dV=" +
                    v.ToString("G6", CultureInfo.InvariantCulture) + " ft).");
        }

        internal static void FreeEnd(Document doc, View view, IndependentTag tag,
            Reference reference, XYZ anchor, XYZ head, bool requireRightAngle)
        {
            doc.Regenerate();
            if (tag == null || !tag.IsValidObject || tag.OwnerViewId != view.Id)
                throw Error(view, tag, "Invalid tag or owner view.");
            if (!tag.HasLeader || tag.LeaderEndCondition != LeaderEndCondition.Free ||
                tag.TagOrientation != TagOrientation.Horizontal)
                throw Error(view, tag, "Expected horizontal tag with Free End leader.");
            double tol = RebarTagPlacement.PaperMillimetres(view, V3TagValidationPolicy.PaperToleranceMm);
            XYZ right = view.RightDirection.Normalize(), up = view.UpDirection.Normalize();
            XYZ actualAnchor = tag.GetLeaderEnd(reference);
            XYZ actualHead = tag.TagHeadPosition;
            CheckPoint(view, tag, actualAnchor, anchor, tol, "Leader End");
            CheckPoint(view, tag, actualHead, head, tol, "Tag Head");
            double deltaV = (head - anchor).DotProduct(up);
            if (requireRightAngle || Math.Abs(deltaV) > tol)
            {
                if (!tag.HasLeaderElbow(reference))
                    throw Error(view, tag, "Missing 90-degree leader elbow.");
                XYZ elbow = tag.GetLeaderElbow(reference);
                XYZ expectedElbow = head - right * (head - anchor).DotProduct(right);
                CheckPoint(view, tag, elbow, expectedElbow, tol, "Leader Elbow");
                if (!V3TagValidationPolicy.RightAngle(
                    actualAnchor.DotProduct(right), actualAnchor.DotProduct(up),
                    elbow.DotProduct(right), elbow.DotProduct(up),
                    actualHead.DotProduct(right), actualHead.DotProduct(up), tol))
                    throw Error(view, tag, "Expected non-degenerate vertical then horizontal leader.");
            }
            else if (tag.HasLeaderElbow(reference))
            {
                XYZ elbow = tag.GetLeaderElbow(reference);
                if (!V3TagValidationPolicy.Near(elbow.DotProduct(up),
                    actualAnchor.DotProduct(up), tol))
                    throw Error(view, tag, "Expected straight horizontal leader.");
            }
        }

        internal static void VerticalLeaderless(Document doc, View view,
            IndependentTag tag, XYZ head)
        {
            doc.Regenerate();
            if (tag == null || !tag.IsValidObject || tag.OwnerViewId != view.Id)
                throw Error(view, tag, "Invalid tag or owner view.");
            if (tag.HasLeader || tag.TagOrientation != TagOrientation.Vertical)
                throw Error(view, tag, "Expected vertical stirrup tag without leader.");
            CheckPoint(view, tag, tag.TagHeadPosition, head,
                RebarTagPlacement.PaperMillimetres(view, V3TagValidationPolicy.PaperToleranceMm), "Tag Head");
        }
    }
}
