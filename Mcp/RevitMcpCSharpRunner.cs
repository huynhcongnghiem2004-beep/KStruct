using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Microsoft.CSharp;

namespace SDK_HD.KStruct.Mcp
{
    /// <summary>
    /// Biên dịch và thực thi mã C# Revit API động ngay trên luồng UI của Revit 2024.
    /// Cho phép AI thực hiện mọi thao tác Revit API & KStruct mà không cần biên dịch lại DLL.
    /// </summary>
    internal static class RevitMcpCSharpRunner
    {
        public static object Execute(UIApplication uiApp, UIDocument uiDoc, Document doc, Dictionary<string, object> p)
        {
            string code = RevitMcpJson.GetString(p, "code");
            if (string.IsNullOrWhiteSpace(code))
                throw new ArgumentException("Cần truyền mã C# trong tham số 'code'.");

            bool useTransaction = RevitMcpJson.GetBool(p, "useTransaction", true);
            string txName = RevitMcpJson.GetString(p, "transactionName", "KStruct MCP: Run C#");
            Dictionary<string, object> scriptArgs = RevitMcpJson.GetDict(p, "arguments")
                ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            var extraUsings = new List<string>();
            if (p != null && p.TryGetValue("usings", out object rawUsings) && rawUsings is IEnumerable<object> seq)
            {
                foreach (object item in seq)
                {
                    string u = item?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(u))
                        extraUsings.Add(u);
                }
            }

            string wrappedSource = BuildSource(code, extraUsings);
            Assembly compiled = CompileInMemory(wrappedSource);

            Type runnerType = compiled.GetType("KStructMcpDynamic.Runner");
            MethodInfo runMethod = runnerType?.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
            if (runMethod == null)
                throw new InvalidOperationException("Không tìm thấy điểm vào KStructMcpDynamic.Runner.Run.");

            if (!useTransaction)
            {
                object rawResult = InvokeMethod(runMethod, uiApp, uiDoc, doc, scriptArgs);
                return NormalizeResult(rawResult);
            }

            using (var tx = new Transaction(doc, string.IsNullOrWhiteSpace(txName) ? "KStruct MCP: Run C#" : txName))
            {
                tx.Start();
                try
                {
                    object rawResult = InvokeMethod(runMethod, uiApp, uiDoc, doc, scriptArgs);
                    if (tx.GetStatus() == TransactionStatus.Started)
                        tx.Commit();
                    return NormalizeResult(rawResult);
                }
                catch
                {
                    if (tx.GetStatus() == TransactionStatus.Started)
                        tx.RollBack();
                    throw;
                }
            }
        }

        private static object InvokeMethod(MethodInfo method, UIApplication uiApp, UIDocument uiDoc, Document doc, Dictionary<string, object> args)
        {
            try
            {
                return method.Invoke(null, new object[] { uiApp, uiDoc, doc, args });
            }
            catch (TargetInvocationException tie) when (tie.InnerException != null)
            {
                throw tie.InnerException;
            }
        }

        private static string BuildSource(string userCode, List<string> extraUsings)
        {
            var usings = new HashSet<string>(StringComparer.Ordinal)
            {
                "System",
                "System.Collections.Generic",
                "System.Globalization",
                "System.IO",
                "System.Linq",
                "System.Text",
                "Autodesk.Revit.DB",
                "Autodesk.Revit.DB.Structure",
                "Autodesk.Revit.UI",
                "Autodesk.Revit.UI.Selection",
                "SDK_HD.KStruct"
            };
            foreach (string u in extraUsings)
                usings.Add(u);

            var sb = new StringBuilder();
            foreach (string u in usings)
                sb.Append("using ").Append(u).AppendLine(";");

            sb.AppendLine();
            sb.AppendLine("namespace KStructMcpDynamic");
            sb.AppendLine("{");
            sb.AppendLine("    public static class Runner");
            sb.AppendLine("    {");
            sb.AppendLine("        private static double Mm(double ft) { return ft * 304.8; }");
            sb.AppendLine("        private static double Ft(double mm) { return mm / 304.8; }");
            sb.AppendLine("        public static object Run(UIApplication uiApp, UIDocument uiDoc, Document doc, Dictionary<string, object> args)");
            sb.AppendLine("        {");
            sb.AppendLine(userCode);
            if (!userCode.Contains("return "))
                sb.AppendLine("            return \"OK\";");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static Assembly CompileInMemory(string source)
        {
            var providerOptions = new Dictionary<string, string> { ["CompilerVersion"] = "v4.0" };
            using (var provider = new CSharpCodeProvider(providerOptions))
            {
                var cp = new CompilerParameters
                {
                    GenerateInMemory = true,
                    GenerateExecutable = false,
                    IncludeDebugInformation = false
                };

                var refPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                AddAssemblyLocation(refPaths, typeof(object).Assembly);
                AddAssemblyLocation(refPaths, typeof(Enumerable).Assembly);
                AddAssemblyLocation(refPaths, typeof(Uri).Assembly);
                AddAssemblyLocation(refPaths, typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly);
                AddAssemblyLocation(refPaths, typeof(System.Xml.XmlDocument).Assembly);
                AddAssemblyLocation(refPaths, typeof(System.Xml.Linq.XDocument).Assembly);
                AddAssemblyLocation(refPaths, typeof(Document).Assembly);
                AddAssemblyLocation(refPaths, typeof(UIApplication).Assembly);
                AddAssemblyLocation(refPaths, Assembly.GetExecutingAssembly());
                var seenModuleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Assembly loadedAsm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (loadedAsm.IsDynamic) continue;
                    string asmName = loadedAsm.GetName().Name;
                    if (!string.IsNullOrWhiteSpace(asmName) &&
                        asmName.StartsWith("KStruct.", StringComparison.OrdinalIgnoreCase) &&
                        !string.IsNullOrWhiteSpace(loadedAsm.Location) &&
                        seenModuleNames.Add(asmName))
                    {
                        AddAssemblyLocation(refPaths, loadedAsm);
                    }
                }

                foreach (string path in refPaths)
                    cp.ReferencedAssemblies.Add(path);

                CompilerResults results = provider.CompileAssemblyFromSource(cp, source);
                if (results.Errors.HasErrors)
                {
                    var err = new StringBuilder("Lỗi biên dịch C#:\n");
                    foreach (CompilerError e in results.Errors)
                    {
                        if (!e.IsWarning)
                            err.AppendLine($"  Line {e.Line}: [{e.ErrorNumber}] {e.ErrorText}");
                    }
                    throw new InvalidOperationException(err.ToString().TrimEnd());
                }

                return results.CompiledAssembly;
            }
        }

        private static void AddAssemblyLocation(HashSet<string> set, Assembly asm)
        {
            if (asm == null || asm.IsDynamic) return;
            string loc = asm.Location;
            if (!string.IsNullOrWhiteSpace(loc))
                set.Add(loc);
        }

        private static object NormalizeResult(object result)
        {
            if (result == null)
                return new Dictionary<string, object> { ["ok"] = true, ["value"] = null };

            if (result is string || result is bool || result is int || result is long || result is double ||
                result is System.Collections.IDictionary || result is System.Collections.IEnumerable)
                return result;

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["type"] = result.GetType().FullName,
                ["value"] = result.ToString()
            };
        }
    }
}
