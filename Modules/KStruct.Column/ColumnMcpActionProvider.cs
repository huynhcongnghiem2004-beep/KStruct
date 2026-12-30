using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Mcp
{
    public sealed class ColumnMcpActionProvider : IKStructMcpActionProvider
    {
        public bool TryExecute(UIApplication uiApp, UIDocument uiDoc, Document doc, string action,
            Dictionary<string, object> args, out object result)
            => RevitMcpExtendedActions.TryExecute(uiApp, uiDoc, doc, action, args, out result);
    }
}
