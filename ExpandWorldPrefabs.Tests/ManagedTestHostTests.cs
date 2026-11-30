using System;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using HarmonyLib;
using MonoMod.Utils;
using NUnit.Framework;

namespace ExpandWorldPrefabs.Tests;

public class ManagedTestHostTests
{
  [Test]
  public void HarmonyUsesManagedAssembly()
  {
    var harmony = typeof(AccessTools).Assembly;
    Describe(harmony);
    Describe(typeof(DynamicMethodDefinition).Assembly);
    Describe(typeof(MonoMod.RuntimeDetour.Detour).Assembly);

    Assert.That(harmony.GetName().Version, Is.EqualTo(new System.Version(2, 9, 0, 0)));
    Assert.That(harmony.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName, Is.EqualTo(".NETStandard,Version=v2.0"));
    Assert.That(harmony.Location, Is.EqualTo(Path.Combine(TestContext.CurrentContext.TestDirectory, "0Harmony.dll")).IgnoreCase);

    var method = AccessTools.Method(typeof(Math), nameof(Math.Abs), [typeof(int)]);
    Assert.That(method, Is.EqualTo(typeof(Math).GetMethod(nameof(Math.Abs), [typeof(int)])));
    Assert.That(HarmonyLib.MethodInvoker.GetHandler(method)(null, -7), Is.EqualTo(7));
  }

  private static void Describe(Assembly assembly) =>
    TestContext.Progress.WriteLine($"Loaded {assembly.FullName} | {assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName} | {assembly.Location} | MVID {assembly.ManifestModule.ModuleVersionId}");
}
