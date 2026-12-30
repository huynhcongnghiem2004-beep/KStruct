using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.NativeRebar
{
    /// <summary>
    /// Wrapper nạp động KStruct.StairRebar.dll để tách hẳn mô-đun cốt thép cầu thang thành DLL riêng,
    /// tương thích cả KStruct.Loader (Hot-Reload) lẫn nạp trực tiếp.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class ReinforceStraightStairCommand : IExternalCommand
    {
        private const string StairDllName = "KStruct.StairRebar.dll";
        private const string EntryTypeName = "SDK_HD.KStruct.NativeRebar.StairRebar.StairRebarEntryCommand";

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            string dllPath = ResolveStairDllPath();
            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
            {
                TaskDialog.Show("KStruct - Cốt thép cầu thang",
                    $"Không tìm thấy DLL riêng '{StairDllName}'. Hãy build lại solution/KStruct.StairRebar.csproj.");
                return Result.Failed;
            }

            try
            {
                Assembly stairAsm = Assembly.Load(File.ReadAllBytes(dllPath));
                Type entryType = stairAsm.GetType(EntryTypeName, throwOnError: true);
                if (!(Activator.CreateInstance(entryType) is IExternalCommand cmd))
                {
                    message = $"Type '{EntryTypeName}' không triển khai IExternalCommand.";
                    return Result.Failed;
                }
                return cmd.Execute(data, ref message, elements);
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Lỗi nạp KStruct.StairRebar.dll", ex.Message);
                return Result.Failed;
            }
        }

        private static string ResolveStairDllPath()
        {
            var candidates = new List<string>();

            string asmLoc = typeof(ReinforceStraightStairCommand).Assembly.Location;
            if (!string.IsNullOrEmpty(asmLoc))
            {
                string dir = Path.GetDirectoryName(asmLoc);
                if (!string.IsNullOrEmpty(dir))
                    candidates.Add(Path.Combine(dir, StairDllName));
            }

            string execLoc = Assembly.GetExecutingAssembly().Location;
            if (!string.IsNullOrEmpty(execLoc))
            {
                string dir = Path.GetDirectoryName(execLoc);
                if (!string.IsNullOrEmpty(dir))
                    candidates.Add(Path.Combine(dir, StairDllName));
            }

            // Fallback cho Hot-Reload shadow-copy: kiểm tra các thư mục build chuẩn và AppData Loader
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrEmpty(appData))
                candidates.Add(Path.Combine(appData, "KStruct", "Loader", StairDllName));

            candidates.Add(Path.Combine(@"d:\SDK_HD\KStruct\bin\Release", StairDllName));
            candidates.Add(Path.Combine(@"d:\SDK_HD\KStruct\bin\Debug", StairDllName));

            foreach (string path in candidates)
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    return path;
            }

            return null;
        }
    }
}
