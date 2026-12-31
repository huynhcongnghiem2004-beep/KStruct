extern alias ColumnModule;

using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using PlanDimTag = ColumnModule::SDK_HD.KStruct.NativeDocumentation.PlanDimTag;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.Manual)]
    public sealed class FootingDimTagCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => PlanDimTag.Run(data, ref message, "Dim Tag Móng", e =>
                PlanDimTag.InCategory(e, BuiltInCategory.OST_StructuralFoundation) && !PlanDimTag.IsPile(e));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class PileDimTagCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => PileDimTagWorkflow.Run(data, ref message);
    }
}
