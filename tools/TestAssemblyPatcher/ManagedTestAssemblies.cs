using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class ManagedTestAssemblies
{
  private const string RandomError = "Native Unity RNG is unavailable in the managed test host: ";

  internal static void PrepareRandom(string path)
  {
    using var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path), writable: false));
    var module = assembly.MainModule;
    if (assembly.Name.Name != "UnityEngine.CoreModule" || (module.Attributes & ModuleAttributes.StrongNameSigned) != 0)
      throw new InvalidOperationException("Expected an unsigned UnityEngine.CoreModule test assembly.");

    var random = module.GetType("UnityEngine.Random") ?? throw new InvalidOperationException("UnityEngine.Random was not found.");
    var native = random.Methods.Where(m => m.IsInternalCall).ToArray();
    var guarded = random.Methods.Where(m => m.IsInternalCall || IsGuarded(m)).ToArray();
    if (!guarded.Any(m => m.Name == "get_value") ||
        !guarded.Any(m => m.Name == "Range" && m.ReturnType.MetadataType == MetadataType.Single) ||
        !guarded.Any(m => (m.Name == "RandomRangeInt" || m.Name == "Range") && m.ReturnType.MetadataType == MetadataType.Int32))
      throw new InvalidOperationException("Unexpected Unity RNG bindings; review the test-only patch.");

    if (native.Length == 0)
    {
      Console.WriteLine("Test-only Unity RNG bindings already prepared.");
      return;
    }

    var exception = new TypeReference("System", "NotSupportedException", module, module.TypeSystem.CoreLibrary);
    var constructor = new MethodReference(".ctor", module.TypeSystem.Void, exception) { HasThis = true };
    constructor.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
    foreach (var method in native)
    {
      method.IsInternalCall = false;
      method.IsIL = true;
      method.IsManaged = true;
      method.IsForwardRef = false;
      method.Body = new MethodBody(method);
      var il = method.Body.GetILProcessor();
      il.Emit(OpCodes.Ldstr, RandomError + method.FullName);
      il.Emit(OpCodes.Newobj, constructor);
      il.Emit(OpCodes.Throw);
    }

    var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
      assembly.Write(temporary, new WriterParameters { Timestamp = 0, DeterministicMvid = true });
      using (var result = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(temporary), writable: false)))
      {
        var methods = result.MainModule.GetType("UnityEngine.Random").Methods;
        if (methods.Any(m => m.IsInternalCall) || methods.Count(IsGuarded) != guarded.Length)
          throw new InvalidOperationException("The prepared Unity RNG bindings failed verification.");
      }
      // Replace the test copy even if MSBuild used a hard link.
      File.Move(temporary, path, true);
    }
    finally
    {
      if (File.Exists(temporary)) File.Delete(temporary);
    }
    Console.WriteLine($"Prepared {native.Length} test-only Unity RNG bindings in {path}.");
  }

  private static bool IsGuarded(MethodDefinition method)
  {
    if (!method.HasBody || !method.IsIL || !method.IsManaged) return false;
    var il = method.Body.Instructions;
    return il.Count == 3 && il[0].OpCode == OpCodes.Ldstr && Equals(il[0].Operand, RandomError + method.FullName) &&
      il[1].OpCode == OpCodes.Newobj && il[1].Operand is MethodReference ctor &&
      ctor.FullName == "System.Void System.NotSupportedException::.ctor(System.String)" &&
      il[2].OpCode == OpCodes.Throw;
  }

  internal static void CheckHarmony(string gamePath, string packagePath, string outputPath)
  {
    DescribeHarmony(gamePath);
    var framework = DescribeHarmony(outputPath);
    if (framework != ".NETStandard,Version=v2.0" || !File.ReadAllBytes(outputPath).AsSpan().SequenceEqual(File.ReadAllBytes(packagePath)))
      throw new InvalidOperationException("The test output does not contain the managed HarmonyX package assembly.");
  }

  private static string? DescribeHarmony(string path)
  {
    using var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path), writable: false));
    var module = assembly.MainModule;
    var framework = assembly.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == "System.Runtime.Versioning.TargetFrameworkAttribute")
      ?.ConstructorArguments[0].Value as string;
    var initializer = module.GetType("HarmonyLib.AccessTools")?.Methods.SingleOrDefault(m => m.IsConstructor && m.IsStatic);
    var remoting = initializer?.HasBody == true && initializer.Body.Instructions.Any(i =>
      i.OpCode == OpCodes.Ldstr && i.Operand is string name && (name == "PrepForRemoting" || name == "FixRemotingException"));
    var handler = initializer?.HasBody == true && initializer.Body.Instructions.Any(i =>
      i.Operand is MethodReference m && m.DeclaringType.FullName == "HarmonyLib.MethodInvoker" && m.Name == "GetHandler");
    Console.WriteLine($"Harmony file: {path} | {assembly.Name.FullName} | {framework ?? "no target framework"} | MVID {module.Mvid} | AccessTools initializer: remoting={remoting}, GetHandler={handler}");
    return framework;
  }
}
