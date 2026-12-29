using System;
using System.Collections;
using System.IO;
using System.Resources;
using System.Windows;
using System.Windows.Baml2006;
using System.Xaml;

namespace KL.SlabRebar.UI.Views
{
    /// <summary>
    /// Loads a Window's compiled BAML directly from the Window's own Assembly instance
    /// so Hot-Reload (multiple Assembly.LoadFile copies of the same AssemblyName/Version)
    /// never fails with "does not have a resource identified by the URI".
    /// </summary>
    internal static class WpfHotReloadHelper
    {
        public static void LoadComponentSafe(Window target, string bamlResourceKey, Action standardInit)
        {
            // Always load BAML straight from the Window's own Assembly instance.
            // Never call Application.LoadComponent(uri) because under Hot-Reload CLR/WPF
            // resolves "/KL.SlabRebar.UI;V3.0.0.0;component/..." against the FIRST loaded copy!
            LoadBamlFromOwnAssembly(target, bamlResourceKey);
        }

        private static void LoadBamlFromOwnAssembly(Window target, string bamlResourceKey)
        {
            var asm = target.GetType().Assembly;
            string resName = asm.GetName().Name + ".g.resources";
            using (var resStream = asm.GetManifestResourceStream(resName))
            {
                if (resStream == null)
                    throw new IOException($"Cannot find embedded resource stream '{resName}' in assembly '{asm.FullName}'.");

                using (var reader = new ResourceReader(resStream))
                {
                    Stream bamlStream = null;
                    foreach (DictionaryEntry entry in reader)
                    {
                        if (string.Equals((string)entry.Key, bamlResourceKey, StringComparison.OrdinalIgnoreCase))
                        {
                            bamlStream = entry.Value as Stream;
                            break;
                        }
                    }

                    if (bamlStream == null)
                        throw new IOException($"Cannot find BAML '{bamlResourceKey}' inside '{resName}'.");

                    var settings = new XamlReaderSettings { LocalAssembly = asm };
                    using (var bamlReader = new Baml2006Reader(bamlStream, settings))
                    {
                        var writerSettings = new XamlObjectWriterSettings { RootObjectInstance = target };
                        using (var writer = new XamlObjectWriter(bamlReader.SchemaContext, writerSettings))
                        {
                            bool rootStartHandled = false;
                            while (bamlReader.Read())
                            {
                                // Under Hot-Reload, Baml2006Reader can resolve x:Class to an earlier loaded
                                // copy of KL.SlabRebar.UI.dll. Rewrite the root StartObject to target.GetType()
                                // so XamlObjectWriter always populates RootObjectInstance instead of trying
                                // to invoke a parameterless constructor on the stale type.
                                if (!rootStartHandled && bamlReader.NodeType == XamlNodeType.StartObject)
                                {
                                    rootStartHandled = true;
                                    var targetXamlType = new XamlType(target.GetType(), bamlReader.SchemaContext);
                                    writer.WriteStartObject(targetXamlType);
                                    continue;
                                }
                                writer.WriteNode(bamlReader);
                            }
                        }
                    }
                }
            }
        }
    }
}
