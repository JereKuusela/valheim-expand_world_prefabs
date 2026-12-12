using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Logging;
using Data;
using ExpandWorld.Prefab;
using NUnit.Framework;
using Service;
using UnityEngine;
using FilterObject = ExpandWorld.Prefab.Object;

namespace ExpandWorldPrefabs.Tests;

internal sealed class CandidateContextScene : IDisposable
{
  internal const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
  internal const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
  internal static T New<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
  private readonly FieldInfo sceneField = typeof(ZNetScene).GetField("s_instance", Static)!;
  private readonly FieldInfo dbField = typeof(ObjectDB).GetField("m_instance", Static)!;
  private readonly object? oldScene, oldDb;

  internal CandidateContextScene(params string[] names)
  {
    oldScene = sceneField.GetValue(null);
    oldDb = dbField.GetValue(null);
    var nameField = typeof(UnityEngine.Object).GetField("__candidatePrefabName", Instance)!;
    var prefabs = new Dictionary<int, GameObject>();
    foreach (var name in names.Append("Wood").Distinct())
    {
      var prefab = New<GameObject>();
      nameField.SetValue(prefab, name);
      prefabs.Add(name.GetStableHashCode(), prefab);
    }
    var scene = New<ZNetScene>();
    typeof(ZNetScene).GetField("m_namedPrefabs", Instance)!.SetValue(scene, prefabs);
    var db = New<ObjectDB>();
    typeof(ObjectDB).GetField("m_itemByHash", Instance)!.SetValue(db, prefabs);
    sceneField.SetValue(null, scene);
    dbField.SetValue(null, db);
    PrefabHelper.ClearCache();
    typeof(PrefabHelper).GetField("PrefabCache", Static)!.SetValue(null, names.Append("Wood").Distinct().ToDictionary(n => n, n => n.GetStableHashCode()));
  }
  public void Dispose()
  {
    PrefabHelper.ClearCache();
    sceneField.SetValue(null, oldScene);
    dbField.SetValue(null, oldDb);
  }
}

[TestFixture, NonParallelizable]
public class ObjectConditionContextTests
{
  private const string Key = "candidate_context_test";
  private const string Condition = "<int_candidate_context_test> = 20";
  private const BindingFlags Instance = CandidateContextScene.Instance;
  private const BindingFlags Static = CandidateContextScene.Static;
  private static readonly FieldInfo Net = typeof(ZNet).GetField("m_instance", Static)!;
  private static readonly FieldInfo Man = typeof(ZDOMan).GetField("s_instance", Static)!;
  private static readonly FieldInfo Logger = typeof(Log).GetField("Logger", Static)!;
  private static readonly FieldInfo TimersField = typeof(PokeTimers).GetField("ByTarget", Static)!;
  private CandidateContextScene? scene;
  private BooleanReadSample sender = null!, first = null!, second = null!;
  private object? oldNet, oldMan, oldLogger;
  private ObjectFunctions f = null!;
  private ZDO S => sender.Zdo;
  private ZDO A => first.Zdo;
  private ZDO B => second.Zdo;

  [SetUp]
  public void Setup()
  {
    oldNet = Net.GetValue(null); oldMan = Man.GetValue(null); oldLogger = Logger.GetValue(null);
    scene = new CandidateContextScene("Sender", "Receiver");
    Log.Init(new ManualLogSource("CandidateContextTests"));
    var net = CandidateContextScene.New<ZNet>();
    net.m_netTime = 123.25;
    Net.SetValue(null, net);
    sender = Sample("Sender", 100, 10, 0, 1);
    first = Sample("Receiver", 110, 20, 35, 2);
    second = Sample("Receiver", 120, 30, 70, 3);
    var manager = CandidateContextScene.New<ZDOMan>();
    typeof(ZDOMan).GetField("m_objectsByID", Instance)!.SetValue(manager, new Dictionary<ZDOID, ZDO> { [S.m_uid] = S, [A.m_uid] = A, [B.m_uid] = B });
    Man.SetValue(null, manager);
    PokeTimers.Clear();
    f = new ObjectFunctions("Sender", ["probe"], S);
  }

  private static BooleanReadSample Sample(string prefab, float x, int value, float angle, int wood)
  {
    var sample = new BooleanReadSample();
    sample.Zdo.m_prefab = prefab.GetStableHashCode();
    sample.Zdo.m_position = new Vector3(x, 0, 0);
    sample.Zdo.m_rotation = new Vector3(0, angle, 0);
    sample.StoreInt(Key.GetStableHashCode(), value);
    var pkg = new ZPackage();
    pkg.Write((int)global::Version.Item.Quality); pkg.Write(1); pkg.Write("Wood"); pkg.Write(wood);
    pkg.Write(100f); pkg.Write(0); pkg.Write(0); pkg.Write(false); pkg.Write(1);
    ZDOHelper.Init(ZDOExtraData.s_byteArrays, sample.Zdo.m_uid);
    ZDOExtraData.s_byteArrays[sample.Zdo.m_uid][ZDOVars.s_items] = pkg.GetArray();
    return sample;
  }

  [TearDown]
  public void Teardown()
  {
    PokeTimers.Clear();
    foreach (var sample in new[] { sender, first, second })
      if (sample != null)
      {
        ZDOExtraData.s_connections.Remove(sample.Zdo.m_uid);
        sample.Dispose();
      }
    Man.SetValue(null, oldMan); Net.SetValue(null, oldNet); Logger.SetValue(null, oldLogger);
    scene?.Dispose();
  }

  private static FilterObject Filter(string condition) => new(new ObjectYaml { maxDistance = "10001", condition = condition });
  private ZDOID[] Select(string condition, Functions? context = null) =>
    ObjectsFiltering.GetNearby(0, Filter(condition), S.m_position, Quaternion.identity, context ?? f, S.m_uid, false);

  [TestCase(100f, "3", false, false)]
  [TestCase(100f, "20", false, false)]
  [TestCase(-16500f, "90", false, true)]
  [TestCase(-16500f, "90", true, true)]
  public void NearbyVisitsRegularAndPortalBucketsOnce(float x, string radius, bool overlappingFilters, bool fallback)
  {
    var pos = new Vector3(x, 0, 0);
    A.m_position = B.m_position = pos;
    var sector = ZoneSystem.SectorToIndex(ZoneSystem.GetZone(pos));
    Assert.That(sector.Sector == 0, Is.EqualTo(fallback));
    var sectors = new List<ZDO>[512 * 512];
    sectors[sector.Sector] = [A];
    typeof(ZDOMan).GetField("m_objectsBySector", Instance)!.SetValue(ZDOMan.instance, sectors);
    typeof(ZDOMan).GetField("m_portalObjects", Instance)!.SetValue(ZDOMan.instance,
      new Dictionary<ZoneSystem.SectorIndex, List<ZDO>> { [sector] = [B] });
    var filter = new FilterObject(new ObjectYaml { maxDistance = radius });
    FilterObject[] filters = overlappingFilters ? [filter, new(new ObjectYaml { maxDistance = radius })] : [filter];

    Assert.That(ObjectsFiltering.GetNearby(0, filters, pos, Quaternion.identity, f, null, false), Is.EqualTo(new[] { A.m_uid, B.m_uid }));
  }

  [Test]
  public void NearbySelectsOnlyMatchingCandidate()
  {
    var selected = Select(Condition);
    Assert.That(selected.Length, Is.EqualTo(1), "Candidate context: expected one match for stored value 20");
    Assert.That(selected[0], Is.EqualTo(A.m_uid));
  }

  [Test]
  public void SenderMatchDoesNotSelectCandidates() => Assert.That(Select("<int_candidate_context_test> = 10"), Is.Empty);

  [Test]
  public void ObjectIdentityPositionRotationAndEventContext()
  {
    ZNet.instance.m_netTime = 999;
    Assert.That(Select("<prefab> = Receiver AND <x> = 110 AND <deg> = 35 AND <par0> = probe AND <ticks> = 1232500000"), Is.EqualTo(new[] { A.m_uid }));
    Assert.That(Select("<zdo> = " + B.m_uid), Is.EqualTo(new[] { B.m_uid }));
    Assert.That(f.Replace("<prefab>|<x>|<deg>|<par0>|<ticks>"), Is.EqualTo("Sender|100|0|probe|1232500000"));
  }

  [Test]
  public void InventoryIsNotInheritedFromSender()
  {
    Assert.That(f.Replace("<amount_Wood>"), Is.EqualTo("1"));
    Assert.That(Select("<amount_Wood> = 2"), Is.EqualTo(new[] { A.m_uid }));
    Assert.That(Select("<amount_Wood> = 3"), Is.EqualTo(new[] { B.m_uid }));
    Assert.That(f.Replace("<amount_Wood>"), Is.EqualTo("1"));
  }

  [Test]
  public void RequiredBannedAndLazyCountsUseCandidateConditions()
  {
    Assert.That(ObjectsFiltering.HasNearby(null, [Filter(Condition)], S, f), Is.True);
    Assert.That(ObjectsFiltering.HasNotNearby(null, [Filter(Condition)], S, f), Is.False);
    Assert.That(ObjectsFiltering.HasNearby(null, [Filter("<int_candidate_context_test> = 10")], S, f), Is.False);
    f.SetObjectCounts([Filter(Condition)]);
    Assert.That(f.Replace("<objectcount>"), Is.EqualTo("1"));
    Assert.That(Select("<objectcount> = 1 AND <objectcount_1> = 1"), Is.EquivalentTo(new[] { A.m_uid, B.m_uid }));
  }

  [Test]
  public void DynamicFilterAndSearchSettingsStillUseSender()
  {
    var prior = DataLoading.Data.ToDictionary(kv => kv.Key, kv => kv.Value);
    try
    {
      first.StoreInt("candidate_context_compare".GetStableHashCode(), 10);
      second.StoreInt("candidate_context_compare".GetStableHashCode(), 30);
      var filter = new FilterObject(new ObjectYaml
      {
        maxDistance = "<int_candidate_context_test>",
        condition = "<int_candidate_context_test> = 20",
        filters = ["int, candidate_context_compare, <int_candidate_context_test>"]
      });
      filter.Roll(f, S.m_position, Quaternion.identity);
      Assert.That(filter.MaxDistance, Is.EqualTo(10f));
      Assert.That(ObjectsFiltering.GetObjects(0, new[] { A, B }, filter, f, S.m_uid, false, null), Is.EqualTo(new[] { A.m_uid }));
      Assert.That(f.Replace("<int_candidate_context_test>"), Is.EqualTo("10"));
    }
    finally
    {
      DataLoading.Data.Clear();
      foreach (var kv in prior) DataLoading.Data[kv.Key] = kv.Value;
    }
  }

  [Test]
  public void CandidateServerDataAndComponentFallback()
  {
    var ints = (Dictionary<ZDOID, Dictionary<int, int>>)typeof(ServerSideData).GetField("Ints", Static)!.GetValue(null)!;
    var key = ZdoHelper.Hash("ewp_candidate_context");
    Assert.That(ServerSideData.ShouldUse(key), Is.True);
    first.StoreInt(key, 1); second.StoreInt(key, 1);
    ints.Add(A.m_uid, new Dictionary<int, int> { [key] = 2 });
    var lookup = typeof(ZdoHelper).GetField("__b3PrefabField", Static)!;
    try
    {
      Assert.That(Select("<int_ewp_candidate_context> = 2"), Is.EqualTo(new[] { A.m_uid }));
      lookup.SetValue(null, true);
      first.StoreInt(ZdoHelper.Hash("MonsterAI.m_aggravatable"), 0);
      Assert.That(Select("<bool_MonsterAI.m_aggravatable>"), Is.EqualTo(new[] { B.m_uid }));
    }
    finally { lookup.SetValue(null, null); ints.Remove(A.m_uid); }
  }

  [Test]
  public void CandidateOwnershipAndEvaluationOrder()
  {
    var set = typeof(ZDO).GetMethod("SetOwnerInternal", Instance)!;
    try
    {
      set.Invoke(A, new object[] { 1020L });
      set.Invoke(B, new object[] { 1030L });
      Assert.That(Select("<owner> = 1020"), Is.EqualTo(new[] { A.m_uid }));
    }
    finally { set.Invoke(A, new object[] { 0L }); set.Invoke(B, new object[] { 0L }); }
    var calls = 0;
    var filter = Filter("<candidatecontextprobe> = 1");
    Api.RegisterFunctionHandler("candidatecontextprobe", () => { calls++; return "1"; });
    try
    {
      Assert.That(ObjectsFiltering.HasNearby(null, [filter], S, f), Is.True);
      Assert.That(calls, Is.EqualTo(1), "Required-object early exit");
      calls = 0;
      filter.Roll(f, S.m_position, Quaternion.identity);
      Assert.That(ObjectsFiltering.GetObjects(1, new[] { A, B }, filter, f, S.m_uid, false, [B.m_uid]), Is.EqualTo(new[] { B.m_uid }));
      Assert.That(calls, Is.EqualTo(2), "Conditions precede connected-target membership");
    }
    finally { Api.UnregisterFunctionHandler("candidatecontextprobe"); }
  }

  [Test]
  public void GlobalContextAndPokeCountsKeepRuleState()
  {
    var global = new Functions("", ["probe"], S.m_position);
    global.SetPokeTargets(1, [S.m_uid]);
    Assert.That(ObjectsFiltering.GetNearby(0, Filter(Condition + " AND <par0> = probe AND <pokecount> = 1 AND <pokecount_1> = 1"), S.m_position, Quaternion.identity, global, null, false), Is.EqualTo(new[] { A.m_uid }));
    Assert.That(global.Replace("<prefab>"), Is.EqualTo(""));
    Assert.That(global.Replace("<pokecount>"), Is.EqualTo("1"));
  }

  [Test]
  public void ConnectedRepeatedPokeSelectsBeforeSchedulingAndKeepsSenderArguments()
  {
    ZDOExtraData.s_connections[A.m_uid] = new ZDOConnection(ZDOExtraData.ConnectionType.SyncTransform, S.m_uid);
    ZDOExtraData.s_connections[B.m_uid] = new ZDOConnection(ZDOExtraData.ConnectionType.SyncTransform, S.m_uid);
    var poke = new Poke(new PokeYaml { prefab = "Receiver", condition = Condition, maxDistance = "10001", connected = "true", repeat = "1", delay = "5", pars = "<int_candidate_context_test>,<par0>" });
    DelayedPoke.Add(poke, S.m_uid, S.m_position, Quaternion.identity, f);
    var timers = (IDictionary)TimersField.GetValue(null)!;
    Assert.That(timers.Count, Is.EqualTo(1));
    Assert.That(timers.Contains(A.m_uid), Is.True);
    var entries = (IList)timers[A.m_uid]!;
    Assert.That(entries.Count, Is.EqualTo(2));
    foreach (var entry in entries)
      Assert.That(entry!.GetType().GetField("Args", Instance)!.GetValue(entry), Is.EqualTo(new[] { "10", "probe" }));
  }
}
