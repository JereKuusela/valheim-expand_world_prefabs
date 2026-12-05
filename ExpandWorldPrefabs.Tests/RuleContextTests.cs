using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Data;
using ExpandWorld.Prefab;
using NUnit.Framework;

namespace ExpandWorldPrefabs.Tests;

[NonParallelizable]
public class RuleContextTests
{
  private static T Create<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

  [Test]
  public void CopiesAccumulateOnlyTheirOwnPokes()
  {
    var source = Create<Functions>();
    var first = source.CopyForRule();
    var second = source.CopyForRule();
    first.SetPokeTargets(1, [new ZDOID(1L, 1U)]);
    first.SetPokeTargets(2, [new ZDOID(1L, 2U)]);
    first.SetPokeTargets(1, [new ZDOID(1L, 1U)]);
    second.SetPokeTargets(1, [new ZDOID(1L, 3U)]);
    Assert.That(source.Amount, Is.Zero);
    Assert.That(first.Amount, Is.EqualTo(3));
    Assert.That(second.Amount, Is.EqualTo(1));
  }

  [Test]
  public void PokeArgumentsUseOnlyTheirOwnSlots()
  {
    var source = Create<Functions>();
    var first = source.CopyForRule();
    var second = source.CopyForRule();
    var poke = new Poke(new PokeYaml { pars = "<pokecount_1=-1>,<pokecount_2=-1>" });
    // Empty target lists exercise global poke slots without a game scene.
    first.SetPokeTargets(1, []);
    Assert.That(poke.GetArgs(first), Is.EqualTo(new[] { "0", "-1" }));
    Assert.That(poke.GetArgs(second), Is.EqualTo(new[] { "-1", "-1" }));
    first.SetPokeTargets(2, []);
    Assert.That(poke.GetArgs(first), Is.EqualTo(new[] { "0", "0" }));
    second.SetPokeTargets(1, []);
    Assert.That(poke.GetArgs(second), Is.EqualTo(new[] { "0", "-1" }));
    Assert.That(poke.GetArgs(source), Is.EqualTo(new[] { "-1", "-1" }));
  }

  [TestCase(true)]
  [TestCase(false)]
  public void ObjectListAndLazyCountsAreNotShared(bool evaluateFirst)
  {
    var source = Create<ObjectFunctions>();
    Assert.That(source.Resolve("objectcount", "-1"), Is.EqualTo("0"));
    var first = source.CopyWithSharedInventory();
    var second = source.CopyWithSharedInventory();
    first.SetObjectCounts([]);
    if (evaluateFirst)
      Assert.That(first.Resolve("objectcount_*", "-1"), Is.EqualTo("0"));
    Assert.That(second.Resolve("objectcount_*", "-1"), Is.EqualTo("-1"));
    Assert.That(second.Resolve("objectcount", "-1"), Is.EqualTo("0"));
    Assert.That(first.Resolve("objectcount_*", "-1"), Is.EqualTo("0"));
  }

  [Test]
  public void InventorySnapshotCanBeLoadedAfterCopiesAreCreated()
  {
    var source = Create<ObjectFunctions>();
    var first = source.CopyWithSharedInventory();
    var second = source.CopyWithSharedInventory();
    var inventory = typeof(ObjectFunctions).GetField("inventory", BindingFlags.Instance | BindingFlags.NonPublic)!;
    // Simulate the event's first inventory read without a Unity scene or ZDO store.
    inventory.SetValue(source, new List<ItemRecord> { new() { PrefabName = "Wood", Stack = 3 } });
    Assert.That(first.Resolve("item_Wood", ""), Is.EqualTo("3"));
    Assert.That(second.Resolve("item_Wood", ""), Is.EqualTo("3"));
  }
}
