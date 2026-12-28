using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Units;

namespace KL.SlabRebar.Revit2024.Rebar
{
    public sealed class RevitRebarFactory : IRebarFactory
    {
        private readonly Document _doc;
        private readonly IRebarRepository _repository;

        public RevitRebarFactory(Document doc, IRebarRepository repository)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
            _repository = repository;
        }

        public CreateRebarResult CreateNativeRebar(RebarPlan plan, OwnershipMetadata metadata)
        {
            var result = new CreateRebarResult();
            var host = _doc.GetElement(plan.HostUniqueId);
            if (host == null)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "HOST_NOT_FOUND",
                    Message = $"Không tìm thấy host {plan.HostUniqueId}."
                });
                return result;
            }

            var barType = new FilteredElementCollector(_doc)
                .OfClass(typeof(RebarBarType))
                .Cast<RebarBarType>()
                .FirstOrDefault(t => t.Name == plan.Spec.BarTypeRef)
                ?? new FilteredElementCollector(_doc).OfClass(typeof(RebarBarType)).Cast<RebarBarType>().FirstOrDefault();

            if (barType == null)
            {
                result.Diagnostics.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "NO_REBAR_BAR_TYPE",
                    Message = "Dự án chưa có RebarBarType hợp lệ."
                });
                return result;
            }

            using (var tg = new TransactionGroup(_doc, "KL Slab Rebar 3.0"))
            {
                tg.Start();
                try
                {
                    using (var tx = new Transaction(_doc, "Create Native Slab Rebar"))
                    {
                        tx.Start();
                        foreach (var c in plan.Candidates.Where(x => x.Status == BarCandidateStatus.Valid))
                        {
                            var curves = new List<Curve>();
                            foreach (var seg in c.CenterlineCurves)
                            {
                                var p0 = new XYZ(UnitConverter.MmToFeet(seg.Start.X), UnitConverter.MmToFeet(seg.Start.Y), UnitConverter.MmToFeet(seg.Start.Z));
                                var p1 = new XYZ(UnitConverter.MmToFeet(seg.End.X), UnitConverter.MmToFeet(seg.End.Y), UnitConverter.MmToFeet(seg.End.Z));
                                if (p0.DistanceTo(p1) > _doc.Application.ShortCurveTolerance)
                                    curves.Add(Line.CreateBound(p0, p1));
                            }

                            if (curves.Count == 0) continue;

                            var rebar = Autodesk.Revit.DB.Structure.Rebar.CreateFromCurves(
                                _doc,
                                RebarStyle.Standard,
                                barType,
                                null,
                                null,
                                host,
                                XYZ.BasisZ,
                                curves,
                                RebarHookOrientation.Left,
                                RebarHookOrientation.Left,
                                useExistingShapeIfPossible: true,
                                createNewShape: true);

                            if (rebar != null)
                            {
                                result.CreatedElementIds.Add(rebar.UniqueId);
                                _repository?.SaveOwnership(rebar.UniqueId, metadata);
                            }
                        }

                        _doc.Regenerate();
                        tx.Commit();
                    }

                    tg.Assimilate();
                    result.Success = result.CreatedElementIds.Count > 0;
                    result.ActualBarCount = result.CreatedElementIds.Count;
                }
                catch (Exception ex)
                {
                    tg.RollBack();
                    result.Success = false;
                    result.Diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Error,
                        Code = "REVIT_CREATE_FAILED",
                        Message = $"Đã rollback giao dịch do lỗi: {ex.Message}"
                    });
                }
            }

            return result;
        }
    }
}
