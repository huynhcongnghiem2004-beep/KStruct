using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Loader
{
    public sealed class LoaderApp : IExternalApplication
    {
        private const string KStructTabName = "KStruct";
        private const string KStructAppClassName = "SDK_HD.KStruct.App";

        private HotReloadAssemblyStore _store;
        private IExternalApplication _initialApp;

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                string loaderDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
                string targetDllPath = HotReloadAssemblyStore.ResolveTargetDllPath(loaderDir);

                _store = new HotReloadAssemblyStore(targetDllPath);
                CommandDispatcher.Store = _store;

                Assembly initialAssembly = _store.LoadInitialShadowAssembly();
                Type appType = initialAssembly.GetType(KStructAppClassName, throwOnError: true);
                _initialApp = Activator.CreateInstance(appType) as IExternalApplication;
                if (_initialApp == null)
                    throw new InvalidOperationException("Cannot instantiate " + KStructAppClassName + ".");

                Result startupResult = _initialApp.OnStartup(application);
                if (startupResult != Result.Succeeded)
                    return startupResult;

                RewireRibbonButtonsToHotReloadProxies(application, initialAssembly, _store.InitialShadowDllPath, _store.SessionShadowDirectory);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("KStruct Loader - Startup", ex.ToString());
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            Result result = Result.Succeeded;
            try
            {
                if (_initialApp != null)
                    result = _initialApp.OnShutdown(application);
            }
            catch
            {
                // Keep shutdown resilient.
            }
            finally
            {
                CommandDispatcher.Store = null;
                _store?.Dispose();
                _store = null;
            }

            return result;
        }

        private static void RewireRibbonButtonsToHotReloadProxies(
            UIControlledApplication application,
            Assembly initialAssembly,
            string initialShadowDllPath,
            string sessionShadowDirectory)
        {
            var buttons = new List<PushButton>();
            foreach (RibbonPanel panel in application.GetRibbonPanels(KStructTabName))
            {
                CollectPushButtons(panel.GetItems(), initialShadowDllPath, buttons);
            }

            if (buttons.Count == 0)
                return;

            var commands = new List<KeyValuePair<string, TransactionMode>>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (PushButton button in buttons)
            {
                if (string.IsNullOrWhiteSpace(button.ClassName) || !seen.Add(button.ClassName))
                    continue;

                TransactionMode mode = ResolveTransactionMode(initialAssembly, button.ClassName);
                commands.Add(new KeyValuePair<string, TransactionMode>(button.ClassName, mode));
            }

            Dictionary<string, string> proxyMap = ProxyCommandEmitter.EmitProxyAssembly(
                sessionShadowDirectory,
                commands,
                out string proxyDllPath);

            foreach (PushButton button in buttons)
            {
                if (proxyMap.TryGetValue(button.ClassName, out string proxyClassName))
                {
                    button.AssemblyName = proxyDllPath;
                    button.ClassName = proxyClassName;
                }
            }
        }

        private static void CollectPushButtons(
            IEnumerable<RibbonItem> items,
            string expectedAssemblyPath,
            List<PushButton> output)
        {
            if (items == null)
                return;

            string normalizedExpected = Path.GetFullPath(expectedAssemblyPath);
            foreach (RibbonItem item in items)
            {
                if (item is PulldownButton pulldown)
                {
                    // SplitButton inherits from PulldownButton, so GetItems() covers both.
                    CollectPushButtons(pulldown.GetItems(), expectedAssemblyPath, output);
                }
                else if (item is PushButton pushButton)
                {
                    if (!string.IsNullOrWhiteSpace(pushButton.AssemblyName) &&
                        string.Equals(Path.GetFullPath(pushButton.AssemblyName), normalizedExpected, StringComparison.OrdinalIgnoreCase))
                    {
                        output.Add(pushButton);
                    }
                }
            }
        }

        private static TransactionMode ResolveTransactionMode(Assembly assembly, string className)
        {
            Type type = assembly.GetType(className, throwOnError: false);
            TransactionAttribute attr = type?.GetCustomAttributes(typeof(TransactionAttribute), inherit: true)
                .OfType<TransactionAttribute>()
                .FirstOrDefault();
            return attr != null ? attr.Mode : TransactionMode.Manual;
        }
    }
}
