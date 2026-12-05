using Mono.Cecil;
using Mono.Cecil.Cil;

// Patch only test output, without loading Unity dependencies into the CLR.
if (args.Length != 3)
  throw new ArgumentException("Expected the test assembly_valheim.dll, game Harmony and managed Harmony paths.");

var path = Path.GetFullPath(args[0]);
Require(Path.GetFileName(path) == "assembly_valheim.dll" &&
  File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "ExpandWorldPrefabs.Tests.dll")),
  "Expected assembly_valheim.dll beside the compiled test assembly.");
var directory = Path.GetDirectoryName(path)!;
ManagedTestAssemblies.CheckHarmony(args[1], args[2], Path.Combine(directory, "0Harmony.dll"));
ManagedTestAssemblies.PrepareRandom(Path.Combine(directory, "UnityEngine.CoreModule.dll"));

// Cecil resolves external constant types when writing the Valheim metadata.
using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(directory);
PreparePrefabLookup(directory, resolver);
if (File.Exists(Path.Combine(directory, "ExpandWorldPrefabs.dll")))
  CandidateContextTestAssembly.Prepare(path, directory, resolver);
using var assembly = ReadAssembly(path, resolver);
var (cctor, field, prepared) = CheckInitializer(assembly);
if (prepared)
{
  Console.WriteLine("Test-only ZDO initializer already prepared.");
  return;
}

var il = cctor.Body.GetILProcessor();
var anchor = cctor.Body.Instructions[5];
var delegates = DelegateInstructions(cctor, 5);
for (var i = 0; i < 5; i++)
  il.Remove(cctor.Body.Instructions[0]);
il.InsertBefore(anchor, il.Create(OpCodes.Ldsflda, field));
il.InsertBefore(anchor, il.Create(OpCodes.Initobj, field.FieldType));
for (var i = 0; i < 7; i++)
  il.InsertBefore(anchor, il.Create(OpCodes.Nop));

var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
try
{
  assembly.Write(temporary, new WriterParameters { Timestamp = 0, DeterministicMvid = true });
  using (var result = ReadAssembly(temporary, resolver))
  {
    var (written, _, patched) = CheckInitializer(result);
    Require(patched && DelegateInstructions(written, 9).SequenceEqual(delegates),
      "The prepared ZDO initializer failed verification.");
  }
  // Replace the directory entry, not a possibly hard-linked original file.
  File.Move(temporary, path, true);
}
finally
{
  if (File.Exists(temporary)) File.Delete(temporary);
}
Console.WriteLine("Prepared test-only ZDO initializer with Cecil in " + path);

static AssemblyDefinition ReadAssembly(string path, IAssemblyResolver resolver) =>
  AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(path), writable: false),
    new ReaderParameters { AssemblyResolver = resolver });

static (MethodDefinition Method, FieldDefinition Field, bool Prepared) CheckInitializer(AssemblyDefinition assembly)
{
  var module = assembly.MainModule;
  Require(assembly.Name.Name == "assembly_valheim" && (module.Attributes & ModuleAttributes.StrongNameSigned) == 0,
    "Expected an unsigned assembly_valheim test assembly.");
  var zdo = module.GetType("ZDO") ?? throw new InvalidOperationException("ZDO was not found.");
  var cctor = zdo.Methods.Single(m => m.IsConstructor && m.IsStatic);
  var field = zdo.Fields.Single(f => f.Name == "c_quaternionIdentity");
  Require(field.IsStatic && field.FieldType.IsValueType && IsUnityType(field.FieldType, "Vector3"),
    "Unexpected ZDO quaternion identity field.");
  Require(cctor.HasBody && !cctor.Body.HasExceptionHandlers && cctor.Body.MaxStackSize >= 2,
    "Unexpected ZDO initializer body.");

  var il = cctor.Body.Instructions;
  var names = new[] { "WriteFloat", "WriteVec3", "WriteQuaternion", "WriteInt", "WriteLong", "WriteString", "WriteByteArray" };
  var prefix = il.Count - names.Length * 4 - 1;
  Require((prefix == 5 || prefix == 9) && il[^1].OpCode == OpCodes.Ret, "Unexpected ZDO initializer body.");
  for (var i = 0; i < names.Length; i++)
  {
    var p = prefix + i * 4;
    Require(il[p].OpCode == OpCodes.Ldnull && il[p + 1].OpCode == OpCodes.Ldftn &&
      il[p + 1].Operand is MethodReference && il[p + 2].OpCode == OpCodes.Newobj &&
      il[p + 2].Operand is MethodReference && il[p + 3].OpCode == OpCodes.Stsfld &&
      il[p + 3].Operand is FieldDefinition store && store.DeclaringType == zdo && store.Name == names[i],
      "Unexpected ZDO delegate initialization.");
  }

  if (prefix == 9)
  {
    Require(il[0].OpCode == OpCodes.Ldsflda && il[0].Operand == field &&
      il[1].OpCode == OpCodes.Initobj && il[1].Operand is TypeReference vector && IsUnityType(vector, "Vector3") &&
      il.Skip(2).Take(7).All(i => i.OpCode == OpCodes.Nop), "Unexpected prepared ZDO initializer.");
    return (cctor, field, true);
  }

  Require(IsQuaternionGetter(il[0], "get_identity", false, "Quaternion") &&
    il[1].OpCode == OpCodes.Stloc_0 && il[2].OpCode == OpCodes.Ldloca_S &&
    il[2].Operand is VariableDefinition local && local.Index == 0 && IsUnityType(local.VariableType, "Quaternion") &&
    IsQuaternionGetter(il[3], "get_eulerAngles", true, "Vector3") &&
    il[4].OpCode == OpCodes.Stsfld && il[4].Operand == field,
    "Unexpected ZDO quaternion initializer; review the test-only patch.");
  return (cctor, field, false);
}

static bool IsUnityType(TypeReference type, string name) =>
  type.Namespace == "UnityEngine" && type.Name == name &&
  type.Scope is AssemblyNameReference scope && scope.Name == "UnityEngine.CoreModule";

static bool IsQuaternionGetter(Instruction instruction, string name, bool hasThis, string result) =>
  instruction.OpCode == OpCodes.Call && instruction.Operand is MethodReference method &&
  method.Name == name && method.HasThis == hasThis && !method.HasParameters &&
  IsUnityType(method.DeclaringType, "Quaternion") && method.ReturnType.IsValueType && IsUnityType(method.ReturnType, result);

static (Code OpCode, string? Member)[] DelegateInstructions(MethodDefinition method, int prefix) =>
  method.Body.Instructions.Skip(prefix).Select(i => (i.OpCode.Code, (i.Operand as MemberReference)?.FullName)).ToArray();

static void Require(bool condition, string message)
{
  if (!condition) throw new InvalidOperationException(message);
}

// Replace only the test copy's prefab lookup for the fixture's controlled value.
static void PreparePrefabLookup(string directory, IAssemblyResolver resolver)
{
  var path = new[] { "ExpandWorldPrefabs.dll", "ExpandWorldData.dll" }
    .Select(name => Path.Combine(directory, name)).Single(File.Exists);
  using var assembly = ReadAssembly(path, resolver);
  Require(assembly.Name.Name == Path.GetFileNameWithoutExtension(path) &&
    (assembly.MainModule.Attributes & ModuleAttributes.StrongNameSigned) == 0,
    "Expected an unsigned mod assembly in the test output.");
  var (method, existing) = CheckPrefabLookup(assembly);
  if (existing != null)
  {
    Console.WriteLine("Test-only prefab lookup already prepared.");
    return;
  }
  var module = assembly.MainModule;
  var field = new FieldDefinition("__b3PrefabField", FieldAttributes.Private | FieldAttributes.Static, module.TypeSystem.Object);
  method.DeclaringType.Fields.Add(field);
  var equals = new MethodReference("op_Equality", module.TypeSystem.Boolean, module.TypeSystem.String) { HasThis = false };
  equals.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
  equals.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));
  var il = method.Body.GetILProcessor();
  var original = method.Body.Instructions[0];
  foreach (var instruction in new[] {
    il.Create(OpCodes.Ldarg_1),
    il.Create(OpCodes.Ldstr, "MonsterAI.m_aggravatable"),
    il.Create(OpCodes.Call, equals),
    il.Create(OpCodes.Brfalse, original),
    il.Create(OpCodes.Ldsfld, field),
    il.Create(OpCodes.Brfalse, original),
    il.Create(OpCodes.Ldsfld, field),
    il.Create(OpCodes.Ret),
  }) il.InsertBefore(original, instruction);

  var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
  try
  {
    assembly.Write(temporary, new WriterParameters { Timestamp = 0, DeterministicMvid = true });
    using (var result = ReadAssembly(temporary, resolver))
      Require(CheckPrefabLookup(result).Field != null, "The test-only prefab lookup failed verification.");
    // Replace the test directory entry, never a possibly hard-linked build output.
    File.Move(temporary, path, true);
  }
  finally
  {
    if (File.Exists(temporary)) File.Delete(temporary);
  }
  Console.WriteLine("Prepared test-only prefab lookup in " + path);
}

static (MethodDefinition Method, FieldDefinition? Field) CheckPrefabLookup(AssemblyDefinition assembly)
{
  var helper = assembly.MainModule.GetType("Data.ZdoHelper");
  var method = helper.Methods.Single(m => m.Name == "GetField");
  Require(method.IsPrivate && method.IsStatic && method.HasBody && method.Body.Instructions.Count > 8 &&
    !method.Body.HasExceptionHandlers && method.ReturnType.MetadataType == MetadataType.Object &&
    method.Parameters.Count == 2 && method.Parameters[0].ParameterType.MetadataType == MetadataType.Int32 &&
    method.Parameters[1].ParameterType.MetadataType == MetadataType.String, "Unexpected prefab lookup method.");
  var field = helper.Fields.SingleOrDefault(f => f.Name == "__b3PrefabField");
  if (field == null) return (method, null);
  var il = method.Body.Instructions;
  Require(field.IsPrivate && field.IsStatic && field.FieldType.MetadataType == MetadataType.Object &&
    il[0].OpCode == OpCodes.Ldarg_1 && il[1].OpCode == OpCodes.Ldstr && Equals(il[1].Operand, "MonsterAI.m_aggravatable") &&
    il[2].OpCode == OpCodes.Call && il[2].Operand is MethodReference equals &&
    equals.FullName == "System.Boolean System.String::op_Equality(System.String,System.String)" &&
    il[3].OpCode == OpCodes.Brfalse && il[3].Operand == il[8] &&
    il[4].OpCode == OpCodes.Ldsfld && il[4].Operand == field &&
    il[5].OpCode == OpCodes.Brfalse && il[5].Operand == il[8] &&
    il[6].OpCode == OpCodes.Ldsfld && il[6].Operand == field && il[7].OpCode == OpCodes.Ret,
    "Unexpected prepared prefab lookup.");
  return (method, field);
}
