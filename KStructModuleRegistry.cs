using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace SDK_HD.KStruct
{
    internal static class KStructModuleRegistry
    {
        private static readonly Dictionary<string, Assembly> Modules =
            new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        public static void Register(string moduleId, Assembly assembly)
        {
            if (string.IsNullOrWhiteSpace(moduleId))
                throw new ArgumentException("A module ID is required.", nameof(moduleId));
            if (assembly == null)
                throw new ArgumentNullException(nameof(assembly));
            if (string.IsNullOrWhiteSpace(assembly.Location) || !File.Exists(assembly.Location))
                throw new FileNotFoundException("The module assembly is not available on disk.", assembly.Location);

            if (Modules.TryGetValue(moduleId, out Assembly registered))
            {
                if (!ReferenceEquals(registered, assembly))
                    throw new InvalidOperationException("A different assembly is already registered for module '" + moduleId + "'.");
                return;
            }

            Modules.Add(moduleId, assembly);
        }

        public static void Register(string moduleId, string assemblyName)
        {
            if (string.IsNullOrWhiteSpace(assemblyName))
                throw new ArgumentException("An assembly name is required.", nameof(assemblyName));

            string hostDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string expectedPath = Path.GetFullPath(Path.Combine(hostDirectory, "Modules", assemblyName + ".dll"));
            if (!File.Exists(expectedPath))
                throw new FileNotFoundException("Module '" + moduleId + "' assembly was not found.", expectedPath);

            Assembly assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(candidate => !candidate.IsDynamic &&
                    !string.IsNullOrWhiteSpace(candidate.Location) &&
                    string.Equals(Path.GetFullPath(candidate.Location), expectedPath, StringComparison.OrdinalIgnoreCase));
            if (assembly == null)
                throw new InvalidOperationException("Module '" + moduleId + "' was not preloaded from '" + expectedPath + "'.");

            Register(moduleId, assembly);
        }

        public static Type ResolveCommandType(string moduleId, string fullName)
        {
            if (!Modules.TryGetValue(moduleId, out Assembly assembly))
                throw new InvalidOperationException("Module '" + moduleId + "' is not registered.");
            if (string.IsNullOrWhiteSpace(fullName))
                throw new ArgumentException("A command type name is required.", nameof(fullName));

            Type commandType = assembly.GetType(fullName, throwOnError: false, ignoreCase: false);
            if (commandType == null)
                throw new InvalidOperationException("Command '" + fullName + "' was not found in module '" + moduleId + "'.");
            return commandType;
        }

        public static Type ResolveCommandType(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
                throw new ArgumentException("A command type name is required.", nameof(fullName));

            Type resolvedType = null;
            string resolvedModule = null;
            foreach (KeyValuePair<string, Assembly> module in Modules)
            {
                Type candidate = module.Value.GetType(fullName, throwOnError: false, ignoreCase: false);
                if (candidate == null)
                    continue;
                if (resolvedType != null)
                    throw new InvalidOperationException("Command '" + fullName + "' is declared in multiple registered modules: '" +
                        resolvedModule + "' and '" + module.Key + "'.");
                resolvedType = candidate;
                resolvedModule = module.Key;
            }

            if (resolvedType == null)
                throw new InvalidOperationException("Command '" + fullName + "' was not found in a registered module.");
            return resolvedType;
        }

        public static string ResolveAssemblyPath(Type commandType)
        {
            if (commandType == null)
                throw new ArgumentNullException(nameof(commandType));
            if (!Modules.Values.Any(assembly => ReferenceEquals(assembly, commandType.Assembly)))
                throw new InvalidOperationException("The command type does not belong to a registered module.");

            string path = commandType.Assembly.Location;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new FileNotFoundException("The command module assembly was not found.", path);
            return path;
        }

        public static string ResolveAssemblyPath(string moduleId, Type commandType)
        {
            if (!Modules.TryGetValue(moduleId, out Assembly assembly))
                throw new InvalidOperationException("Module '" + moduleId + "' is not registered.");
            if (commandType == null || !ReferenceEquals(commandType.Assembly, assembly))
                throw new InvalidOperationException("The command type does not belong to module '" + moduleId + "'.");

            string path = assembly.Location;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new FileNotFoundException("Module '" + moduleId + "' assembly was not found.", path);
            return path;
        }
    }
}
