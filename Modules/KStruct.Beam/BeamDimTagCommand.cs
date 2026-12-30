using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.DB.Structure;

namespace SDK_HD.KStruct.NativeDocumentation
{
    [Transaction(TransactionMode.Manual)]
    public sealed class BeamDimTagCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
            => PlanDimTag.Run(data, ref message, "Dim Tag Dầm", e =>
                PlanDimTag.InCategory(e, BuiltInCategory.OST_StructuralFraming) && e is FamilyInstance beam &&
                beam.StructuralType == StructuralType.Beam);
    }
}
