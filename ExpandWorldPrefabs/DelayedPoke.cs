using System.Collections.Generic;
using Data;
using UnityEngine;
namespace ExpandWorld.Prefab;


public interface IPokeable
{
  public float Delay { get; set; }
  void ExecuteAction();
}
public class DelayedSinglePoke(float delay, ZDOID zdo, string[] args) : DelayedPoke, IPokeable
{
  private readonly ZDOID Zdo = zdo;
  private readonly string[] Args = args;

  float IPokeable.Delay { get => delay; set => delay = value; }
  public void ExecuteAction() => Poke(Zdo, Args);

}
public class DelayedMultiPoke(float delay, ZDOID[] zdos, string[] args) : DelayedPoke, IPokeable
{
  private readonly ZDOID[] Zdos = zdos;
  private readonly string[] Args = args;

  float IPokeable.Delay { get => delay; set => delay = value; }
  public void ExecuteAction() => Poke(Zdos, Args);

}

public class DelayedPoke
{
  public static void Add(Poke poke, ZDOID zdo, Vector3 pos, Quaternion rot, Functions f)
  {
    var chance = poke.Chance?.Get(f) ?? 1f;
    if (chance <= 0f || (chance < 1f && Random.value > chance))
      return;

    var delay = poke.Delay?.Get(f) ?? 0f;
    var repeat = poke.Repeat?.Get(f) ?? 0;
    var repeatInterval = poke.RepeatInterval?.Get(f) ?? delay;
    var repeatChance = poke.RepeatChance?.Get(f) ?? 1f;
    var delays = Helper.GenerateDelays(delay, repeat, repeatInterval, repeatChance);
    if (delays != null)
    {
      foreach (var d in delays)
        Add(poke, zdo, pos, rot, f, d);
    }
    else
      Add(poke, zdo, pos, rot, f, delay);

  }
  private static void Add(Poke poke, ZDOID zdo, Vector3 pos, Quaternion rot, Functions f, float delay)
  {
    var connected = poke.Connected?.GetBool(f) == true;
    if (poke.HasPrefab)
    {
      var random = poke.Random?.GetBool(f) == true;
      var limit = poke.Limit?.Get(f) ?? 0;
      var connectedZdos = connected ? new HashSet<ZDOID>(SupportAttach.GetConnnected(zdo)) : null;
      var zdos = ObjectsFiltering.GetNearby(limit, poke.Filter, pos, rot, f, zdo, random, connectedZdos);
      if (zdos.Length == 0) return;
      f.AddPokeTargets(poke.Slot, zdos);
      var args = poke.GetArgs(f);
      Add(delay, zdos, args);
      return;
    }
    var self = poke.Filter.AllowSelf(f);
    var target = poke.Target?.Get(f);
    if (!connected && (!self || target == null || target == zdo))
    {
      if ((self ? zdo : target) is not { } recipient || (!self && recipient == zdo)) return;
      if (!poke.Filter.MatchesCondition(recipient, f)) return;
      ZDOID[] recipients = [recipient];
      f.AddPokeTargets(poke.Slot, recipients);
      Add(delay, recipients, poke.GetArgs(f));
      return;
    }
    if (self || target != null || connected)
    {
      HashSet<ZDOID> targets = [];
      if (self)
        targets.Add(zdo);
      if (target != null && (self || target.Value != zdo))
        targets.Add(target.Value);
      if (connected)
        targets.UnionWith(SupportAttach.GetConnnected(zdo));
      targets.RemoveWhere(id => !poke.Filter.MatchesCondition(id, f));
      if (targets.Count == 0) return;
      ZDOID[] recipients = [.. targets];
      f.AddPokeTargets(poke.Slot, recipients);
      Add(delay, recipients, poke.GetArgs(f));
    }
  }
  public static void AddGlobal(Poke poke, Vector3 pos, Quaternion rot, Functions f)
  {
    var chance = poke.Chance?.Get(f) ?? 1f;
    if (chance <= 0f || (chance < 1f && Random.value > chance))
      return;

    var delay = poke.Delay?.Get(f) ?? 0f;
    var repeat = poke.Repeat?.Get(f) ?? 0;
    var repeatInterval = poke.RepeatInterval?.Get(f) ?? delay;
    var repeatChance = poke.RepeatChance?.Get(f) ?? 1f;
    var delays = Helper.GenerateDelays(delay, repeat, repeatInterval, repeatChance);
    if (delays != null)
    {
      foreach (var d in delays)
        AddGlobal(poke, pos, rot, f, d);
    }
    else
      AddGlobal(poke, pos, rot, f, delay);
  }
  private static void AddGlobal(Poke poke, Vector3 pos, Quaternion rot, Functions f, float delay)
  {
    var random = poke.Random?.GetBool(f) == true;
    var zdos = ObjectsFiltering.GetNearby(poke.Limit?.Get(f) ?? 0, poke.Filter, pos, rot, f, null, random);
    f.AddPokeTargets(poke.Slot, zdos);
    var args = poke.GetArgs(f);
    Add(delay, zdos, args);
  }
  public static void Add(float delay, ZDOID[] zdos, string[] args)
  {
    if (delay <= 0f)
      Poke(zdos, args);
    else
      PokeTimers.Add(delay, zdos, args);
  }
  public static void Execute() => PokeTimers.Execute();

  protected static void Poke(ZDOID[] zdos, string[] args)
  {
    foreach (var z in zdos)
      Manager.Handle(ActionType.Poke, args, z);
  }
  protected static void Poke(ZDOID zdo, string[] args)
  {
    Manager.Handle(ActionType.Poke, args, zdo);
  }
}