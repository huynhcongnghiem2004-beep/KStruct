using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Application.UseCases;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Application.Tests
{
    internal sealed class InMemoryRepo : IRebarRepository
    {
        public List<OwnershipMetadata> Items { get; } = new List<OwnershipMetadata>();
        public List<OwnershipMetadata> ReadByHost(string hostUniqueId) => Items.Where(x => x.HostUniqueId == hostUniqueId).ToList();
        public void SaveOwnership(string elementUniqueId, OwnershipMetadata metadata)
        {
            metadata.ElementUniqueId = elementUniqueId;
            Items.Add(metadata);
        }
        public void DeleteManagedElements(IReadOnlyList<string> elementUniqueIds) => Items.RemoveAll(x => x.PluginManaged && elementUniqueIds.Contains(x.ElementUniqueId));
    }

    internal sealed class FakeRebarFactory : IRebarFactory
    {
        private readonly InMemoryRepo _repo;
        public int CallCount { get; private set; }
        public FakeRebarFactory(InMemoryRepo repo) { _repo = repo; }

        public CreateRebarResult CreateNativeRebar(RebarPlan plan, OwnershipMetadata metadata)
        {
            CallCount++;
            string id = $"RB-{CallCount}";
            _repo.SaveOwnership(id, metadata);
            return new CreateRebarResult { Success = true, CreatedElementIds = new List<string> { id }, ActualBarCount = plan.Candidates.Count };
        }
    }

    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        private static int Main()
        {
            Run("A01 DrawSlabRebarUseCase end-to-end", TestA01);
            Run("A02 AutoPanelRebarUseCase idempotency & manual preservation", TestA02);
            Run("A03 GenerateShopDrawingUseCase BBS + real .xlsx export", TestA03);
            Run("A04 BuildFromExisting + SimpleXlsxWriter produces valid OOXML", TestA04);
            Run("A05 DrawSlabRebarUseCase skips short fragments below MinBarLengthMm", TestA05);

            Console.WriteLine();
            Console.WriteLine($"TOTAL: {_passed} PASSED, {_failed} FAILED");
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine($"PASS  {name}"); }
            catch (Exception ex) { _failed++; Console.WriteLine($"FAIL  {name} -> {ex.Message}"); }
        }

        private static void AssertTrue(bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }

        private static SlabGeometryDto MakeSlab() => new SlabGeometryDto
        {
            HostUniqueId = "SLAB-APP-1",
            ThicknessMm = 150,
            OuterLoops = new List<PolygonLoop>
            {
                new PolygonLoop { Id = "O1", Vertices = new List<Point2D> { new Point2D(0, 0), new Point2D(5000, 0), new Point2D(5000, 4000), new Point2D(0, 4000) } }
            }
        };

        private static void TestA01()
        {
            var repo = new InMemoryRepo();
            var factory = new FakeRebarFactory(repo);
            var useCase = new DrawSlabRebarUseCase(factory);
            var spec = new BarSpec { BarTypeRef = "D12", ModelDiameterMm = 12, NominalDiameterMm = 12, CoverSideMm = 25, CoverBottomMm = 25, SpacingMm = 200, ShapeKey = ShapeKey.BottomStraight01 };
            var plan = useCase.BuildPlan(MakeSlab(), null, spec);
            AssertTrue(!plan.HasErrors, $"Plan should have no errors: {string.Join("; ", plan.Diagnostics.Select(d => d.Message))}");
            AssertTrue(plan.PlannedCount == 21, $"Expected 21 bars, got {plan.PlannedCount}");

            var res = useCase.CommitPlan(plan);
            AssertTrue(res.Success && factory.CallCount == 1, "Commit must invoke factory once");
        }

        private static void TestA02()
        {
            var repo = new InMemoryRepo();
            repo.Items.Add(new OwnershipMetadata { PluginManaged = false, HostUniqueId = "SLAB-APP-1", ElementUniqueId = "MANUAL-1" });
            var factory = new FakeRebarFactory(repo);
            var auto = new AutoPanelRebarUseCase(new DrawSlabRebarUseCase(factory), repo);
            var panels = new List<PanelDto>
            {
                new PanelDto
                {
                    PanelId = "P1", HostUniqueId = "SLAB-APP-1", Label = "O-01",
                    Boundary = new List<Point2D> { new Point2D(0, 0), new Point2D(5000, 0), new Point2D(5000, 4000), new Point2D(0, 4000) }
                }
            };
            var specs = new List<BarSpec> { new BarSpec { BarTypeRef = "D10", ModelDiameterMm = 10, SpacingMm = 200, Role = LayerRole.BottomX, ShapeKey = ShapeKey.BottomStraight01 } };

            var run1 = auto.Execute(MakeSlab(), panels, specs, applyChanges: true);
            AssertTrue(run1.CreatedGroups == 1 && run1.ProtectedManualCount == 1, "First run should create 1 and protect manual");

            var run2 = auto.Execute(MakeSlab(), panels, specs, applyChanges: true);
            AssertTrue(run2.CreatedGroups == 0 && run2.UnchangedGroups == 1 && run2.ProtectedManualCount == 1, "Second run must be idempotent");
            AssertTrue(repo.Items.Any(i => i.ElementUniqueId == "MANUAL-1"), "Manual bar must remain untouched");
        }

        private static void TestA03()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "KL_SlabRebar_AppTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                var useCase = new GenerateShopDrawingUseCase();
                var candidates = new List<BarCandidate>
                {
                    new BarCandidate { CandidateId = "C1", BarTypeRef = "D10", ShapeKey = ShapeKey.BottomStraight01, Role = LayerRole.BottomX, DiameterMm = 10, ExpectedLengthMm = 4938, PlannedSpacingMm = 200, BarCountInSet = 21, Status = BarCandidateStatus.Valid }
                };
                var res = useCase.Execute(new DrawingGenerationRequest { SheetPrefix = "KC", OutputDirectory = tempDir, ExportExcel = true }, candidates);
                AssertTrue(res.Success && res.BbsRows.Count == 1 && res.ExportedFiles.Count == 1, "Should generate BBS and XLSX");
                AssertTrue(File.Exists(res.ExportedFiles[0]) && new FileInfo(res.ExportedFiles[0]).Length > 200, "XLSX file must exist and be non-empty");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        private static void TestA04()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), "KL_SlabRebar_BbsTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                var items = new List<KL.SlabRebar.Core.Plans.ExistingSlabRebarItem>
                {
                    new KL.SlabRebar.Core.Plans.ExistingSlabRebarItem
                    {
                        ElementUniqueId = "E1",
                        LevelName = "Lầu 1",
                        RebarShapeName = "M_01",
                        HasEndHook180 = true,
                        DiameterMm = 10,
                        BarLengthMm = 4500,
                        Quantity = 12
                    }
                };
                var rows = new KL.SlabRebar.Core.Documentation.BbsCalculator().BuildFromExisting(items);
                string xlsxPath = Path.Combine(tempDir, "Slab_BBS.xlsx");
                string written = KL.SlabRebar.Application.Services.SimpleXlsxWriter.WriteBbsWorkbook(rows, xlsxPath);
                AssertTrue(File.Exists(written) && new FileInfo(written).Length > 200, "Written .xlsx must exist");
                using (var archive = System.IO.Compression.ZipFile.OpenRead(written))
                {
                    AssertTrue(archive.GetEntry("xl/worksheets/sheet1.xml") != null, "XLSX must contain sheet1.xml");
                }
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        private static void TestA05()
        {
            var slab = MakeSlab();
            // Opening near right edge leaves a ~200mm sliver on the right of each clipped scanline.
            slab.InnerLoops.Add(new PolygonLoop
            {
                Id = "OPEN1",
                Vertices = new List<Point2D>
                {
                    new Point2D(4000, 1000), new Point2D(4740, 1000),
                    new Point2D(4740, 3000), new Point2D(4000, 3000)
                }
            });
            var useCase = new DrawSlabRebarUseCase();
            var spec = new BarSpec
            {
                BarTypeRef = "D10",
                ModelDiameterMm = 10,
                NominalDiameterMm = 10,
                CoverSideMm = 25,
                CoverBottomMm = 25,
                SpacingMm = 200,
                MinBarLengthMm = 350,
                ShapeKey = ShapeKey.BottomStraight01
            };
            var plan = useCase.BuildPlan(slab, null, spec);
            AssertTrue(plan.Candidates.All(c => c.ExpectedLengthMm >= 350), "No candidate shorter than MinBarLengthMm should be emitted");
            AssertTrue(plan.Diagnostics.Any(d => d.Code == "CLIP_SHORT_BAR_SKIPPED"), "Skipped short fragments must emit CLIP_SHORT_BAR_SKIPPED diagnostic");
        }
    }
}
