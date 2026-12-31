using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Mcp
{
    public interface IKStructMcpActionProvider
    {
        bool TryExecute(UIApplication uiApp, UIDocument uiDoc, Document doc, string action,
            Dictionary<string, object> args, out object result);
    }
}
