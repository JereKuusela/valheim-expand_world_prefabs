using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Data;
using NUnit.Framework;

namespace ExpandWorldPrefabs.Tests;

[TestFixture, NonParallelizable]
public class StoredBooleanReadTests
{
  private const string Key = "b3_stored_boolean";
  private const string ComponentKey = "MonsterAI.m_aggravatable";

  [TestCase(int.MinValue)]
  [TestCase(-1)]
  [TestCase(0)]
  [TestCase(1)]
  [TestCase(int.MaxValue)]
  public void ZdoInteger_MatchesNativeGetter(int value)
  {
    using var sample = new BooleanReadSample();
    var hash = ZdoHelper.Hash(Key);
    sample.StoreInt(hash, value);
    var expected = value != 0;

    Assert.That(sample.Zdo.GetBool(hash, false), Is.EqualTo(expected));
    Assert.That(sample.Zdo.GetBool(hash, true), Is.EqualTo(expected));
    Assert.That(sample.Zdo.GetBool(hash, out bool native), Is.True);
    Assert.That(native, Is.EqualTo(expected));
    Assert.That(ZdoHelper.TryGetInt(sample.Zdo, hash), Is.EqualTo(value));
    sample.AssertConsumers(Key, expected);
  }

  [TestCase(int.MinValue)]
  [TestCase(-1)]
  [TestCase(0)]
  [TestCase(1)]
  [TestCase(int.MaxValue)]
  public void PackedVariant_PreservesSignedInt32AndPrecedesLooseValue(int value)
  {
    using var sample = new BooleanReadSample();
    var hash = ZDOVars.s_variant;
    var expected = value != 0;
    sample.StoreInt(hash, expected ? 0 : 1);
    sample.StorePackedVariant(value);

    // Unlike stack/quality (UInt16 in the packed format), variant is Int32.
    Assert.That(ItemDataHelper.TryGetInt(sample.Zdo, hash, out var packed), Is.True);
    Assert.That(packed, Is.EqualTo(value));
    Assert.That(ZdoHelper.TryGetInt(sample.Zdo, hash), Is.EqualTo(value));
    sample.AssertConsumers(hash.ToString(CultureInfo.InvariantCulture), expected);
  }

  [Test]
  public void MissingPackedVariant_FallsThroughToLooseIntegerThenDefault()
  {
    using var sample = new BooleanReadSample();
    var hash = ZDOVars.s_variant;
    var key = hash.ToString(CultureInfo.InvariantCulture);
    Assert.That(ItemDataHelper.TryGetInt(sample.Zdo, hash, out _), Is.False);
    Assert.That(ZdoHelper.TryGetBool(sample.Zdo, hash), Is.Null);
    Assert.That(ZdoHelper.GetBool(sample.Zdo, key, "true"), Is.True);
    Assert.That(ZdoHelper.GetBool(sample.Zdo, key, "false"), Is.False);
    sample.StoreInt(hash, -1);
    sample.AssertConsumers(key, true);
  }

  [Test]
  public void MissingValue_KeepsNullableReadAndCallerFallbacks()
  {
    using var sample = new BooleanReadSample();
    var hash = ZdoHelper.Hash(Key);
    Assert.That(ZdoHelper.TryGetBool(sample.Zdo, hash), Is.Null);
    Assert.That(ZdoHelper.TryGetInt(sample.Zdo, hash), Is.Null);
    Assert.That(sample.Zdo.GetBool(hash, out bool native), Is.False);
    Assert.That(native, Is.False);
    Assert.That(sample.Zdo.GetBool(hash, false), Is.False);
    Assert.That(sample.Zdo.GetBool(hash, true), Is.True);
    Assert.That(ZdoHelper.GetInt(sample.Zdo, Key, "73"), Is.EqualTo(73));
    Assert.That(ZdoHelper.GetBool(sample.Zdo, Key, "false"), Is.False);
    Assert.That(ZdoHelper.GetBool(sample.Zdo, Key, "true"), Is.True);
    var f = sample.CreateFunctions();
    Assert.That(f.Replace($"<bool_{Key}>"), Is.EqualTo("false"));
    Assert.That(f.Replace($"<bool_{Key}=false>"), Is.EqualTo("false"));
    Assert.That(f.Replace($"<bool_{Key}=true>"), Is.EqualTo("true"));
    sample.AssertFilters(Key, false, f);
    Assert.That(new DataEntry(["int", Key, "0"]).Match(f, sample.Zdo), Is.True);
  }

  [TestCase(true)]
  [TestCase(false)]
  [TestCase(1)]
  public void ComponentFallback_KeepsStrictClrTypesAndStoredOverridePriority(object fieldValue)
  {
    using var sample = new BooleanReadSample();
    var field = typeof(MonsterAI).GetField("m_aggravatable")!;
    Assert.That(field.DeclaringType, Is.EqualTo(typeof(BaseAI)));
    Assert.That(field.FieldType, Is.EqualTo(typeof(bool)));

    // The test host has no Unity prefab registry. Substitute only its lookup result;
    // the real typed field readers, fallback and ZDO priority still execute.
    var lookup = typeof(ZdoHelper).GetField("__b3PrefabField", BindingFlags.Static | BindingFlags.NonPublic)!;
    Assert.That(lookup, Is.Not.Null, "Expected the Cecil-prepared test-only mod assembly.");
    lookup.SetValue(null, fieldValue);
    try
    {
      var hash = ZdoHelper.Hash(ComponentKey);
      bool? expectedBool = fieldValue is bool b ? b : null;
      int? expectedInt = fieldValue is int i ? i : null;
      Assert.That(ZdoHelper.TryGetBool(sample.Zdo, hash), Is.EqualTo(expectedBool));
      Assert.That(ZdoHelper.TryGetInt(sample.Zdo, hash), Is.EqualTo(expectedInt));
      Assert.That(ZdoHelper.GetBool(sample.Zdo, ComponentKey, "false"), Is.EqualTo(expectedBool ?? false));
      Assert.That(ZdoHelper.GetBool(sample.Zdo, ComponentKey, "true"), Is.EqualTo(expectedBool ?? true));
      Assert.That(ZdoHelper.GetInt(sample.Zdo, ComponentKey, "73"), Is.EqualTo(expectedInt ?? 73));
      var f = sample.CreateFunctions();
      sample.AssertFilters(ComponentKey, expectedBool ?? false, f);
      Assert.That(new DataEntry(["int", ComponentKey, "0"]).Match(f, sample.Zdo), Is.EqualTo((expectedInt ?? 0) == 0));
      sample.StoreInt(hash, expectedBool == true ? 0 : -1);
      sample.AssertConsumers(ComponentKey, expectedBool != true);
    }
    finally
    {
      lookup.SetValue(null, null);
    }
  }

}

// Like the existing component filter fixtures, use real storage but no live Unity objects.
internal sealed class BooleanReadSample : IDisposable
{
  private static uint nextId;
  public ZDO Zdo { get; }
  public BooleanReadSample()
  {
    Zdo = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
    typeof(ZDO).GetField("m_uid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
      .SetValue(Zdo, new ZDOID(-7403003L, ++nextId));
  }

  public void StoreInt(int hash, int value)
  {
    ZDOHelper.Init(ZDOExtraData.s_ints, Zdo.m_uid);
    ZDOExtraData.s_ints[Zdo.m_uid][hash] = value;
  }

  public void StorePackedVariant(int value)
  {
    // Valheim 1.0.32 ItemData.Load: durability, grid X/Y, world level,
    // field flags (0x10 = signed variant), variant, NewCheats flags.
    var pkg = new ZPackage();
    pkg.Write((byte)global::Version.Item.NewCheats);
    pkg.Write(10000);
    pkg.Write((byte)0);
    pkg.Write((byte)0);
    pkg.Write((byte)0);
    pkg.Write((byte)0x10);
    pkg.Write(value);
    pkg.Write((byte)0);
    ZDOHelper.Init(ZDOExtraData.s_byteArrays, Zdo.m_uid);
    ZDOExtraData.s_byteArrays[Zdo.m_uid][ZDOVars.s_itemData] = pkg.GetArray();
  }

  public ObjectFunctions CreateFunctions()
  {
    // The ordinary Functions constructor requires ZNet.instance (event time).
    var f = (ObjectFunctions)FormatterServices.GetUninitializedObject(typeof(ObjectFunctions));
    typeof(ObjectFunctions).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
      .Single(field => field.FieldType == typeof(ZDO)).SetValue(f, Zdo);
    return f;
  }

  public void AssertConsumers(string key, bool expected)
  {
    var hash = ZdoHelper.Hash(key);
    Assert.That(ZdoHelper.TryGetBool(Zdo, hash), Is.EqualTo(expected));
    Assert.That(ZdoHelper.GetBool(Zdo, key, "false"), Is.EqualTo(expected));
    Assert.That(ZdoHelper.GetBool(Zdo, key, "true"), Is.EqualTo(expected));
    var f = CreateFunctions();
    var text = expected ? "true" : "false";
    Assert.That(f.Replace($"<bool_{key}>"), Is.EqualTo(text));
    Assert.That(f.Replace($"<bool_{key}=false>"), Is.EqualTo(text));
    Assert.That(f.Replace($"<bool_{key}=true>"), Is.EqualTo(text));
    AssertFilters(key, expected, f);
  }

  public void AssertFilters(string key, bool expected, Functions f)
  {
    var positive = new DataEntry(["bool", key, "true"]);
    var negative = new DataEntry(["bool", key, "false"]);
    Assert.That(positive.Match(f, Zdo), Is.EqualTo(expected));
    Assert.That(positive.MatchNone(f, Zdo), Is.EqualTo(!expected));
    Assert.That(negative.Match(f, Zdo), Is.EqualTo(!expected));
    Assert.That(negative.MatchNone(f, Zdo), Is.EqualTo(expected));
  }

  public void Dispose()
  {
    ZDOExtraData.s_ints.Remove(Zdo.m_uid);
    ZDOExtraData.s_byteArrays.Remove(Zdo.m_uid);
  }
}
