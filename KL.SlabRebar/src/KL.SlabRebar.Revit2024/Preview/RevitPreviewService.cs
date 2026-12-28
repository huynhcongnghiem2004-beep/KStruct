using Autodesk.Revit.DB;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Revit2024.Preview
{
    /// <summary>
    /// Non-destructive preview service (does not commit permanent elements to the model).
    /// </summary>
    public sealed class RevitPreviewService : IPreviewService
    {
        private readonly Document _doc;

        public RevitPreviewService(Document doc)
        {
            _doc = doc;
        }

        public void ShowPreview(RebarPlan plan)
        {
            // Transient preview only; no permanent elements created in the Revit document.
        }

        public void ClearPreview()
        {
            // No persistent elements to clean up.
        }
    }
}
