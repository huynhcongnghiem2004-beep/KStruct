using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace SDK_HD.KStruct.Loader
{
    public sealed class HotReloadAssemblyStore : IDisposable
    {
        public const string TargetDllEnvVar = "KSTRUCT_TARGET_DLL";
        public const string AssemblyDirEnvVar = "KSTRUCT_ASSEMBLY_DIR";
        public const string ConfigFileName = "KStruct.Loader.config.json";

        private readonly object _sync = new object();
        private readonly string _sourceDllPath;
        private readonly string _shadowRootDirectory;
        private readonly string _targetAssemblySimpleName;
        private readonly bool _registerAssemblyResolve;

        private string _sessionShadowDirectory;
        private string _initialShadowDllPath;
        private Assembly _currentAssembly;
        private DateTime _loadedWriteTimeUtc;
        private long _loadedFileLength;
        private string _loadedSha256;
        private bool _assemblyResolveHooked;
        private bool _disposed;

        public HotReloadAssemblyStore(
            string sourceDllPath,
            string shadowRootDirectory = null,
            string targetAssemblySimpleName = "KStruct",
            bool registerAssemblyResolve = true)
        {
            if (string.IsNullOrWhiteSpace(sourceDllPath))
                throw new ArgumentException("Source DLL path must be provided.", nameof(sourceDllPath));

            _sourceDllPath = Path.GetFullPath(sourceDllPath);
            _shadowRootDirectory = string.IsNullOrWhiteSpace(shadowRootDirectory)
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "KStruct",
                    "Shadow")
                : Path.GetFullPath(shadowRootDirectory);
            _targetAssemblySimpleName = string.IsNullOrWhiteSpace(targetAssemblySimpleName)
                ? Path.GetFileNameWithoutExtension(_sourceDllPath)
                : targetAssemblySimpleName;
            _registerAssemblyResolve = registerAssemblyResolve;
        }

        public string SourceDllPath => _sourceDllPath;
        public string SourceDirectory => Path.GetDirectoryName(_sourceDllPath) ?? string.Empty;
        public string SessionShadowDirectory => _sessionShadowDirectory;
        public string InitialShadowDllPath => _initialShadowDllPath;
        public int ReloadCount { get; private set; }
        public Assembly CurrentAssembly
        {
            get { lock (_sync) { return _currentAssembly; } }
        }

        public static string ResolveTargetDllPath(string loaderAssemblyDirectory)
        {
            string fromEnv = Environment.GetEnvironmentVariable(TargetDllEnvVar);
            if (!string.IsNullOrWhiteSpace(fromEnv))
                return Path.GetFullPath(Environment.ExpandEnvironmentVariables(fromEnv.Trim()));

            if (!string.IsNullOrWhiteSpace(loaderAssemblyDirectory))
            {
                string configPath = Path.Combine(loaderAssemblyDirectory, ConfigFileName);
                string fromConfig = TryReadTargetDllFromConfig(configPath);
                if (!string.IsNullOrWhiteSpace(fromConfig))
                {
                    string expanded = Environment.ExpandEnvironmentVariables(fromConfig.Trim());
                    return Path.IsPathRooted(expanded)
                        ? Path.GetFullPath(expanded)
                        : Path.GetFullPath(Path.Combine(loaderAssemblyDirectory, expanded));
                }

                return Path.GetFullPath(Path.Combine(loaderAssemblyDirectory, "..", "KStruct.dll"));
            }

            throw new InvalidOperationException("Cannot resolve KStruct.dll path for KStruct.Loader.");
        }

        public static string TryReadTargetDllFromConfig(string configPath)
        {
            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
                return null;

            string json = File.ReadAllText(configPath);
            Match match = Regex.Match(
                json,
                "\"targetDll\"\\s*:\\s*\"(?<path>(?:\\\\.|[^\"\\\\])*)\"",
                RegexOptions.IgnoreCase);
            if (!match.Success)
                return null;

            return Regex.Unescape(match.Groups["path"].Value);
        }

        public Assembly LoadInitialShadowAssembly()
        {
            lock (_sync)
            {
                if (_currentAssembly != null)
                    return _currentAssembly;

                if (!File.Exists(_sourceDllPath))
                    throw new FileNotFoundException("Target KStruct assembly was not found.", _sourceDllPath);

                Environment.SetEnvironmentVariable(AssemblyDirEnvVar, SourceDirectory);
                Directory.CreateDirectory(_shadowRootDirectory);

                string sessionName = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                _sessionShadowDirectory = Path.Combine(_shadowRootDirectory, sessionName);
                Directory.CreateDirectory(_sessionShadowDirectory);

                CleanupStaleShadowDirectories(_shadowRootDirectory, _sessionShadowDirectory);

                byte[] dllBytes = ReadAllBytesWithRetry(_sourceDllPath, out DateTime writeTimeUtc, out long fileLength);
                string shadowDllPath = Path.Combine(_sessionShadowDirectory, Path.GetFileName(_sourceDllPath));
                File.WriteAllBytes(shadowDllPath, dllBytes);

                string sourcePdbPath = Path.ChangeExtension(_sourceDllPath, ".pdb");
                if (File.Exists(sourcePdbPath))
                {
                    try
                    {
                        byte[] pdbBytes = ReadAllBytesWithRetry(sourcePdbPath, out _, out _);
                        File.WriteAllBytes(Path.ChangeExtension(shadowDllPath, ".pdb"), pdbBytes);
                    }
                    catch
                    {
                        // PDB copy is optional; continue loading the assembly.
                    }
                }

                CopyCompanionResources(SourceDirectory, _sessionShadowDirectory);

                _initialShadowDllPath = shadowDllPath;
                _loadedWriteTimeUtc = writeTimeUtc;
                _loadedFileLength = fileLength;
                _loadedSha256 = ComputeSha256(dllBytes);
                _currentAssembly = Assembly.LoadFrom(shadowDllPath);

                if (_registerAssemblyResolve && !_assemblyResolveHooked)
                {
                    AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
                    _assemblyResolveHooked = true;
                }

                return _currentAssembly;
            }
        }

        public Assembly GetLatestAssembly(out bool reloaded)
        {
            lock (_sync)
            {
                reloaded = false;
                if (_currentAssembly == null)
                    return LoadInitialShadowAssembly();

                if (!File.Exists(_sourceDllPath))
                    return _currentAssembly;

                FileInfo info = new FileInfo(_sourceDllPath);
                if (info.LastWriteTimeUtc == _loadedWriteTimeUtc && info.Length == _loadedFileLength)
                    return _currentAssembly;

                byte[] dllBytes = ReadAllBytesWithRetry(_sourceDllPath, out DateTime writeTimeUtc, out long fileLength);
                string hash = ComputeSha256(dllBytes);
                if (string.Equals(hash, _loadedSha256, StringComparison.Ordinal))
                {
                    _loadedWriteTimeUtc = writeTimeUtc;
                    _loadedFileLength = fileLength;
                    return _currentAssembly;
                }

                byte[] pdbBytes = TryReadCompanionPdb(_sourceDllPath);
                Assembly nextAssembly = pdbBytes != null
                    ? Assembly.Load(dllBytes, pdbBytes)
                    : Assembly.Load(dllBytes);

                Environment.SetEnvironmentVariable(AssemblyDirEnvVar, SourceDirectory);
                _currentAssembly = nextAssembly;
                _loadedWriteTimeUtc = writeTimeUtc;
                _loadedFileLength = fileLength;
                _loadedSha256 = hash;
                ReloadCount++;
                reloaded = true;
                return _currentAssembly;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                if (_assemblyResolveHooked)
                {
                    AppDomain.CurrentDomain.AssemblyResolve -= OnAssemblyResolve;
                    _assemblyResolveHooked = false;
                }
            }
        }

        private Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            if (string.IsNullOrWhiteSpace(args?.Name))
                return null;

            string requestedName;
            try
            {
                requestedName = new AssemblyName(args.Name).Name;
            }
            catch
            {
                return null;
            }

            if (string.Equals(requestedName, _targetAssemblySimpleName, StringComparison.OrdinalIgnoreCase))
            {
                lock (_sync)
                {
                    return _currentAssembly;
                }
            }

            return null;
        }

        private static byte[] TryReadCompanionPdb(string sourceDllPath)
        {
            string pdbPath = Path.ChangeExtension(sourceDllPath, ".pdb");
            if (!File.Exists(pdbPath))
                return null;

            try
            {
                return ReadAllBytesWithRetry(pdbPath, out _, out _, maxAttempts: 5);
            }
            catch
            {
                return null;
            }
        }

        private static byte[] ReadAllBytesWithRetry(
            string path,
            out DateTime lastWriteTimeUtc,
            out long fileLength,
            int maxAttempts = 15,
            int delayMs = 100)
        {
            Exception lastError = null;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                try
                {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        var info = new FileInfo(path);
                        lastWriteTimeUtc = info.LastWriteTimeUtc;
                        fileLength = stream.Length;
                        byte[] buffer = new byte[stream.Length];
                        int offset = 0;
                        while (offset < buffer.Length)
                        {
                            int read = stream.Read(buffer, offset, buffer.Length - offset);
                            if (read <= 0) break;
                            offset += read;
                        }
                        if (offset != buffer.Length)
                            Array.Resize(ref buffer, offset);
                        return buffer;
                    }
                }
                catch (IOException ex)
                {
                    lastError = ex;
                }
                catch (UnauthorizedAccessException ex)
                {
                    lastError = ex;
                }

                Thread.Sleep(delayMs);
            }

            throw new IOException("Timed out reading updated assembly file: " + path, lastError);
        }

        private static void CopyCompanionResources(string sourceDirectory, string shadowDirectory)
        {
            string sourceResources = Path.Combine(sourceDirectory, "Resources");
            if (!Directory.Exists(sourceResources))
                return;

            string targetResources = Path.Combine(shadowDirectory, "Resources");
            CopyDirectoryRecursive(sourceResources, targetResources);
        }

        private static void CopyDirectoryRecursive(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string dest = Path.Combine(targetDir, Path.GetFileName(file));
                File.Copy(file, dest, overwrite: true);
            }

            foreach (string subDir in Directory.GetDirectories(sourceDir))
            {
                string destSub = Path.Combine(targetDir, Path.GetFileName(subDir));
                CopyDirectoryRecursive(subDir, destSub);
            }
        }

        private static void CleanupStaleShadowDirectories(string shadowRoot, string keepDirectory)
        {
            if (!Directory.Exists(shadowRoot))
                return;

            foreach (string dir in Directory.GetDirectories(shadowRoot))
            {
                if (string.Equals(Path.GetFullPath(dir), Path.GetFullPath(keepDirectory), StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch
                {
                    // Another Revit instance may still be locking an older shadow session; skip safely.
                }
            }
        }

        private static string ComputeSha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return Convert.ToBase64String(sha.ComputeHash(bytes));
            }
        }
    }
}
