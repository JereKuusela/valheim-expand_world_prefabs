using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Logging;
using Data;
using ExpandWorld.Prefab;
using NUnit.Framework;
using Service;
using UnityEngine;

namespace ExpandWorldPrefabs.Tests;

[NonParallelizable]
public class DirectPokeConditionTests
{
  private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
  private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
  private static readonly FieldInfo NetInstance = typeof(ZNet).GetField("m_instance", Static)!;
  private static readonly FieldInfo ManInstance = typeof(ZDOMan).GetField("s_instance", Static)!;
  private static readonly FieldInfo Objects = typeof(ZDOMan).GetField("m_objectsByID", Instance)!;
  private static readonly FieldInfo IdField = typeof(ZDO).GetField("m_uid", Instance)!;
  private static readonly FieldInfo Logger = typeof(Log).GetField("Logger", Static)!;
  private static readonly FieldInfo PrefabCache = typeof(PrefabHelper).GetField("PrefabCache", Static)!;
  private static readonly IDictionary Timers = (IDictionary)typeof(PokeTimers).GetField("ByTarget", Static)!.GetValue(null)!;
  private ZDO sender = null!;
  private ZDO receiver = null!;
  private ZDO connected = null!;
  private object? oldNet, oldMan, oldLogger;
  private CandidateContextScene? scene;

  private static T New<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

  private static ZDO NewZdo(uint id, string prefab, float x)
  {
    var zdo = New<ZDO>();
    IdField.SetValue(zdo, new ZDOID(-8301724L, id));
    zdo.m_prefab = prefab.GetStableHashCode();
    zdo.m_position = new Vector3(x, 0, 0);
    return zdo;
  }

  [SetUp]
  public void SetUp()
  {
    scene = new CandidateContextScene("Sender", "Receiver", "Connected");
    oldNet = NetInstance.GetValue(null);
    oldMan = ManInstance.GetValue(null);
    oldLogger = Logger.GetValue(null);
    NetInstance.SetValue(null, New<ZNet>());
    var manager = New<ZDOMan>();
    sender = NewZdo(1, "Sender", 0);
    receiver = NewZdo(2, "Receiver", 500);
    connected = NewZdo(3, "Connected", 600);
    Objects.SetValue(manager, new Dictionary<ZDOID, ZDO>
    {
      [sender.m_uid] = sender,
      [receiver.m_uid] = receiver,
      [connected.m_uid] = connected
    });
    ManInstance.SetValue(null, manager);
    ZDOExtraData.s_connections[connected.m_uid] = new ZDOConnection(ZDOExtraData.ConnectionType.SyncTransform, sender.m_uid);
    Log.Init(new ManualLogSource("DirectPokeConditionTests"));
    PrefabHelper.ClearCache();
    PrefabCache.SetValue(null, new Dictionary<string, int> { ["Receiver"] = receiver.m_prefab });
    PokeTimers.Clear();
  }

  [TearDown]
  public void TearDown()
  {
    PokeTimers.Clear();
    ZDOExtraData.s_connections.Remove(connected.m_uid);
    PrefabHelper.ClearCache();
    Logger.SetValue(null, oldLogger);
    ManInstance.SetValue(null, oldMan);
    NetInstance.SetValue(null, oldNet);
    scene?.Dispose();
  }

  private ObjectFunctions Context() => new(["start", receiver.m_uid.ToString()], sender);

  private void Add(PokeYaml yaml, Functions f) =>
    DelayedPoke.Add(new Poke(yaml), sender.m_uid, sender.m_position, Quaternion.identity, f);

  [TestCase("target", "1 = 0", "0", false)]
  [TestCase("target", "1 = 0", "5", false)]
  [TestCase("target", "1 = 1", "5", true)]
  [TestCase("target", null, "5", true)]
  [TestCase("target", "1 =", "5", false)]
  [TestCase("target", "<prefab> = Sender AND <par0> = start", "5", false)]
  [TestCase("target", "<prefab> = Receiver AND <par0> = start", "5", true)]
  [TestCase("self", "1 = 0", "5", false)]
  [TestCase("connected", "1 = 0", "5", false)]
  [TestCase("self", "<prefab> = Sender", "5", true)]
  [TestCase("connected", "<prefab> = Connected", "5", true)]
  public void DirectTargetsRespectCondition(string mode, string? condition, string delay, bool expected)
  {
    var f = Context();
    var yaml = new PokeYaml
    {
      target = mode == "target" ? "<par1>" : null,
      self = mode == "self" ? "true" : null,
      connected = mode == "connected" ? "true" : null,
      condition = condition,
      delay = delay,
      pars = "received"
    };
    Add(yaml, f);
    Assert.That(f.Amount, Is.EqualTo(expected ? 1 : 0));
    Assert.That(Timers.Count, Is.EqualTo(expected ? 1 : 0));
    if (expected) Assert.That(Timers.Contains(mode == "self" ? sender.m_uid : mode == "connected" ? connected.m_uid : receiver.m_uid), Is.True);
  }

  [TestCase(true)]
  [TestCase(false)]
  public void CombinedRepeatedPokeEvaluatesConditionPerCandidatePerAttempt(bool allowed)
  {
    var evaluations = 0;
    var arguments = 0;
    Api.RegisterFunctionHandler("directpokeconditionprobe", () => { evaluations++; return allowed ? "true" : "false"; });
    Api.RegisterFunctionHandler("directpokeargsprobe", () => { arguments++; return "received"; });
    try
    {
      var f = Context();
      Add(new PokeYaml
      {
        target = "<par1>",
        self = "true",
        connected = "true",
        weight = "1",
        condition = "<directpokeconditionprobe>",
        delay = "5",
        repeat = "1",
        pars = "<directpokeargsprobe>"
      }, f);
      Assert.That(evaluations, Is.EqualTo(6));
      Assert.That(arguments, Is.EqualTo(allowed ? 2 : 0));
      Assert.That(f.Amount, Is.EqualTo(allowed ? 6 : 0));
      Assert.That(Timers.Count, Is.EqualTo(allowed ? 3 : 0));
      if (allowed)
        foreach (var target in new[] { sender.m_uid, receiver.m_uid, connected.m_uid })
          Assert.That(((IList)Timers[target]!).Count, Is.EqualTo(2));
    }
    finally
    {
      Api.UnregisterFunctionHandler("directpokeconditionprobe");
      Api.UnregisterFunctionHandler("directpokeargsprobe");
    }
  }

  [Test]
  public void DirectTargetsAreIndividuallyFilteredBeforeScheduling()
  {
    var f = Context();
    Add(new PokeYaml
    {
      target = "<par1>",
      self = "true",
      connected = "true",
      condition = "<prefab> = Receiver OR <prefab> = Connected",
      delay = "5",
      repeat = "1",
      pars = "received"
    }, f);
    Assert.That(f.Amount, Is.EqualTo(4));
    Assert.That(Timers.Count, Is.EqualTo(2));
    Assert.That(Timers.Contains(sender.m_uid), Is.False);
    Assert.That(((IList)Timers[receiver.m_uid]!).Count, Is.EqualTo(2));
    Assert.That(((IList)Timers[connected.m_uid]!).Count, Is.EqualTo(2));
  }

  [TestCase("1 = 0", false)]
  [TestCase("<prefab> = Sender", false)]
  [TestCase("<prefab> = Receiver", true)]
  public void PrefabSearchKeepsConditionBehavior(string condition, bool expected)
  {
    var f = Context();
    Add(new PokeYaml { prefab = "Receiver", maxDistance = "10001", condition = condition, delay = "5", pars = "received" }, f);
    Assert.That(f.Amount, Is.EqualTo(expected ? 1 : 0));
    Assert.That(Timers.Count, Is.EqualTo(expected ? 1 : 0));
    if (expected) Assert.That(Timers.Contains(receiver.m_uid), Is.True);
  }
}
