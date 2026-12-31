using System;
using System.Collections.Generic;

namespace SDK_HD.KStruct.NativeRebar.StairRebar
{
    public enum StairTopBarMode
    {
        /// <summary>Thép mũ gối L/4 tại hai đầu vế (chuẩn nhà phố).</summary>
        TopHatLOver4 = 0,
        /// <summary>Lưới 2 lớp chạy suốt chiều dài vế thang.</summary>
        FullTopMesh = 1
    }

    public enum StairShapePreset
    {
        /// <summary>Tự động nhận diện từ hình học Solid 3D.</summary>
        AutoDetect = 0,
        /// <summary>Thang 1 vế thẳng có chiếu tới &amp; chiếu nghỉ.</summary>
        SingleFlightWithLandings = 1,
        /// <summary>Thang 2 vế chữ U có chiếu nghỉ chung.</summary>
        TwoFlightUStair = 2,
        /// <summary>Thang 2 vế chữ L quay góc 90°.</summary>
        TwoFlightLStair = 3,
        /// <summary>Thang 3 vế chữ U có bản đứng chuyển tiếp.</summary>
        ThreeFlightUStair = 4,
        /// <summary>Thang 1 vế không chiếu nghỉ (tựa dầm 2 đầu).</summary>
        SingleFlightBeamSupported = 5
    }

    public enum StairBarRole
    {
        BottomMainFlight,
        BottomMainStartLanding,
        BottomMainEndLanding,
        TopHatStart,
        TopHatEnd,
        TopFullFlight,
        DistBottomFlight,
        DistTopFlight,
        DistLandingStart,
        DistLandingEnd,
        StepNosing,
        VerticalRiserOuter,
        VerticalRiserInner,
        DistVerticalRiser
    }

    public sealed class StairRebarOptions
    {
        public double MainBarDiameterMm { get; set; } = 12.0;
        public double MainSpacingMm { get; set; } = 150.0;

        public double TopHatDiameterMm { get; set; } = 10.0;
        public double TopHatSpacingMm { get; set; } = 150.0;
        public double TopHatLengthRatio { get; set; } = 0.25; // L/4
        public double MinTopHatLengthMm { get; set; } = 600.0;
        public StairTopBarMode TopBarMode { get; set; } = StairTopBarMode.TopHatLOver4;
        public StairShapePreset ShapePreset { get; set; } = StairShapePreset.AutoDetect;

        public double DistBarDiameterMm { get; set; } = 8.0;
        public double DistSpacingMm { get; set; } = 200.0;

        public double CoverBottomMm { get; set; } = 20.0;
        public double CoverTopMm { get; set; } = 20.0;
        public double CoverSideMm { get; set; } = 25.0;

        /// <summary>Hệ số neo chuẩn TCVN (mặc định 40d, tối thiểu 300mm).</summary>
        public double AnchorageMultiplier { get; set; } = 40.0;
        public double MinAnchorageLengthMm { get; set; } = 300.0;

        /// <summary>Cho phép uốn liên tục ở góc lồi mặt đáy chiếu nghỉ trên -> mặt đáy vế.</summary>
        public bool BendContinuousAtConvexCorner { get; set; } = true;

        /// <summary>Thêm thép cấu tạo mũi bậc (chỉ dùng khi bậc đổ BTCT toàn khối).</summary>
        public bool IncludeStepBars { get; set; } = false;
        public double StepBarDiameterMm { get; set; } = 8.0;

        public double GetAnchorageLengthMm(double barDiameterMm)
        {
            return Math.Max(MinAnchorageLengthMm, AnchorageMultiplier * barDiameterMm);
        }
    }

    public sealed class StairRebarGroupSpec
    {
        public StairBarRole Role { get; set; }
        public string Description { get; set; }
        public double BarDiameterMm { get; set; }
        public double SpacingMm { get; set; }

        /// <summary>Độ dài vùng rải thanh (mm). Nếu > 0 và IsRebarSet = true sẽ tạo Rebar Set.</summary>
        public double DistributionLengthMm { get; set; }
        public bool IsRebarSet { get; set; } = true;

        /// <summary>Đường tim thanh thép theo tọa độ 3D thực (mm), nằm ở mặt phẳng đầu vùng rải.</summary>
        public List<Point3Mm> PointsMm { get; set; } = new List<Point3Mm>();

        /// <summary>Vector pháp tuyến mặt phẳng chứa thanh thép (hướng rải).</summary>
        public Vector3Mm DistributionNormal { get; set; }

        /// <summary>Xác nhận thanh có cắt chéo chữ X qua góc lõm cổ thang để chống bật lớp bê tông bảo vệ.</summary>
        public bool HasScissorCrossAnchorage { get; set; }
    }

    public sealed class StairFlightRebarPlan
    {
        public int FlightIndex { get; set; }
        public StairFlightGeometry Geometry { get; set; }
        public List<StairRebarGroupSpec> Groups { get; } = new List<StairRebarGroupSpec>();
    }
}
