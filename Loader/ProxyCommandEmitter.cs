using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Loader
{
    internal static class ProxyCommandEmitter
    {
        public static Dictionary<string, string> EmitProxyAssembly(
            string outputDirectory,
            IReadOnlyList<KeyValuePair<string, TransactionMode>> commands,
            out string proxyDllPath)
        {
            const string assemblySimpleName = "KStruct.Proxies";
            string fileName = assemblySimpleName + ".dll";
            proxyDllPath = Path.Combine(outputDirectory, fileName);

            var assemblyName = new AssemblyName(assemblySimpleName);
            AssemblyBuilder assemblyBuilder = AppDomain.CurrentDomain.DefineDynamicAssembly(
                assemblyName,
                AssemblyBuilderAccess.RunAndSave,
                outputDirectory);
            ModuleBuilder moduleBuilder = assemblyBuilder.DefineDynamicModule(assemblySimpleName, fileName);

            ConstructorInfo transactionCtor = typeof(TransactionAttribute).GetConstructor(new[] { typeof(TransactionMode) });
            MethodInfo dispatchMethod = typeof(CommandDispatcher).GetMethod(
                nameof(CommandDispatcher.Execute),
                BindingFlags.Public | BindingFlags.Static);

            if (transactionCtor == null || dispatchMethod == null)
                throw new InvalidOperationException("Cannot locate Revit TransactionAttribute or CommandDispatcher.Execute.");

            var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < commands.Count; i++)
            {
                string targetClassName = commands[i].Key;
                TransactionMode txMode = commands[i].Value;
                if (mapping.ContainsKey(targetClassName))
                    continue;

                string proxyClassName = "SDK_HD.KStruct.Loader.Proxies.Cmd_" + i;
                TypeBuilder typeBuilder = moduleBuilder.DefineType(
                    proxyClassName,
                    TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
                    typeof(object),
                    new[] { typeof(IExternalCommand) });

                typeBuilder.SetCustomAttribute(new CustomAttributeBuilder(transactionCtor, new object[] { txMode }));

                MethodBuilder executeMethod = typeBuilder.DefineMethod(
                    nameof(IExternalCommand.Execute),
                    MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot | MethodAttributes.HideBySig,
                    typeof(Result),
                    new[] { typeof(ExternalCommandData), typeof(string).MakeByRefType(), typeof(ElementSet) });

                ILGenerator il = executeMethod.GetILGenerator();
                il.Emit(OpCodes.Ldstr, targetClassName);
                il.Emit(OpCodes.Ldarg_1);
                il.Emit(OpCodes.Ldarg_2);
                il.Emit(OpCodes.Ldarg_3);
                il.Emit(OpCodes.Call, dispatchMethod);
                il.Emit(OpCodes.Ret);

                typeBuilder.CreateType();
                mapping[targetClassName] = proxyClassName;
            }

            assemblyBuilder.Save(fileName);
            return mapping;
        }
    }
}
