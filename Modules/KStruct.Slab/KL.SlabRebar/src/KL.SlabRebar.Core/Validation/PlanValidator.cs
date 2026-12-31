using System.Collections.Generic;
using System.Linq;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Validation
{
    public sealed class PlanValidator
    {
        private readonly CoverValidator _coverValidator = new CoverValidator();
        private readonly CollisionDetector _collisionDetector = new CollisionDetector();

        public List<ReviewResult> ValidatePlan(SlabGeometryDto slab, RebarPlan plan)
        {
            var issues = new List<ReviewResult>();
            if (plan == null || plan.Spec == null)
            {
                issues.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "PLAN_NULL",
                    Message = "Kế hoạch bố trí thép trống."
                });
                return issues;
            }

            issues.AddRange(_coverValidator.Validate(slab, plan.Spec, plan.Candidates));
            issues.AddRange(_collisionDetector.Detect(plan.Candidates));

            int validCount = plan.Candidates.Count(c => c.Status == BarCandidateStatus.Valid);
            if (validCount == 0)
            {
                issues.Add(new ReviewResult
                {
                    Severity = ReviewSeverity.Error,
                    Code = "PLAN_NO_VALID_BARS",
                    Message = "Không có thanh thép hợp lệ nào được tạo trong kế hoạch."
                });
            }

            return issues;
        }
    }
}
