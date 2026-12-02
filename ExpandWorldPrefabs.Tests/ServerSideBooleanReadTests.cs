using System.Collections.Generic;
using System.Reflection;
using Data;
using ExpandWorld.Prefab;
using NUnit.Framework;
using Service;

namespace ExpandWorldPrefabs.Tests;

[TestFixture, NonParallelizable]
public class ServerSideBooleanReadTests
{
  private const string Key = "ewp_b3_stored_boolean";
  private static readonly Dictionary<ZDOID, Dictionary<int, int>> Ints =
    (Dictionary<ZDOID, Dictionary<int, int>>)typeof(ServerSideData)
      .GetField("Ints", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

  [TestCase(int.MinValue)]
  [TestCase(-1)]
  [TestCase(0)]
  [TestCase(1)]
  [TestCase(int.MaxValue)]
  public void ServerInteger_PrecedesLooseValueAndFlowsThroughFiltersAndConditions(int value)
  {
    using var sample = new BooleanReadSample();
    var hash = ZdoHelper.Hash(Key);
    var id = sample.Zdo.m_uid;
    var expected = value != 0;
    sample.StoreInt(hash, expected ? 0 : 1);
    Assert.That(ServerSideData.ShouldUse(hash), Is.True);
    Ints.Add(id, new() { [hash] = value });
    try
    {
      Assert.That(ServerSideData.TryGetInt(id, hash, out var stored), Is.True);
      Assert.That(stored, Is.EqualTo(value));
      Assert.That(ZdoHelper.TryGetInt(sample.Zdo, hash), Is.EqualTo(value));
      sample.AssertConsumers(Key, expected);
      AssertSelection(sample, Key, expected);
    }
    finally
    {
      Ints.Remove(id);
    }
  }

  [Test]
  public void MissingServerInteger_FallsThroughToLooseStorageThenCallerDefault()
  {
    using var sample = new BooleanReadSample();
    var hash = ZdoHelper.Hash(Key);
    Assert.That(ServerSideData.ShouldUse(hash), Is.True);
    Assert.That(ServerSideData.TryGetInt(sample.Zdo.m_uid, hash, out _), Is.False);
    Assert.That(ZdoHelper.TryGetBool(sample.Zdo, hash), Is.Null);
    Assert.That(ZdoHelper.GetBool(sample.Zdo, Key, "true"), Is.True);
    Assert.That(ZdoHelper.GetBool(sample.Zdo, Key, "false"), Is.False);
    AssertSelection(sample, Key, false);
    AssertCondition($"<bool_{Key}=true>", sample.CreateFunctions(), true);
    AssertCondition($"<bool_{Key}=false>", sample.CreateFunctions(), false);
    sample.StoreInt(hash, -1);
    sample.AssertConsumers(Key, true);
  }

  [TestCase(int.MinValue)]
  [TestCase(-1)]
  [TestCase(0)]
  [TestCase(1)]
  [TestCase(int.MaxValue)]
  public void RegularInteger_FlowsThroughRequiredBannedFiltersAndConditions(int value)
  {
    using var sample = new BooleanReadSample();
    const string key = "b3_ewp_selection";
    sample.StoreInt(ZdoHelper.Hash(key), value);
    AssertSelection(sample, key, value != 0);
    AssertCondition($"<int_{key}> > 0", sample.CreateFunctions(), value > 0);
  }

  private static void AssertSelection(BooleanReadSample sample, string key, bool expected)
  {
    var f = sample.CreateFunctions();
    var filter = $"bool, {key}, true";
    var falseFilter = $"bool, {key}, false";
    var hash = filter.GetStableHashCode();
    var falseHash = falseFilter.GetStableHashCode();
    DataLoading.Data.TryGetValue(hash, out var previous);
    DataLoading.Data.TryGetValue(falseHash, out var previousFalse);
    try
    {
      Assert.That(new Filters([filter], null, null).Match(f, sample.Zdo), Is.EqualTo(expected));
      Assert.That(new Filters(null, [filter], null).Match(f, sample.Zdo), Is.EqualTo(!expected));
      Assert.That(new Filters([falseFilter], null, null).Match(f, sample.Zdo), Is.EqualTo(!expected));
      Assert.That(new Filters(null, [falseFilter], null).Match(f, sample.Zdo), Is.EqualTo(expected));
      AssertCondition($"<bool_{key}>", f, expected);
      AssertCondition($"NOT <bool_{key}>", f, !expected);
      AssertCondition($"<bool_{key}> = true", f, expected);
      AssertCondition($"<bool_{key}> != true", f, !expected);
    }
    finally
    {
      if (previous == null) DataLoading.Data.Remove(hash);
      else DataLoading.Data[hash] = previous;
      if (previousFalse == null) DataLoading.Data.Remove(falseHash);
      else DataLoading.Data[falseHash] = previousFalse;
    }
  }

  private static void AssertCondition(string condition, Functions f, bool expected)
  {
    Assert.That(Conditions.TryParse(condition, out var clause, out var error), Is.True, error);
    Assert.That(clause!.Evaluate(f), Is.EqualTo(expected), condition);
  }
}
