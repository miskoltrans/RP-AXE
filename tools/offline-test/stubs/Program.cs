using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

/// Copies UnityEngine*.dll from a KSP install, giving every method that lives in the native engine a managed body
/// that returns zero. UnityEngine.Time reads UnityEngine.Stub.now instead, so a test moves the clock itself.
/// The copies stay on this PC (unity/ is git-ignored): they are Unity's files and must never be shared.
static class Program
{
    static void Main(string[] a)
    {
        string managed = a[0], dst = a[1];
        Directory.CreateDirectory(dst);
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(managed);
        int total = 0;
        foreach (string file in Directory.GetFiles(managed, "UnityEngine*.dll"))
            using (var asm = AssemblyDefinition.ReadAssembly(file, new ReaderParameters { AssemblyResolver = resolver, InMemory = true }))
            {
                ModuleDefinition mod = asm.MainModule;
                FieldDefinition now = null;
                if (Path.GetFileName(file) == "UnityEngine.CoreModule.dll")
                {
                    var stub = new TypeDefinition("UnityEngine", "Stub", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed, mod.TypeSystem.Object);
                    now = new FieldDefinition("now", FieldAttributes.Public | FieldAttributes.Static, mod.TypeSystem.Single);
                    stub.Fields.Add(now);
                    mod.Types.Add(stub);
                }
                foreach (TypeDefinition t in mod.GetTypes().ToList())
                    foreach (MethodDefinition m in t.Methods.Where(m => m.IsInternalCall || m.IsPInvokeImpl))
                    {
                        m.PInvokeInfo = null;            // the setter turns IsPInvokeImpl back on, so it goes first
                        m.IsPInvokeImpl = false;
                        m.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
                        MethodBody body = m.Body = new MethodBody(m);
                        ILProcessor il = body.GetILProcessor();
                        foreach (ParameterDefinition p in m.Parameters.Where(p => p.IsOut && p.ParameterType.IsByReference))
                        {
                            il.Emit(OpCodes.Ldarg, p);
                            il.Emit(OpCodes.Initobj, ((ByReferenceType)p.ParameterType).ElementType);
                        }
                        if (now != null && t.FullName == "UnityEngine.Time" && m.ReturnType.MetadataType == MetadataType.Single)
                            il.Emit(OpCodes.Ldsfld, now);
                        else if (m.ReturnType.MetadataType != MetadataType.Void)
                        {
                            var v = new VariableDefinition(m.ReturnType);
                            body.Variables.Add(v);
                            body.InitLocals = true;
                            il.Emit(OpCodes.Ldloca, v);
                            il.Emit(OpCodes.Initobj, m.ReturnType);
                            il.Emit(OpCodes.Ldloc, v);
                        }
                        il.Emit(OpCodes.Ret);
                        total++;
                    }
                asm.Write(Path.Combine(dst, Path.GetFileName(file)));
            }
        Console.WriteLine("stand-ins for " + total + " engine methods");
    }
}
