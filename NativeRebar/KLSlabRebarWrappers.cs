using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.NativeRebar
{
    [Transaction(TransactionMode.Manual)]
    public sealed class KLSlabRebarClassicWrapperCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
            => new global::KL.SlabRebar.Revit2024.Commands.SlabRebarCommand().Execute(commandData, ref message, elements);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class KLSlabRebarPanelManagerWrapperCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
            => new global::KL.SlabRebar.Revit2024.Commands.PanelManagerCommand().Execute(commandData, ref message, elements);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class KLSlabRebarReviewWrapperCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
            => new global::KL.SlabRebar.Revit2024.Commands.ReviewCommand().Execute(commandData, ref message, elements);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class KLSlabRebarShopDrawingWrapperCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
            => new global::KL.SlabRebar.Revit2024.Commands.ShopDrawingCommand().Execute(commandData, ref message, elements);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class KLSlabRebarUpdateShopDrawingWrapperCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
            => new global::KL.SlabRebar.Revit2024.Commands.UpdateShopDrawingCommand().Execute(commandData, ref message, elements);
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class KLSlabRebarSettingsWrapperCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
            => new global::KL.SlabRebar.Revit2024.Commands.SettingsCommand().Execute(commandData, ref message, elements);
    }
}
