using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Loader
{
    public sealed class HotReloadApp : IExternalApplication
    {
        private object _innerApp;
        private MethodInfo _onShutdown;

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                HotReloadRuntime.Initialize();
                Assembly asm = HotReloadRuntime.EnsureLatestAssembly();
                if (asm == null)
                {
                    TaskDialog.Show("KStruct Hot-Reload", "Không tìm thấy KStruct.dll tại:\n" + HotReloadRuntime.TargetDllPath);
                    return Result.Failed;
                }

                Dictionary<string, string> proxyMap;
                string proxyDll = HotReloadRuntime.BuildProxyAssembly(
                    HotReloadRuntime.GetCommandAssemblies(asm), out proxyMap);

                Type appType = asm.GetType("SDK_HD.KStruct.App", throwOnError: true);
                MethodInfo cfgMethod = appType.GetMethod("ConfigureHotReload",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (cfgMethod != null)
                {
                    Func<string, string> mapper = orig =>
                        orig != null && proxyMap.TryGetValue(orig, out string mapped) ? mapped : orig;
                    cfgMethod.Invoke(null, new object[] { proxyDll, mapper });
                }

                _innerApp = Activator.CreateInstance(appType);
                MethodInfo onStartup = appType.GetMethod("OnStartup", new[] { typeof(UIControlledApplication) });
                _onShutdown = appType.GetMethod("OnShutdown", new[] { typeof(UIControlledApplication) });
                return (Result)onStartup.Invoke(_innerApp, new object[] { application });
            }
            catch (Exception ex)
            {
                TaskDialog.Show("KStruct Hot-Reload Startup Error", ex.ToString());
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            try
            {
                if (_innerApp != null && _onShutdown != null)
                    return (Result)_onShutdown.Invoke(_innerApp, new object[] { application });
            }
            catch { }
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public abstract class HotReloadCommandBase : IExternalCommand
    {
        protected abstract string TargetTypeName { get; }

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                Assembly asm = HotReloadRuntime.EnsureLatestAssembly();
                if (asm == null)
                {
                    message = "Không tìm thấy KStruct.dll tại: " + HotReloadRuntime.TargetDllPath;
                    return Result.Failed;
                }

                Type targetType = HotReloadRuntime.ResolveCommandType(TargetTypeName);
                if (targetType == null)
                {
                    message = "Không tìm thấy lệnh '" + TargetTypeName + "' trong host hoặc module assemblies mới nhất.";
                    return Result.Failed;
                }

                object instance = Activator.CreateInstance(targetType);
                IExternalCommand cmd = instance as IExternalCommand;
                if (cmd == null)
                {
                    message = "Lớp '" + TargetTypeName + "' không cài đặt IExternalCommand.";
                    return Result.Failed;
                }

                return cmd.Execute(commandData, ref message, elements);
            }
            catch (TargetInvocationException tie)
            {
                Exception inner = tie.InnerException ?? tie;
                message = inner.Message;
                TaskDialog.Show("KStruct Hot-Reload", inner.ToString());
                return Result.Failed;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("KStruct Hot-Reload", ex.ToString());
                return Result.Failed;
            }
        }
    }

    internal static class HotReloadRuntime
    {
        private const string LegacyStairAssemblyName = "KStruct.StairRebar.dll";
        private static readonly object Sync = new object();
        private static bool _initialized;
        private static Assembly _currentAssembly;
        private static string _currentVersionDir;
        private static readonly Dictionary<string, Assembly> _loadedDependencies = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        private static string _loadedSignature = string.Empty;
        private static string _shadowRoot;

        internal static string TargetDllPath { get; private set; }

        internal static void Initialize()
        {
            lock (Sync)
            {
                if (_initialized) return;

                string loaderDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppDomain.CurrentDomain.BaseDirectory;
                string configFile = Path.Combine(loaderDir, "kstruct-target.txt");
                if (File.Exists(configFile))
                {
                    string configured = File.ReadAllText(configFile).Trim();
                    if (!string.IsNullOrWhiteSpace(configured))
                        TargetDllPath = configured;
                }
                if (string.IsNullOrWhiteSpace(TargetDllPath))
                {
                    // Default: sibling ..\Debug\KStruct.dll relative to bin\Loader\
                    TargetDllPath = Path.GetFullPath(Path.Combine(loaderDir, "..", "Debug", "KStruct.dll"));
                }

                _shadowRoot = Path.Combine(Path.GetTempPath(), "KStruct_HotReload");
                Directory.CreateDirectory(_shadowRoot);
                TryCleanupOldShadowDirs(_shadowRoot);

                AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
                _initialized = true;
            }
        }

        internal static Assembly EnsureLatestAssembly()
        {
            lock (Sync)
            {
                if (!File.Exists(TargetDllPath))
                    return _currentAssembly;

                string sourceDir = Path.GetDirectoryName(TargetDllPath);
                string currentSig = ComputeDirectorySignature(sourceDir);
                if (_currentAssembly != null && string.Equals(currentSig, _loadedSignature, StringComparison.Ordinal))
                    return _currentAssembly;

                string versionDir = Path.Combine(_shadowRoot, "v_" + DateTime.UtcNow.Ticks + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Directory.CreateDirectory(versionDir);

                string shadowDll = Path.Combine(versionDir, "KStruct.dll");
                File.Copy(TargetDllPath, shadowDll, overwrite: true);

                // Copy companion assemblies from the host directory and the Modules subdirectory.
                var companionPaths = new List<string>();
                string modulesSourceDir = Path.Combine(sourceDir, "Modules");
                var moduleAssemblyNames = Directory.Exists(modulesSourceDir)
                    ? new HashSet<string>(Directory.GetFiles(modulesSourceDir, "*.dll")
                        .Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var dependencyDirectories = new List<string> { sourceDir };
                if (Directory.Exists(modulesSourceDir))
                    dependencyDirectories.Add(modulesSourceDir);

                foreach (string dependencyDirectory in dependencyDirectories)
                {
                    string versionDependencyDir = string.Equals(dependencyDirectory, modulesSourceDir, StringComparison.OrdinalIgnoreCase)
                        ? Path.Combine(versionDir, "Modules")
                        : versionDir;
                    Directory.CreateDirectory(versionDependencyDir);

                    foreach (string depFile in Directory.GetFiles(dependencyDirectory, "*.pdb"))
                    {
                        try { File.Copy(depFile, Path.Combine(versionDependencyDir, Path.GetFileName(depFile)), overwrite: true); } catch { }
                    }

                    foreach (string depDll in Directory.GetFiles(dependencyDirectory, "*.dll"))
                    {
                        string fileName = Path.GetFileName(depDll);
                        if (string.Equals(dependencyDirectory, sourceDir, StringComparison.OrdinalIgnoreCase) &&
                            (moduleAssemblyNames.Contains(fileName) ||
                             string.Equals(fileName, LegacyStairAssemblyName, StringComparison.OrdinalIgnoreCase)))
                            continue;
                        if (string.Equals(fileName, "KStruct.dll", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string dest = Path.Combine(versionDependencyDir, fileName);
                        try
                        {
                            File.Copy(depDll, dest, overwrite: true);
                            companionPaths.Add(dest);
                        }
                        catch { }
                    }
                }

                string slabModulesSrc = Path.Combine(sourceDir, "Resources", "SlabModules");
                if (Directory.Exists(slabModulesSrc))
                {
                    try { CopyDirectory(slabModulesSrc, Path.Combine(versionDir, "Resources", "SlabModules")); } catch { }
                }

                // Load the host first so modules that reference host internals bind to this version.
                _loadedDependencies.Clear();
                _currentVersionDir = versionDir;
                _currentAssembly = Assembly.LoadFile(shadowDll);
                var orderedCompanions = companionPaths
                    .Where(ShouldReloadCompanionDll)
                    .OrderBy(p => GetCompanionLoadOrder(Path.GetFileName(p)))
                    .ThenBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (string depPath in orderedCompanions)
                {
                    try
                    {
                        string depName = Path.GetFileNameWithoutExtension(depPath);
                        Assembly depAsm = _loadedDependencies.TryGetValue(depName, out Assembly loaded)
                            ? loaded
                            : Assembly.LoadFile(depPath);
                        _loadedDependencies[depName] = depAsm;
                    }
                    catch { }
                }

                _loadedSignature = currentSig;
                return _currentAssembly;
            }
        }

        internal static IReadOnlyCollection<Assembly> GetCommandAssemblies(Assembly hostAssembly)
        {
            if (hostAssembly == null) throw new ArgumentNullException(nameof(hostAssembly));

            lock (Sync)
            {
                return new[] { hostAssembly }
                    .Concat(_loadedDependencies.Values)
                    .Distinct()
                    .ToArray();
            }
        }

        internal static Type ResolveCommandType(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return null;

            Assembly hostAssembly = EnsureLatestAssembly();
            if (hostAssembly == null) return null;

            Type resolved = null;
            foreach (Assembly assembly in GetCommandAssemblies(hostAssembly))
            {
                Type candidate = assembly.GetType(fullName, throwOnError: false, ignoreCase: false);
                if (candidate == null) continue;
                if (resolved != null && !ReferenceEquals(resolved, candidate))
                    throw new InvalidOperationException("Command type '" + fullName + "' is defined in multiple loaded assemblies.");
                resolved = candidate;
            }

            return resolved;
        }

        private static bool ShouldReloadCompanionDll(string dllPath)
        {
            string name = Path.GetFileNameWithoutExtension(dllPath) ?? string.Empty;
            if (name.StartsWith("System.", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "System", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "netstandard", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "mscorlib", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("RevitAPI", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "PresentationCore", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "PresentationFramework", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "WindowsBase", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return true;
        }

        private static int GetCompanionLoadOrder(string fileName)
        {
            if (fileName.IndexOf(".Core.", StringComparison.OrdinalIgnoreCase) >= 0) return 0;
            if (fileName.IndexOf(".Application.", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            if (fileName.IndexOf(".UI.", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (fileName.IndexOf(".Revit", StringComparison.OrdinalIgnoreCase) >= 0) return 3;
            return 4;
        }

        private static string ComputeDirectorySignature(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return string.Empty;
            string modulesDir = Path.Combine(dir, "Modules");
            string[] moduleFiles = Directory.Exists(modulesDir)
                ? Directory.GetFiles(modulesDir, "*.dll")
                : Array.Empty<string>();
            var moduleAssemblyNames = new HashSet<string>(moduleFiles.Select(Path.GetFileName),
                StringComparer.OrdinalIgnoreCase);
            var files = Directory.GetFiles(dir, "*.dll")
                .Where(path => !moduleAssemblyNames.Contains(Path.GetFileName(path)) &&
                    !string.Equals(Path.GetFileName(path), LegacyStairAssemblyName, StringComparison.OrdinalIgnoreCase))
                .Concat(moduleFiles);

            string root = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var entries = files
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .Select(p =>
                {
                    var fi = new FileInfo(p);
                    return p.Substring(root.Length) + ":" + fi.Length + ":" + fi.LastWriteTimeUtc.Ticks;
                });
            return string.Join("|", entries);
        }

        internal static string BuildProxyAssembly(
            IEnumerable<Assembly> commandAssemblies,
            out Dictionary<string, string> proxyMap)
        {
            if (commandAssemblies == null) throw new ArgumentNullException(nameof(commandAssemblies));
            proxyMap = new Dictionary<string, string>(StringComparer.Ordinal);
            string proxyDir = Path.Combine(_shadowRoot, "proxy_" + DateTime.UtcNow.Ticks);
            Directory.CreateDirectory(proxyDir);
            string fileName = "KStruct.HotProxy.dll";
            string fullPath = Path.Combine(proxyDir, fileName);

            var asmName = new AssemblyName("KStruct.HotProxy");
            AssemblyBuilder asmBuilder = AppDomain.CurrentDomain.DefineDynamicAssembly(asmName, AssemblyBuilderAccess.Save, proxyDir);
            ModuleBuilder modBuilder = asmBuilder.DefineDynamicModule(fileName, fileName);

            Type baseType = typeof(HotReloadCommandBase);
            ConstructorInfo baseCtor = baseType.GetConstructor(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, Type.EmptyTypes, null);
            ConstructorInfo txAttrCtor = typeof(TransactionAttribute).GetConstructor(new[] { typeof(TransactionMode) });
            var txAttrBuilder = new CustomAttributeBuilder(txAttrCtor, new object[] { TransactionMode.Manual });

            int index = 0;
            foreach (Assembly commandAssembly in commandAssemblies.Where(a => a != null).Distinct())
            {
                IEnumerable<Type> commandTypes;
                try
                {
                    commandTypes = commandAssembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    commandTypes = ex.Types.Where(t => t != null);
                }

                foreach (Type cmdType in commandTypes.Where(t =>
                    t.IsClass && !t.IsAbstract && typeof(IExternalCommand).IsAssignableFrom(t)))
                {
                    string fullName = cmdType.FullName;
                    if (string.IsNullOrWhiteSpace(fullName) || proxyMap.ContainsKey(fullName))
                        continue;

                    string proxyName = "SDK_HD.KStruct.HotProxy.Cmd_" + (++index) + "_" + Sanitize(cmdType.Name);
                    TypeBuilder tb = modBuilder.DefineType(proxyName,
                        TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
                        baseType);
                    tb.SetCustomAttribute(txAttrBuilder);

                    ConstructorBuilder ctor = tb.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
                    ILGenerator ctorIl = ctor.GetILGenerator();
                    ctorIl.Emit(OpCodes.Ldarg_0);
                    ctorIl.Emit(OpCodes.Call, baseCtor);
                    ctorIl.Emit(OpCodes.Ret);

                    MethodBuilder getter = tb.DefineMethod("get_TargetTypeName",
                        MethodAttributes.Family | MethodAttributes.Virtual | MethodAttributes.SpecialName | MethodAttributes.HideBySig,
                        typeof(string), Type.EmptyTypes);
                    ILGenerator getIl = getter.GetILGenerator();
                    getIl.Emit(OpCodes.Ldstr, fullName);
                    getIl.Emit(OpCodes.Ret);

                    PropertyBuilder prop = tb.DefineProperty("TargetTypeName", PropertyAttributes.None, typeof(string), null);
                    prop.SetGetMethod(getter);

                    tb.CreateType();
                    proxyMap[fullName] = proxyName;
                }
            }

            asmBuilder.Save(fileName);
            return fullPath;
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            string requested = new AssemblyName(args.Name).Name;
            if (string.Equals(requested, "KStruct", StringComparison.OrdinalIgnoreCase))
                return _currentAssembly;
            if (string.Equals(requested, "KStruct.Loader", StringComparison.OrdinalIgnoreCase))
                return Assembly.GetExecutingAssembly();

            lock (Sync)
            {
                if (_loadedDependencies.TryGetValue(requested, out Assembly cached))
                    return cached;

                if (!string.IsNullOrEmpty(_currentVersionDir))
                {
                    string candidate = Path.Combine(_currentVersionDir, "Modules", requested + ".dll");
                    if (!File.Exists(candidate))
                        candidate = Path.Combine(_currentVersionDir, requested + ".dll");
                    if (File.Exists(candidate))
                    {
                        Assembly loaded = Assembly.LoadFile(candidate);
                        _loadedDependencies[requested] = loaded;
                        return loaded;
                    }
                }
            }
            return null;
        }

        private static string Sanitize(string name)
        {
            char[] chars = (name ?? "Cmd").Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
            return new string(chars);
        }

        private static void CopyDirectory(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (string file in Directory.GetFiles(sourceDir))
                File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: true);
            foreach (string dir in Directory.GetDirectories(sourceDir))
                CopyDirectory(dir, Path.Combine(destDir, Path.GetFileName(dir)));
        }

        private static void TryCleanupOldShadowDirs(string root)
        {
            try
            {
                DateTime cutoff = DateTime.UtcNow.AddHours(-6);
                foreach (string dir in Directory.GetDirectories(root))
                {
                    if (Directory.GetCreationTimeUtc(dir) < cutoff)
                    {
                        try { Directory.Delete(dir, recursive: true); } catch { }
                    }
                }
            }
            catch { }
        }
    }
}
