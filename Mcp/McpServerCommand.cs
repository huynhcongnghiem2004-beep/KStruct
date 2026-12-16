using System;
using System.IO;
using System.Reflection;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Mcp
{
    /// <summary>
    /// Lệnh Ribbon bật/tắt Revit MCP Server và kiểm tra trạng thái kết nối với Antigravity.
    /// </summary>
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class McpServerCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                RevitMcpBridge bridge = RevitMcpBridge.Instance;
                bool running = bridge.IsRunning;

                var dialog = new TaskDialog("KStruct - Kết nối Revit MCP")
                {
                    MainInstruction = running
                        ? $"Revit MCP Server đang chạy tại 127.0.0.1:{bridge.Port}"
                        : "Revit MCP Server hiện đang dừng",
                    MainContent =
                        "AI (Antigravity / Cursor / Claude) kết nối vào Revit qua Node.js STDIO proxy -> TCP 127.0.0.1:" + bridge.Port + ".\n" +
                        (string.IsNullOrEmpty(bridge.LastError) ? string.Empty : $"\nLỗi gần nhất: {bridge.LastError}\n") +
                        "\nCấu hình Antigravity: ~/.gemini/config/mcp_config.json (server: \"revit\")",
                    CommonButtons = TaskDialogCommonButtons.Close
                };

                dialog.AddCommandLink(
                    TaskDialogCommandLinkId.CommandLink1,
                    running ? "Dừng Revit MCP Server" : "Khởi động Revit MCP Server");
                dialog.AddCommandLink(
                    TaskDialogCommandLinkId.CommandLink2,
                    "Xem hướng dẫn cấu hình mcp_config.json");

                TaskDialogResult choice = dialog.Show();
                if (choice == TaskDialogResult.CommandLink1)
                {
                    if (running)
                    {
                        bridge.Stop();
                        TaskDialog.Show("KStruct - Revit MCP", "Đã dừng Revit MCP Server.");
                    }
                    else
                    {
                        bridge.Start();
                        TaskDialog.Show("KStruct - Revit MCP", $"Đã khởi động Revit MCP Server tại 127.0.0.1:{bridge.Port}.");
                    }
                }
                else if (choice == TaskDialogResult.CommandLink2)
                {
                    string asmLocation = Assembly.GetExecutingAssembly().Location;
                    string dllDir = !string.IsNullOrWhiteSpace(asmLocation)
                        ? Path.GetDirectoryName(asmLocation) ?? string.Empty
                        : Environment.GetEnvironmentVariable("KSTRUCT_ASSEMBLY_DIR") ?? string.Empty;
                    string serverPath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "KStruct", "McpServer", "revit-mcp-server.js");
                    string configPath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        ".gemini", "config", "mcp_config.json");

                    var info = new StringBuilder();
                    info.AppendLine("1. File proxy Node.js:");
                    info.AppendLine("   " + serverPath);
                    info.AppendLine();
                    info.AppendLine("2. File cấu hình Antigravity:");
                    info.AppendLine("   " + configPath);
                    info.AppendLine();
                    info.AppendLine("3. Chạy script cài đặt tự động trong thư mục repo KStruct:");
                    info.AppendLine("   .\\Mcp\\Install-RevitMcp.ps1");
                    info.AppendLine();
                    info.AppendLine("Thư mục DLL hiện tại: " + dllDir);

                    TaskDialog.Show("KStruct - Cấu hình Revit MCP", info.ToString());
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.ToString();
                TaskDialog.Show("KStruct - Lỗi MCP", ex.Message);
                return Result.Failed;
            }
        }
    }
}
