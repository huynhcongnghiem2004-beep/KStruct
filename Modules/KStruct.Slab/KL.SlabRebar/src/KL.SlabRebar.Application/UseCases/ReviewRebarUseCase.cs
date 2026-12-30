using System.Collections.Generic;
using KL.SlabRebar.Core.Models;
using KL.SlabRebar.Core.Validation;

namespace KL.SlabRebar.Application.UseCases
{
    public sealed class ReviewRebarUseCase
    {
        private readonly PlanValidator _validator = new PlanValidator();

        public List<ReviewResult> Review(SlabGeometryDto slab, RebarPlan plan)
        {
            return _validator.ValidatePlan(slab, plan);
        }
    }
}
