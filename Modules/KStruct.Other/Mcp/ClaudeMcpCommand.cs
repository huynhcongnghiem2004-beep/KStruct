using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Mcp
{
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class ClaudeMcpCommand : IExternalCommand
    {
        // The hot-reload loader may have loaded several copies. Use the bridge
        // owning the live listener, not an uninitialized copy of the singleton.
        private static object RunningBridge()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name == "KStruct"))
            {
                var type = asm.GetType(typeof(RevitMcpBridge).FullName);
                var bridge = type?.GetProperty("Instance")?.GetValue(null);
                if (bridge != null && true.Equals(type.GetProperty("IsRunning")?.GetValue(bridge))
                    && 9878.Equals(type.GetProperty("Port")?.GetValue(bridge))) return bridge;
            }
            return null;
        }

        private static int Configure(bool checkOnly, out string output)
        {
            string node = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe");
            if (!File.Exists(node)) throw new FileNotFoundException("Chưa tìm thấy Node.js.", node);
            var asm = typeof(ClaudeMcpCommand).Assembly;
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KStruct", "McpServer");
            var proxy = Path.Combine(dir, "revit-mcp-server.js");
            if (!File.Exists(proxy) && !checkOnly)
            {
                Directory.CreateDirectory(dir);
                using (var source = asm.GetManifestResourceStream("KStruct.Mcp.Proxy"))
                using (var dest = new FileStream(proxy, FileMode.CreateNew, FileAccess.Write))
                    source.CopyTo(dest);
            }
            if (!File.Exists(proxy)) { output = "Chưa có proxy KStruct."; return 2; }
            string script;
            using (var reader = new StreamReader(asm.GetManifestResourceStream("KStruct.Mcp.ClaudeSetup"), Encoding.UTF8))
                script = reader.ReadToEnd();
            var start = new ProcessStartInfo(node, checkOnly ? "- --check" : "-")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = dir
            };
            using (var proc = Process.Start(start))
            {
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var stderr = proc.StandardError.ReadToEndAsync();
                proc.StandardInput.Write(script);
                proc.StandardInput.Close();
                if (!proc.WaitForExit(8000)) { proc.Kill(); throw new TimeoutException("Node.js không phản hồi."); }
                output = (proc.ExitCode == 1 ? stderr.Result : stdout.Result).Trim();
                if (output.Length > 600) output = output.Substring(0, 600);
                return proc.ExitCode;
            }
        }

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                bool running = RunningBridge() != null;
                int status = Configure(true, out string info);
                var dlg = new TaskDialog("KStruct | Claude MCP")
                {
                    MainInstruction = running ? "Cầu nối Revit đang chạy • 127.0.0.1:9878" : "Cầu nối Revit chưa chạy",
                    MainContent = (status == 0 ? "Claude Desktop đã có cấu hình Revit." : "Cần kiểm tra cấu hình Claude Desktop.")
                        + "\n" + info + "\n\nSau khi cài đặt, thoát hẳn Claude và mở lại. MCP có thể đọc, sửa mô hình và chạy C# trong Revit.",
                    CommonButtons = TaskDialogCommonButtons.Close
                };
                dlg.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Mở Claude Desktop");
                dlg.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Bật cầu nối và thiết lập Claude MCP");
                var action = dlg.Show();
                if (action == TaskDialogResult.CommandLink1)
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                        @"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude") { UseShellExecute = false });
                if (action == TaskDialogResult.CommandLink2)
                {
                    if (!running) RevitMcpBridge.Instance.InitializeAndStart();
                    if (RunningBridge() == null) throw new InvalidOperationException("Không mở được cầu nối tại cổng 9878.");
                    int result = Configure(false, out info);
                    TaskDialog.Show("KStruct | Claude MCP", (result == 0 ? "Đã cấu hình. Hãy thoát hẳn Claude rồi mở lại." : "Chưa cài được cấu hình.") + "\n" + info);
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("KStruct | Claude MCP", ex.GetBaseException().Message);
                return Result.Cancelled;
            }
        }
    }
}
