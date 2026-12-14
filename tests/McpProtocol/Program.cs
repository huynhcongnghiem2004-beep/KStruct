using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using SDK_HD.KStruct.Mcp;

internal static class Program
{
    private static void Main()
    {
        TestJsonRoundTrip();
        TestTcpServerRoundTrip();
        TestNodeProxyIntegration();
        Console.WriteLine("PASS: Revit MCP JSON, TCP server, and Node.js STDIO proxy checks succeeded.");
    }

    private static void TestJsonRoundTrip()
    {
        string raw = "{\"id\":42,\"method\":\"query_elements\",\"params\":{\"category\":\"StructuralColumns\",\"maxCount\":50,\"activeViewOnly\":true,\"elementIds\":[101,202],\"startMm\":[0,3500.5],\"note\":\"Cột \\\"C1\\\" tầng 1\"}}";
        RevitMcpRequest req = RevitMcpJson.ParseRequest(raw);
        Require(Convert.ToInt64(req.Id) == 42L, "Request id mismatch");
        Require(req.Method == "query_elements", "Method mismatch");
        Require(RevitMcpJson.GetString(req.Params, "category") == "StructuralColumns", "Category mismatch");
        Require(RevitMcpJson.GetInt(req.Params, "maxCount") == 50, "maxCount mismatch");
        Require(RevitMcpJson.GetBool(req.Params, "activeViewOnly"), "activeViewOnly mismatch");
        Require(RevitMcpJson.GetString(req.Params, "note") == "Cột \"C1\" tầng 1", "Escaped Unicode string mismatch");

        List<long> ids = RevitMcpJson.GetLongList(req.Params, "elementIds");
        Require(ids.Count == 2 && ids[0] == 101 && ids[1] == 202, "elementIds mismatch");

        List<double> coords = RevitMcpJson.GetDoubleList(req.Params, "startMm");
        Require(coords.Count == 2 && Math.Abs(coords[1] - 3500.5) < 1e-6, "startMm mismatch");

        string serialized = RevitMcpJson.SerializeResponse(42, new Dictionary<string, object>
        {
            ["ok"] = true,
            ["nanVal"] = double.NaN,
            ["title"] = "Dự án KStruct"
        }, null);
        var parsed = RevitMcpJson.Parse(serialized) as Dictionary<string, object>;
        Require(parsed != null && parsed.ContainsKey("result"), "Serialized response missing result");
        var res = parsed["result"] as Dictionary<string, object>;
        Require(res != null && res["nanVal"] == null && (string)res["title"] == "Dự án KStruct", "Serialized result values mismatch");
    }

    private static void TestTcpServerRoundTrip()
    {
        using var server = new RevitMcpTcpServer(req =>
        {
            if (req.Method == "get_model_info")
                return new Dictionary<string, object> { ["title"] = "TestModel.rvt", ["levels"] = 3 };
            if (req.Method == "fail_me")
                throw new InvalidOperationException("Simulated Revit error");
            return new Dictionary<string, object> { ["echo"] = req.Method };
        }, port: 0);

        server.Start();
        Require(server.IsRunning && server.Port > 0, "TCP server failed to bind ephemeral port");

        string okReply = SendTcpLine(server.Port, "{\"id\":1,\"method\":\"get_model_info\",\"params\":{}}");
        var okObj = RevitMcpJson.Parse(okReply) as Dictionary<string, object>;
        var okResult = okObj?["result"] as Dictionary<string, object>;
        Require(okResult != null && (string)okResult["title"] == "TestModel.rvt", "TCP ok response mismatch: " + okReply);

        string errReply = SendTcpLine(server.Port, "{\"id\":2,\"method\":\"fail_me\",\"params\":{}}");
        var errObj = RevitMcpJson.Parse(errReply) as Dictionary<string, object>;
        Require(errObj != null && (string)errObj["error"] == "Simulated Revit error", "TCP error response mismatch: " + errReply);
    }

    private static void TestNodeProxyIntegration()
    {
        string repoRoot = FindRepoRoot();
        string proxyScript = Path.Combine(repoRoot, "Mcp", "revit-mcp-server.js");
        Require(File.Exists(proxyScript), "Missing Mcp/revit-mcp-server.js");

        string nodeExe = FindNodeExecutable();
        if (nodeExe == null)
        {
            Console.WriteLine("SKIP: node not found in PATH; skipping Node.js STDIO proxy integration test.");
            return;
        }

        using var server = new RevitMcpTcpServer(req => new Dictionary<string, object>
        {
            ["method"] = req.Method,
            ["title"] = "KStruct_Demo.rvt"
        }, port: 0);
        server.Start();

        var psi = new ProcessStartInfo
        {
            FileName = nodeExe,
            Arguments = "\"" + proxyScript + "\"",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false)
        };
        psi.Environment["REVIT_MCP_PORT"] = server.Port.ToString();

        using var proc = Process.Start(psi);
        Require(proc != null, "Failed to start node process");

        try
        {
            proc.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{}}");
            proc.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\",\"params\":{}}");
            proc.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"revit_get_model_info\",\"arguments\":{}}}");
            proc.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"revit_run_csharp\",\"arguments\":{\"code\":\"return doc.Title;\"}}}");
            proc.StandardInput.Close();

            var lines = new[]
            {
                proc.StandardOutput.ReadLine(),
                proc.StandardOutput.ReadLine(),
                proc.StandardOutput.ReadLine(),
                proc.StandardOutput.ReadLine()
            };
            proc.WaitForExit(5000);

            string line1 = Array.Find(lines, l => l != null && l.Contains("\"id\":1"));
            string line2 = Array.Find(lines, l => l != null && l.Contains("\"id\":2"));
            string line3 = Array.Find(lines, l => l != null && l.Contains("\"id\":3"));
            string line4 = Array.Find(lines, l => l != null && l.Contains("\"id\":4"));

            Require(line1 != null && line1.Contains("kstruct-revit-mcp"), "initialize response invalid: " + line1);
            Require(line2 != null && line2.Contains("revit_get_model_info") && line2.Contains("revit_execute_action") && line2.Contains("revit_run_csharp"), "tools/list response invalid: " + line2);
            Require(line3 != null && line3.Contains("KStruct_Demo.rvt") && line3.Contains("\"isError\":false"), "tools/call response invalid: " + line3);
            Require(line4 != null && line4.Contains("run_csharp") && line4.Contains("\"isError\":false"), "revit_run_csharp response invalid: " + line4);
        }
        finally
        {
            if (!proc.HasExited)
                try { proc.Kill(); } catch { }
        }
    }

    private static string SendTcpLine(int port, string payload)
    {
        using var client = new TcpClient("127.0.0.1", port);
        using NetworkStream stream = client.GetStream();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true) { NewLine = "\n", AutoFlush = true };
        using var reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, leaveOpen: true);
        writer.WriteLine(payload);
        return reader.ReadLine();
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "KStruct.csproj")))
            dir = dir.Parent;
        if (dir == null) throw new InvalidOperationException("Cannot locate KStruct repo root.");
        return dir.FullName;
    }

    private static string FindNodeExecutable()
    {
        string[] candidates =
        {
            @"C:\Program Files\nodejs\node.exe",
            "node"
        };
        foreach (string c in candidates)
        {
            try
            {
                if (Path.IsPathRooted(c) && !File.Exists(c)) continue;
                var psi = new ProcessStartInfo
                {
                    FileName = c,
                    Arguments = "--version",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                if (p != null && p.WaitForExit(3000) && p.ExitCode == 0)
                    return c;
            }
            catch { }
        }
        return null;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
