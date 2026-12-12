using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Data;
using ExpandWorld.Prefab;
using NUnit.Framework;

namespace ExpandWorldPrefabs.Tests;

[NonParallelizable]
public class StateHookTests
{
  [TestCase("join", "join", true)]
  [TestCase("JOIN", "join", true)]
  [TestCase("join,leave", "leave", true)]
  [TestCase("join,leave", "respawn", false)]
  [TestCase("jo*", "join", true)]
  [TestCase("*spawn", "respawn", true)]
  [TestCase("*eav*", "leave", true)]
  [TestCase("J*N", "join", true)]
  [TestCase("*", "leave", true)]
  [TestCase("unknown*", "join", false)]
  [TestCase("leave", "join", false)]
  public void LocalStateRequirementMatchesWildcard(string pattern, string state, bool expected)
  {
    var type = new InfoType("Player", "state, " + pattern);
    Assert.That(InfoManager.RequiresState([type.Parameters[0]], state), Is.EqualTo(expected));
  }

  [TestCase(false, "rep*", "repair", "RPC_HealthChanged", "action", "SetTrigger")]
  [TestCase(false, "REPAIR", "repair", "RPC_HealthChanged", "action", "SetTrigger")]
  [TestCase(false, "repair,unknown", "repair", "RPC_HealthChanged", "action", "SetTrigger")]
  [TestCase(true, "doo*", "door", "UseDoor", "toggle", "RPC_ToggleOn")]
  [TestCase(true, "DOOR", "door", "UseDoor", "toggle", "RPC_ToggleOn")]
  [TestCase(true, "door,unknown", "door", "UseDoor", "toggle", "RPC_ToggleOn")]
  [TestCase(true, "it*", "item", "RPC_AddItem", "toggle", "RPC_ToggleOn")]
  public void HandlerSelectionUpdatesOnReload(bool client, string pattern, string exact, string rpc, string otherState, string otherRpc)
  {
    var handlerType = client ? typeof(HandleClientRPCs) : typeof(HandleRPC);
    Action<HashSet<string>> select = client ? HandleClientRPCs.SetRequiredStates : HandleRPC.SetRequiredStates;
    var handlers = GetHandlers(handlerType);
    var previous = new Hashtable(handlers);
    var parsed = new InfoType("test", (client ? "clientState, " : "state, ") + pattern);
    var hash = ZdoHelper.Hash(rpc);
    var otherHash = ZdoHelper.Hash(otherRpc);
    try
    {
      select([parsed.Parameters[0]]);
      Assert.That(handlers.Keys, Is.EquivalentTo(new[] { hash }));
      select([exact]);
      Assert.That(handlers.Keys, Is.EquivalentTo(new[] { hash }));
      select([pattern, exact, otherState]);
      Assert.That(handlers.Keys, Is.EquivalentTo(new[] { hash, otherHash }));
      select([otherState]);
      Assert.That(handlers.Keys, Is.EquivalentTo(new[] { otherHash }));
      select(["unknown*"]);
      Assert.That(handlers.Keys, Is.Empty);
      select([pattern]);
      select([]);
      Assert.That(handlers.Keys, Is.Empty);
    }
    finally
    {
      RestoreHandlers(handlers, previous);
    }
  }

  [TestCase(false)]
  [TestCase(true)]
  public void StateWithoutArgumentsRequiresAllStates(bool client)
  {
    var info = client ? InfoManager.ClientStateDatas : InfoManager.StateDatas;
    var method = typeof(InfoManager).GetMethod(client ? "GetRequiredClientStates" : "GetRequiredStates",
      BindingFlags.Static | BindingFlags.NonPublic)!;
    var type = new InfoType("Player", client ? "clientState" : "state");
    foreach (var entries in new[] { info.Weighted, info.Fallback, info.Separate })
    {
      var key = "Player".GetStableHashCode();
      var hadPrevious = entries.TryGetValue(key, out var previous);
      try
      {
        entries[key] = [new Rule { Args = type.Parameters }];
        var states = (HashSet<string>)method.Invoke(null, null)!;
        Assert.That(states, Does.Contain("*"));
        Assert.That(InfoManager.RequiresState(states, client ? "door" : "join"), Is.True);
      }
      finally
      {
        if (hadPrevious) entries[key] = previous!;
        else entries.Remove(key);
      }
    }
  }

  [Test]
  public void SharedDamageHandlerUpdatesOnReload()
  {
    var handlers = GetHandlers(typeof(HandleClientRPCs));
    var previous = new Hashtable(handlers);
    var hash = ZdoHelper.Hash("RPC_Damage");
    var hitHashes = new[] { hash, ZdoHelper.Hash("Hit"), ZdoHelper.Hash("RPC_OnHit") };
    try
    {
      HandleClientRPCs.SetRequiredStates(["damage"]);
      Assert.That(handlers.Keys, Is.EquivalentTo(new[] { hash }));
      var damage = ((Delegate)handlers[hash]!).Method;
      Assert.That(damage.Name, Is.EqualTo("RPCDamage"));

      HandleClientRPCs.SetRequiredStates(["damage", "hi*"]);
      Assert.That(handlers.Keys, Is.EquivalentTo(hitHashes));
      var combined = ((Delegate)handlers[hash]!).Method;
      Assert.That(combined.Name, Is.Not.EqualTo("MineRock5Damage"));
      Assert.That(combined, Is.Not.EqualTo(damage));

      HandleClientRPCs.SetRequiredStates(["hi*"]);
      Assert.That(handlers.Keys, Is.EquivalentTo(hitHashes));
      Assert.That(((Delegate)handlers[hash]!).Method, Is.EqualTo(combined));

      HandleClientRPCs.SetRequiredStates(["damage"]);
      Assert.That(handlers.Keys, Is.EquivalentTo(new[] { hash }));
      Assert.That(((Delegate)handlers[hash]!).Method, Is.EqualTo(damage));

      HandleClientRPCs.SetRequiredStates([]);
      Assert.That(handlers.Keys, Is.Empty);
    }
    finally
    {
      RestoreHandlers(handlers, previous);
    }
  }

  [Test]
  public void MineRock5HandlerUsesNativeSignature()
  {
    var pars = (ParameterInfo[])typeof(HandleClientRPCs).GetField("MineRock5DamagePars",
      BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
    Assert.That(pars[0].Member.DeclaringType, Is.EqualTo(typeof(MineRock5)));
    Assert.That(Array.ConvertAll(pars, p => p.ParameterType),
      Is.EqualTo(new[] { typeof(long), typeof(HitData), typeof(int) }));
  }

  [TestCase("RPCAddItemPars", typeof(CookingStation), typeof(string))]
  [TestCase("FermenterAddItemPars", typeof(Fermenter), typeof(int))]
  public void ItemHandlerUsesNativeSignature(string field, Type component, Type itemType)
  {
    var pars = (ParameterInfo[])typeof(HandleClientRPCs).GetField(field,
      BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
    Assert.That(pars[0].Member.DeclaringType, Is.EqualTo(component));
    Assert.That(Array.ConvertAll(pars, p => p.ParameterType),
      Is.EqualTo(new[] { typeof(long), itemType, typeof(bool) }));
  }

  [Test]
  public void StateWildcardDoesNotActivateSay()
  {
    var handlers = GetHandlers(typeof(HandleRPC));
    var previous = new Hashtable(handlers);
    try
    {
      HandleRPC.SetRequiredStates(["sa*"]);
      Assert.That(handlers.Keys, Is.EquivalentTo(new[] { ZdoHelper.Hash("SetSaddle") }));
      HandleRPC.SetRequiredStates(["*"]);
      Assert.That(handlers.Contains(ZdoHelper.Hash("Say")), Is.False);
      HandleRPC.SetRequiredStates(["*", "say"]);
      Assert.That(handlers.Contains(ZdoHelper.Hash("Say")), Is.True);
    }
    finally
    {
      RestoreHandlers(handlers, previous);
    }
  }

  private static IDictionary GetHandlers(Type type) =>
    (IDictionary)type.GetField("Handlers", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;

  private static void RestoreHandlers(IDictionary handlers, IDictionary previous)
  {
    handlers.Clear();
    foreach (DictionaryEntry entry in previous)
      handlers.Add(entry.Key, entry.Value);
  }
}
