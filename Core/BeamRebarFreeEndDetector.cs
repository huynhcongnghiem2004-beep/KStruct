using System;
using System.Collections.Generic;
using System.Linq;

namespace KStruct.Core
{
    public enum BeamRebarFreeEndStatus
    {
        Unknown = 0,
        LeftFreeEnd = 1,
        RightFreeEnd = 2,
        BothEndsAnchored = 3,
        Continuous = 4,
        AmbiguousBothFree = 5
    }

    public sealed class BeamRebarInterval1D
    {
        public long ElementId { get; set; }
        public double MinU { get; set; }
        public double MaxU { get; set; }
    }

    public sealed class BeamRebarFreeEndInput
    {
        public long RebarId { get; set; }
        public double BeamMinU { get; set; }
        public double BeamMaxU { get; set; }
        public double BarStartU { get; set; }
        public double BarEndU { get; set; }
        public bool HasHookAtStart { get; set; }
        public bool HasHookAtEnd { get; set; }
        public double SupportTolerance { get; set; }
        public double SpliceOverlapTolerance { get; set; }
        public IList<BeamRebarInterval1D> SupportIntervals { get; set; } = new List<BeamRebarInterval1D>();
        public IList<BeamRebarInterval1D> OtherBarIntervals { get; set; } = new List<BeamRebarInterval1D>();
    }

    public sealed class BeamRebarFreeEndResult
    {
        public long RebarId { get; set; }
        public BeamRebarFreeEndStatus Status { get; set; }
        /// <summary>-1 for Left, +1 for Right, 0 when no unique free end exists.</summary>
        public int Side { get; set; }
        public double FreeEndU { get; set; }
        public bool LeftAnchored { get; set; }
        public bool RightAnchored { get; set; }
        public string Reason { get; set; }

        public bool HasUniqueFreeEnd =>
            (Status == BeamRebarFreeEndStatus.LeftFreeEnd || Status == BeamRebarFreeEndStatus.RightFreeEnd) &&
            Side != 0;
    }

    /// <summary>
    /// Deterministic ActiveView-space (View.RightDirection) Free End detector for longitudinal beam bars.
    /// Distinguishes true free ends from hooked ends, column/foundation support anchorages,
    /// spliced/lapped ends, and full-length continuous bars. Never guesses the bar center on ambiguity.
    /// </summary>
    public static class BeamRebarFreeEndDetector
    {
        public static BeamRebarFreeEndResult Detect(BeamRebarFreeEndInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));

            double beamLen = input.BeamMaxU - input.BeamMinU;
            if (double.IsNaN(input.BarStartU) || double.IsNaN(input.BarEndU) ||
                double.IsInfinity(input.BarStartU) || double.IsInfinity(input.BarEndU) ||
                beamLen <= 1e-9)
            {
                return new BeamRebarFreeEndResult
                {
                    RebarId = input.RebarId,
                    Status = BeamRebarFreeEndStatus.Unknown,
                    Side = 0,
                    Reason = "Tọa độ đầu thanh hoặc chiều dài dầm không hợp lệ trong hệ tọa độ ActiveView."
                };
            }

            // Normalize left/right ordering strictly in ActiveView.RightDirection (U).
            bool swapped = input.BarEndU < input.BarStartU;
            double leftU = swapped ? input.BarEndU : input.BarStartU;
            double rightU = swapped ? input.BarStartU : input.BarEndU;
            bool hookLeft = swapped ? input.HasHookAtEnd : input.HasHookAtStart;
            bool hookRight = swapped ? input.HasHookAtStart : input.HasHookAtEnd;

            double barLen = rightU - leftU;
            if (barLen <= 1e-9)
            {
                return new BeamRebarFreeEndResult
                {
                    RebarId = input.RebarId,
                    Status = BeamRebarFreeEndStatus.Unknown,
                    Side = 0,
                    Reason = "Không xác định được chiều dài chiếu ngang của thanh thép."
                };
            }

            double supTol = Math.Max(0.0, input.SupportTolerance);
            double spliceTol = Math.Max(0.0, input.SpliceOverlapTolerance);

            bool leftInSupport = IsInsideAny(leftU, input.SupportIntervals, supTol);
            bool rightInSupport = IsInsideAny(rightU, input.SupportIntervals, supTol);

            bool leftNearBeamEnd = Math.Abs(leftU - input.BeamMinU) <= supTol;
            bool rightNearBeamEnd = Math.Abs(rightU - input.BeamMaxU) <= supTol;

            bool leftSpliced = IsNearOtherBarEndOrLap(leftU, input.RebarId, input.OtherBarIntervals, spliceTol);
            bool rightSpliced = IsNearOtherBarEndOrLap(rightU, input.RebarId, input.OtherBarIntervals, spliceTol);

            bool leftAnchored = hookLeft || leftInSupport || leftNearBeamEnd || leftSpliced;
            bool rightAnchored = hookRight || rightInSupport || rightNearBeamEnd || rightSpliced;

            double coverage = barLen / beamLen;
            if (coverage >= 0.90 && leftAnchored && rightAnchored)
            {
                return new BeamRebarFreeEndResult
                {
                    RebarId = input.RebarId,
                    Status = BeamRebarFreeEndStatus.Continuous,
                    Side = 0,
                    LeftAnchored = true,
                    RightAnchored = true,
                    Reason = "Thanh chạy liên tục và được neo ở cả hai đầu."
                };
            }

            if (leftAnchored && rightAnchored)
            {
                return new BeamRebarFreeEndResult
                {
                    RebarId = input.RebarId,
                    Status = BeamRebarFreeEndStatus.BothEndsAnchored,
                    Side = 0,
                    LeftAnchored = true,
                    RightAnchored = true,
                    Reason = "Cả hai đầu thanh đều có móc neo, nằm trong gối hoặc nối chồng."
                };
            }

            if (!leftAnchored && rightAnchored)
            {
                return new BeamRebarFreeEndResult
                {
                    RebarId = input.RebarId,
                    Status = BeamRebarFreeEndStatus.LeftFreeEnd,
                    Side = -1,
                    FreeEndU = leftU,
                    LeftAnchored = false,
                    RightAnchored = true,
                    Reason = "Đầu trái là Free End; đầu phải đã neo/gối/nối."
                };
            }

            if (leftAnchored && !rightAnchored)
            {
                return new BeamRebarFreeEndResult
                {
                    RebarId = input.RebarId,
                    Status = BeamRebarFreeEndStatus.RightFreeEnd,
                    Side = 1,
                    FreeEndU = rightU,
                    LeftAnchored = true,
                    RightAnchored = false,
                    Reason = "Đầu phải là Free End; đầu trái đã neo/gối/nối."
                };
            }

            return new BeamRebarFreeEndResult
            {
                RebarId = input.RebarId,
                Status = BeamRebarFreeEndStatus.AmbiguousBothFree,
                Side = 0,
                LeftAnchored = false,
                RightAnchored = false,
                Reason = "Cả hai đầu thanh đều không neo/không vào gối; không tự đoán vị trí Free End."
            };
        }

        private static bool IsInsideAny(double u, IList<BeamRebarInterval1D> intervals, double tol)
        {
            if (intervals == null || intervals.Count == 0) return false;
            for (int i = 0; i < intervals.Count; i++)
            {
                var iv = intervals[i];
                if (iv == null) continue;
                if (u >= iv.MinU - tol && u <= iv.MaxU + tol)
                    return true;
            }
            return false;
        }

        private static bool IsNearOtherBarEndOrLap(double u, long selfId, IList<BeamRebarInterval1D> others, double tol)
        {
            if (others == null || others.Count == 0 || tol <= 0.0) return false;
            for (int i = 0; i < others.Count; i++)
            {
                var o = others[i];
                if (o == null || o.ElementId == selfId) continue;
                if (u >= o.MinU && u <= o.MaxU &&
                    (Math.Abs(u - o.MinU) <= tol || Math.Abs(u - o.MaxU) <= tol))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
