using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct
{
    [Transaction(TransactionMode.Manual)]
    public class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            TaskDialog.Show("KStruct", "Bản kiểm tra hoạt động Revit 2024.\nCác lệnh hiện chọn Family Type đầu tiên có sẵn trong project.\nGiao diện WPF chọn Type/Level/Offset sẽ được phát triển riêng.");
            return Result.Succeeded;
        }
    }
}
