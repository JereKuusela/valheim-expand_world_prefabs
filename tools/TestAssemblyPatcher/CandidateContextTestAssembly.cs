using Mono.Cecil;
using Mono.Cecil.Cil;

// Only the isolated NUnit output is modified. No selection or function logic is substituted.
internal static class CandidateContextTestAssembly
{
  internal static void Prepare(string gamePath, string directory, IAssemblyResolver resolver)
  {
    Rewrite(Path.Combine(directory, "UnityEngine.CoreModule.dll"), resolver, PrepareName);
    Rewrite(gamePath, resolver, PrepareRotation);
  }

  private static void Rewrite(string path, IAssemblyResolver resolver, Action<ModuleDefinition> prepare)
  {
    var temporary = path + ".candidate-" + Guid.NewGuid().ToString("N");
    try
    {
      using (var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path)), new ReaderParameters { AssemblyResolver = resolver }))
      {
        Check((assembly.MainModule.Attributes & ModuleAttributes.StrongNameSigned) == 0, "Expected unsigned test assembly");
        prepare(assembly.MainModule);
        assembly.Write(temporary, new WriterParameters { Timestamp = 0, DeterministicMvid = true });
      }
      using (var verified = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(temporary)), new ReaderParameters { AssemblyResolver = resolver }))
        prepare(verified.MainModule);
      File.Move(temporary, path, true);
    }
    finally { if (File.Exists(temporary)) File.Delete(temporary); }
  }

  private static void Check(bool condition, string message)
  {
    if (!condition) throw new InvalidOperationException(message);
  }

  private static void PrepareName(ModuleDefinition module)
  {
    var type = module.GetType("UnityEngine.Object");
    PrepareObjectInitializer(type);
    var method = type.Methods.Single(m => m.Name == "get_name" && !m.HasParameters && !m.IsStatic);
    Check(method.ReturnType.FullName == "System.String" && method.HasBody, "Unexpected Unity name getter");
    var field = type.Fields.SingleOrDefault(f => f.Name == "__candidatePrefabName");
    if (field != null)
    {
      var code = method.Body.Instructions;
      Check(code.Count == 9 && code[1].Operand == field && code[4].Operand == field && code[2].Operand == code[6] && code[8].OpCode == OpCodes.Throw, "Unexpected existing test name substitution");
      return;
    }
    Check(method.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name.StartsWith("GetName", StringComparison.Ordinal)), "Unexpected Unity name getter body");
    field = new FieldDefinition("__candidatePrefabName", FieldAttributes.Private, module.TypeSystem.String);
    type.Fields.Add(field);
    var il = method.Body.GetILProcessor();
    method.Body.Instructions.Clear();
    method.Body.Variables.Clear();
    method.Body.ExceptionHandlers.Clear();
    var fail = il.Create(OpCodes.Ldstr, "Native Unity name unavailable without an explicit fixture name");
    foreach (var instruction in new[] {
      il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldfld, field), il.Create(OpCodes.Brfalse, fail),
      il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldfld, field), il.Create(OpCodes.Ret),
      fail, il.Create(OpCodes.Newobj, ErrorConstructor(module)), il.Create(OpCodes.Throw)
    }) il.Append(instruction);
  }

  // Synthetic fixture objects do not use the native instance-ID memory offset.
  private static void PrepareObjectInitializer(TypeDefinition type)
  {
    var native = type.Methods.Single(m => m.Name == "GetOffsetOfInstanceIDInCPlusPlusObject" && m.IsStatic && !m.HasParameters);
    Check(native.ReturnType.MetadataType == MetadataType.Int32 && !native.HasBody && native.IsInternalCall,
      "Unexpected native Unity instance-ID offset getter");
    var initializer = type.Methods.Single(m => m.IsConstructor && m.IsStatic);
    Check(initializer.HasBody && !initializer.Body.HasExceptionHandlers, "Unexpected Unity Object initializer");
    var code = initializer.Body.Instructions;
    var offset = type.Fields.Single(f => f.Name == "OffsetOfInstanceIDInCPlusPlusObject");
    Check(offset.IsStatic && offset.FieldType.MetadataType == MetadataType.Int32 &&
      code.Count == 3 && code[1].OpCode == OpCodes.Stsfld && code[1].Operand is FieldReference field &&
      field.FullName == offset.FullName && code[2].OpCode == OpCodes.Ret,
      "Unexpected Unity Object initializer IL");
    if (code[0].OpCode == OpCodes.Ldc_I4_0 && code[0].Operand == null) return;
    Check(code[0].OpCode == OpCodes.Call && code[0].Operand is MethodReference getter && getter.FullName == native.FullName,
      "Unexpected Unity Object initializer offset call");
    code[0].OpCode = OpCodes.Ldc_I4_0;
    code[0].Operand = null;
    Console.WriteLine("Prepared test-only Unity Object initializer with Cecil.");
  }

  private static void PrepareRotation(ModuleDefinition module)
  {
    var type = module.GetType("ZDO");
    var method = type.Methods.Single(m => m.Name == "GetRotation" && !m.HasParameters);
    var helper = type.Methods.SingleOrDefault(m => m.Name == "__candidateZeroRotation");
    if (helper != null)
    {
      Check(method.Body.Instructions.Any(i => i.Operand == helper), "Unexpected existing test rotation substitution");
      return;
    }
    var call = method.Body.Instructions.Single(i => i.OpCode == OpCodes.Call && i.Operand is MethodReference m && m.Name == "Euler" && m.DeclaringType.FullName == "UnityEngine.Quaternion" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "UnityEngine.Vector3");
    var euler = (MethodReference)call.Operand;
    helper = new MethodDefinition("__candidateZeroRotation", MethodAttributes.Private | MethodAttributes.Static, euler.ReturnType);
    var vector = new ParameterDefinition("rotation", ParameterAttributes.None, euler.Parameters[0].ParameterType);
    helper.Parameters.Add(vector);
    type.Methods.Add(helper);
    var il = helper.Body.GetILProcessor();
    var fail = il.Create(OpCodes.Ldstr, "Candidate-context managed fixture only supports identity search rotation");
    foreach (var name in new[] { "x", "y", "z" })
    {
      il.Append(il.Create(OpCodes.Ldarga, vector));
      il.Append(il.Create(OpCodes.Ldfld, new FieldReference(name, module.TypeSystem.Single, vector.ParameterType)));
      il.Append(il.Create(OpCodes.Ldc_R4, 0f));
      il.Append(il.Create(OpCodes.Bne_Un, fail));
    }
    var ctor = new MethodReference(".ctor", module.TypeSystem.Void, euler.ReturnType) { HasThis = true };
    for (var i = 0; i < 4; i++) ctor.Parameters.Add(new ParameterDefinition(module.TypeSystem.Single));
    for (var i = 0; i < 3; i++) il.Append(il.Create(OpCodes.Ldc_R4, 0f));
    il.Append(il.Create(OpCodes.Ldc_R4, 1f));
    il.Append(il.Create(OpCodes.Newobj, ctor));
    il.Append(il.Create(OpCodes.Ret));
    il.Append(fail);
    il.Append(il.Create(OpCodes.Newobj, ErrorConstructor(module)));
    il.Append(il.Create(OpCodes.Throw));
    call.Operand = helper;
  }

  private static MethodReference ErrorConstructor(ModuleDefinition module)
  {
    var exception = new TypeReference("System", "NotSupportedException", module, module.TypeSystem.CoreLibrary);
    var ctor = new MethodReference(".ctor", module.TypeSystem.Void, exception) { HasThis = true };
    ctor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
    return ctor;
  }
}
