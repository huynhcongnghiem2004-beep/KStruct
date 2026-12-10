using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;

namespace SDK_HD.KStruct
{
    // Revit's public API creates the commands; AdWindows is used only to request
    // text visibility for these stacked buttons after the native ribbon is ready.
    internal static class FootingRibbonText
    {
        private static readonly string[] CommandIds = {
            "KStruct_FootingRebar", "KStruct_UpdateFootingRebar",
            "KStruct_CreateStripFootingDrawings", "KStruct_UpdateStripFootingDrawings",
            "KStruct_CreateIsolatedFootingSheets", "KStruct_UpdateIsolatedFootingSheets",
            "KStruct_DeleteFoundationDrawingViews"
        };

        internal static void EnableOnIdle(UIControlledApplication app)
        {
            int attempts = 0;
            EventHandler<IdlingEventArgs> handler = null;
            handler = (sender, args) =>
            {
                attempts++;
                if (TryShowText() || attempts >= 10) app.Idling -= handler;
            };
            app.Idling += handler;
        }

        private static bool TryShowText()
        {
            try
            {
                Type manager = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("Autodesk.Windows.ComponentManager", false))
                    .FirstOrDefault(t => t != null);
                object ribbon = manager?.GetProperty("Ribbon", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var tabs = Get(ribbon, "Tabs") as IEnumerable;
                if (tabs == null) return false;
                foreach (object tab in tabs)
                {
                    if (!string.Equals(Get(tab, "Name") as string, "KStruct", StringComparison.Ordinal) &&
                        !string.Equals(Get(tab, "Title") as string, "KStruct", StringComparison.Ordinal)) continue;
                    var panels = Get(tab, "Panels") as IEnumerable;
                    if (panels == null) return false;
                    foreach (object panel in panels)
                    {
                        if (!string.Equals(Get(Get(panel, "Source"), "Title") as string, "Thép móng", StringComparison.Ordinal)) continue;
                        MethodInfo find = panel.GetType().GetMethod("FindItem", new[] { typeof(string), typeof(bool) });
                        if (find == null) return false;
                        int changed = 0;
                        foreach (string id in CommandIds)
                        {
                            string nativeId = "CustomCtrl_%CustomCtrl_%KStruct%Thép móng%" + id;
                            object item = find.Invoke(panel, new object[] { nativeId, true });
                            PropertyInfo showText = item?.GetType().GetProperty("ShowText");
                            if (showText == null || !showText.CanWrite || showText.PropertyType != typeof(bool)) continue;
                            showText.SetValue(item, true);
                            changed++;
                        }
                        return changed == CommandIds.Length;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Không bật được nhãn ribbon Thép móng: " + ex.Message);
            }
            return false;
        }

        private static object Get(object value, string property) =>
            value?.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance)?.GetValue(value);
    }
}
