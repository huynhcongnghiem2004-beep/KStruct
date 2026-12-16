using System;
using System.CodeDom.Compiler;
using System.IO;
using System.Reflection;
using Microsoft.CSharp;
using SDK_HD.KStruct.Loader;

internal static class Program
{
    private static void Main()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "KStructHotReloadTest_" + Guid.NewGuid().ToString("N"));
        string sourceDir = Path.Combine(tempRoot, "source");
        string shadowRoot = Path.Combine(tempRoot, "shadow");
        string configDir = Path.Combine(tempRoot, "loader");

        Directory.CreateDirectory(sourceDir);
        Directory.CreateDirectory(shadowRoot);
        Directory.CreateDirectory(configDir);

        string sourceDll = Path.Combine(sourceDir, "KStructHotReloadSample.dll");
        string resourceDir = Path.Combine(sourceDir, "Resources", "SlabModules", "UBoot");
        Directory.CreateDirectory(resourceDir);
        File.WriteAllText(Path.Combine(resourceDir, "marker.txt"), "ok");

        try
        {
            // 1. Test config & env resolution
            string configPath = Path.Combine(configDir, HotReloadAssemblyStore.ConfigFileName);
            File.WriteAllText(configPath, "{\"targetDll\": \"" + sourceDll.Replace("\\", "\\\\") + "\"}");
            Environment.SetEnvironmentVariable(HotReloadAssemblyStore.TargetDllEnvVar, null);
            string resolvedFromConfig = HotReloadAssemblyStore.ResolveTargetDllPath(configDir);
            Require(string.Equals(resolvedFromConfig, Path.GetFullPath(sourceDll), StringComparison.OrdinalIgnoreCase),
                "Config targetDll resolution failed: " + resolvedFromConfig);

            // 2. Compile v1 and load via initial shadow copy
            CompileSampleAssembly(sourceDll, "v1");
            using (var store = new HotReloadAssemblyStore(sourceDll, shadowRoot, "KStructHotReloadSample", registerAssemblyResolve: true))
            {
                Assembly asm1 = store.LoadInitialShadowAssembly();
                Require(InvokeVersion(asm1) == "v1", "Expected initial shadow assembly to return v1.");
                Require(File.Exists(Path.Combine(store.SessionShadowDirectory, "Resources", "SlabModules", "UBoot", "marker.txt")),
                    "Companion Resources folder must be copied to shadow directory.");
                Require(string.Equals(Environment.GetEnvironmentVariable(HotReloadAssemblyStore.AssemblyDirEnvVar), sourceDir, StringComparison.OrdinalIgnoreCase),
                    "KSTRUCT_ASSEMBLY_DIR must point to the source directory.");

                // 3. Verify source DLL is NOT locked while v1 is loaded
                using (var exclusive = new FileStream(sourceDll, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Require(exclusive.Length > 0, "Source DLL should be readable and unlocked.");
                }

                // 4. Unchanged DLL should not trigger reload
                Assembly asm1Again = store.GetLatestAssembly(out bool reloadedBeforeBuild);
                Require(!reloadedBeforeBuild, "Unchanged source DLL must not trigger hot-reload.");
                Require(ReferenceEquals(asm1, asm1Again), "Expected cached assembly instance when unchanged.");

                // 5. Overwrite source DLL with v2 while v1 is still loaded (simulating build while Revit is open)
                CompileSampleAssembly(sourceDll, "v2");
                File.SetLastWriteTimeUtc(sourceDll, DateTime.UtcNow.AddSeconds(2));

                Assembly asm2 = store.GetLatestAssembly(out bool reloadedAfterBuild);
                Require(reloadedAfterBuild, "Updated source DLL must trigger hot-reload.");
                Require(store.ReloadCount == 1, "Expected ReloadCount == 1, got " + store.ReloadCount);
                Require(InvokeVersion(asm2) == "v2", "Expected hot-reloaded assembly to return v2.");

                // 6. Calling again without another rebuild should reuse v2
                Assembly asm2Again = store.GetLatestAssembly(out bool reloadedSecondCall);
                Require(!reloadedSecondCall, "Second call without changes must not reload again.");
                Require(InvokeVersion(asm2Again) == "v2", "Expected cached v2 assembly.");
            }

            Console.WriteLine("PASS: HotReloadAssemblyStore shadow-copy, unlocked overwrite, and hot-reload verified.");
        }
        finally
        {
            Environment.SetEnvironmentVariable(HotReloadAssemblyStore.TargetDllEnvVar, null);
            Environment.SetEnvironmentVariable(HotReloadAssemblyStore.AssemblyDirEnvVar, null);
            try { Directory.Delete(sourceDir, recursive: true); } catch { }
            try { Directory.Delete(configDir, recursive: true); } catch { }
        }
    }

    private static void CompileSampleAssembly(string outputPath, string versionToken)
    {
        string source = @"
namespace SampleHotReload
{
    public static class Probe
    {
        public static string GetVersion() { return """ + versionToken + @"""; }
    }
}";
        using (var provider = new CSharpCodeProvider())
        {
            var parameters = new CompilerParameters
            {
                GenerateExecutable = false,
                GenerateInMemory = false,
                OutputAssembly = outputPath,
                IncludeDebugInformation = true
            };
            CompilerResults results = provider.CompileAssemblyFromSource(parameters, source);
            if (results.Errors.HasErrors)
                throw new InvalidOperationException("Sample compile failed: " + results.Errors[0].ErrorText);
        }
    }

    private static string InvokeVersion(Assembly assembly)
    {
        Type probe = assembly.GetType("SampleHotReload.Probe", throwOnError: true);
        MethodInfo method = probe.GetMethod("GetVersion", BindingFlags.Public | BindingFlags.Static);
        return method.Invoke(null, null) as string;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }
}
