using System.Collections.Generic;
using System.Linq;
using Data;
using UnityEngine;

namespace ExpandWorld.Prefab;

public class Manager
{
  public static void HandleGlobal(ActionType type, string[] args, Vector3 pos, bool remove)
  {
    if (!ZNet.instance.IsServer()) return;
    Functions f = new(args, pos);
    var info = InfoSelector.SelectGlobalWeighted(type, args, f, pos, remove);
    var infos = InfoSelector.SelectGlobalSeparate(type, args, f, pos, remove);
    if (info == null && infos == null)
      info = InfoSelector.SelectGlobalFallback(type, args, f, pos, remove);

    var multiple = infos != null && (info != null || infos.Length > 1);
    if (info != null)
      HandleGlobal(info, multiple ? f.CopyForRule() : f, pos, remove);
    if (infos != null)
      foreach (var i in infos)
        HandleGlobal(i, multiple ? f.CopyForRule() : f, pos, remove);
  }
  private static void HandleGlobal(Rule info, Functions f, Vector3 pos, bool remove)
  {
    if (info.Chance != null)
    {
      var chance = info.Chance.Get(f);
      if (chance != null && chance < 1f)
      {
        if (chance <= 0f || UnityEngine.Random.value > chance)
          return;
      }
    }

    if (info.LogSources != null && Config.RuleLogging)
      RuleLog.Write(info.LogSources, f);
    DelayedExec.Add(info, f);
    if (info.Commands.Length > 0)
      Commands.Run(info, f);
    var weightedClientRpc = info.GetWeightedClientRpc(f);
    if (weightedClientRpc != null)
      weightedClientRpc.InvokeGlobal(f);
    if (info.ClientRpcs != null)
      GlobalClientRpc(info.ClientRpcs, f);
    PokeGlobal(info, f, pos);
  }
  public static bool Handle(ActionType type, string[] args, ZDOID id)
  {
    var zdo = ZDOMan.instance.GetZDO(id);
    if (zdo == null) return false;
    return Handle(type, args, zdo);
  }

  public static bool Handle(ActionType type, string[] args, ZDO zdo)
  {
    // Already destroyed before.
    if (ZDOMan.instance.m_deadZDOs.ContainsKey(zdo.m_uid)) return false;
    if (!ZNet.instance.IsServer()) return false;
    SupportAttach.SyncAttachedWorldTransform(zdo);
    ObjectFunctions f = new(args, zdo);
    var info = InfoSelector.SelectWeighted(type, zdo, args, f);
    var infos = InfoSelector.SelectSeparate(type, zdo, args, f);
    if (info == null && infos == null)
      info = InfoSelector.SelectFallback(type, zdo, args, f);
    if (info == null && infos == null) return false;

    var multiple = infos != null && (info != null || infos.Length > 1);
    bool ret = false;
    if (info != null)
      ret |= Handle(info, multiple ? f.CopyWithSharedInventory() : f, zdo);
    if (infos != null)
      foreach (var i in infos)
        ret |= Handle(i, multiple ? f.CopyWithSharedInventory() : f, zdo);
    return ret;
  }

  private static bool Handle(Rule info, ObjectFunctions f, ZDO zdo)
  {
    if (info.Chance != null)
    {
      var chance = info.Chance.Get(f);
      if (chance != null && chance < 1f)
      {
        if (chance <= 0f || UnityEngine.Random.value > chance)
          return false;
      }
    }

    if (info.Objects != null)
      f.SetObjectCounts(info.Objects);

    if (info.LogSources != null && Config.RuleLogging)
      RuleLog.Write(info.LogSources, f);
    DelayedExec.Add(info, f);
    if (info.Commands.Length > 0)
      Commands.Run(info, f);

    var weightedObjectRpc = info.GetWeightedObjectRpc(f);
    if (weightedObjectRpc != null)
      weightedObjectRpc.Invoke(zdo, f);
    var weightedClientRpc = info.GetWeightedClientRpc(f);
    if (weightedClientRpc != null)
      weightedClientRpc.Invoke(zdo, f);

    if (info.ObjectRpcs != null)
      ObjectRpc(info.ObjectRpcs, zdo, f);
    if (info.ClientRpcs != null)
      ClientRpc(info.ClientRpcs, zdo, f);

    var remove = info.Remove?.GetBool(f) == true;
    var data = DataHelper.Get(info.Data, f);
    var prefabOverride = remove ? null : data?.GetPrefabOverride(f, zdo.GetPrefab());
    var inject = info.InjectData ?? data?.CanBeInjected ?? false;
    var regenerate = prefabOverride.HasValue || (info.Regenerate && !inject);
    var attach = info.Attach?.Get(f);
    if (attach.HasValue && !SupportAttach.CanSync(zdo))
      regenerate = true;
    if (PersistPlayers.IsRealPlayer(zdo))
      regenerate = false;
    HandleSpawns(info, zdo, f, remove, regenerate, data, prefabOverride);
    Poke(info, zdo, f);
    Terrain(info, zdo, f);
    var drops = info.Drops?.Get(f);
    if (drops != null && drops == "true")
      SpawnDrops(zdo);
    else if (drops != null && drops != "false")
      SpawnItems(drops, zdo, f);
    // Original object was regenerated to apply data.
    if (remove || regenerate)
      DelayedRemove.Add(info.RemoveDelay?.Get(f) ?? 0f, zdo.m_uid, remove && info.TriggerRules);
    else
    {
      if (!info.TriggerRules)
        HandleChanged.IgnoreZdo = zdo.m_uid;
      var removeItems = info.RemoveItems;
      var addItems = info.AddItems;
      var hasSyncedDataChanges = false;
      if (data != null)
      {
        ZdoEntry entry = new(zdo);
        hasSyncedDataChanges = entry.LoadForInjection(data, f, zdo);
        if (hasSyncedDataChanges)
        {
          if (info.TriggerRules)
            HandleChanged.QueueData(zdo, entry);
          var position = zdo.m_position;
          var rotation = zdo.m_rotation;
          entry.Write(zdo);
          var game = Game.instance;
          RegisterTransformChange(ZDOMan.instance, zdo, position, rotation, game ? game.PortalPrefabHash : null);
        }
        else
          entry.WriteServer(zdo);
      }
      removeItems?.RemoveItems(f, zdo);
      addItems?.AddItems(f, zdo);
      var owner = info.Owner?.Get(f);
      if (info.OwnerServer)
        ServerOwned.Mark(zdo);
      else if (owner.HasValue)
      {
        ServerOwned.Unmark(zdo);
        zdo.SetOwner(owner.Value);
      }
      if (attach.HasValue)
        SupportAttach.Attach(zdo, attach.Value);
      var connect = info.Connect?.Get(f);
      if (connect.HasValue)
        SupportAttach.Connect(zdo, connect.Value);

      if (hasSyncedDataChanges || removeItems != null || addItems != null || attach.HasValue || connect.HasValue || owner.HasValue || info.OwnerServer)
        zdo.DataRevision += 100;
      HandleChanged.IgnoreZdo = ZDOID.None;
    }
    var cancel = info.Cancel?.GetBool(f) == true;

    return cancel;
  }
  internal static void RegisterTransformChange(ZDOMan man, ZDO zdo, Vector3 position, Vector3 rotation, List<int>? portalHashes)
  {
    // Direct rotation writes and non-owner movement may not mark the save dirty.
    if (position.Equals(zdo.m_position) && rotation.Equals(zdo.m_rotation)) return;
    if (portalHashes?.Contains(zdo.GetPrefab()) == true)
      man.SetDirtyPortals();
    else
    {
      if (zdo.Persistent)
        man.SetDirtySector(zdo);
      // Without the prefab list, a nonpersistent portal cannot be ruled out either.
      if (portalHashes == null)
        man.SetDirtyPortals();
    }
  }

  public static bool CheckCancel(ActionType type, string[] args, ZDO zdo)
  {
    if (!ZNet.instance.IsServer()) return false;
    SupportAttach.SyncAttachedWorldTransform(zdo);
    ObjectFunctions f = new(args, zdo);
    var info = InfoSelector.SelectWeighted(type, zdo, args, f);
    var infos = InfoSelector.SelectSeparate(type, zdo, args, f);
    if (info == null && infos == null)
      info = InfoSelector.SelectFallback(type, zdo, args, f);
    if (info == null && infos == null) return false;
    if (info?.Cancel?.GetBool(f) == true)
      return true;
    if (infos != null)
      return infos.Any(i => i.Cancel?.GetBool(f) == true);
    return false;
  }
  private static void HandleSpawns(Rule info, ZDO zdo, Functions f, bool remove, bool regenerate, DataEntry? customData, int? prefabOverride)
  {
    // Original object must be regenerated to apply data.
    var regenerateOriginal = !remove && regenerate;

    var weightedSpawn = info.GetWeightedSpawn(f);
    if (weightedSpawn != null)
      DelayedSpawn.Add(weightedSpawn, zdo, null, f);
    if (info.Spawns != null)
      foreach (var p in info.Spawns)
        DelayedSpawn.Add(p, zdo, null, f);

    var weightedSwap = info.GetWeightedSwap(f);
    if (info.Swaps == null && info.WeightedSwaps == null && !regenerateOriginal) return;
    var current = new DataEntry(zdo);
    current.LoadServerData(zdo);
    current.ByteArrays?.Remove(PokeTimers.StorageHash);
    var data = DataHelper.Merge(current, customData);
    if (weightedSwap != null)
      DelayedSpawn.Add(weightedSwap, zdo, data, f);
    if (info.Swaps != null)
      foreach (var p in info.Swaps)
        DelayedSpawn.Add(p, zdo, data, f);
    if (regenerateOriginal)
    {
      var removeItems = info.RemoveItems;
      var addItems = info.AddItems;
      ZdoEntry entry = new(zdo);
      if (prefabOverride.HasValue)
        entry.Prefab = prefabOverride.Value;
      if (data != null)
        entry.Load(data, f, zdo);
      var attach = info.Attach?.Get(f);
      if (attach.HasValue)
        SupportAttach.Attach(entry, attach.Value);
      var connect = info.Connect?.Get(f);
      if (connect.HasValue)
        SupportAttach.Connect(entry, connect.Value);
      var newZdo = DelayedSpawn.CreateObject(entry, false);
      if (newZdo != null)
      {
        removeItems?.RemoveItems(f, newZdo);
        addItems?.AddItems(f, newZdo);
        PrefabConnector.AddSwap(zdo.m_uid, newZdo.m_uid);
      }
    }
  }
  public static void RemoveZDO(ZDOID id, bool triggerRules)
  {
    if (!triggerRules)
      ZDOMan.instance.m_deadZDOs[id] = ZNet.instance.GetTime().Ticks;
    var zdo = ZDOMan.instance.GetZDO(id);
    if (zdo == null) return;
    zdo.SetOwnerInternal(ZDOMan.instance.m_sessionID);
    ZDOMan.instance.DestroyZDO(zdo);
  }


  public static void SpawnDrops(ZDO zdo)
  {
    if (ZNetScene.instance.m_instances.ContainsKey(zdo))
    {
      SpawnDrops(zdo, ZNetScene.instance.m_instances[zdo].gameObject);
    }
    else
    {
      var obj = ZNetScene.instance.CreateObject(zdo);
      obj.GetComponent<ZNetView>().m_ghost = true;
      ZNetScene.instance.m_instances.Remove(zdo);
      SpawnDrops(zdo, obj);
      UnityEngine.Object.Destroy(obj);
    }
  }
  private static void SpawnDrops(ZDO source, GameObject obj)
  {
    var previousSkip = HandleCreated.Skip;
    HandleCreated.Skip = true;
    try
    {
      if (obj.TryGetComponent<DropOnDestroyed>(out var drop))
      {
        drop.OnDestroyed();
      }
      if (obj.TryGetComponent<CharacterDrop>(out var characterDrop))
      {
        characterDrop.m_character = obj.GetComponent<Character>();
        if (characterDrop.m_character)
          characterDrop.OnDeath();
      }
      if (obj.TryGetComponent<Ragdoll>(out var ragdoll))
        ragdoll.SpawnLoot(ragdoll.GetAverageBodyPosition());
      if (obj.TryGetComponent<Piece>(out var piece))
      {
        if (obj.TryGetComponent<Plant>(out var _))
        {
          foreach (Piece.Requirement requirement in piece.m_resources)
            requirement.m_recover = true;
        }
        var zs = ZoneSystem.instance;
        var key = piece.FreeBuildKey();
        var free = zs.m_globalKeysEnums.Remove(key);
        piece.DropResources();
        if (free) zs.m_globalKeysEnums.Add(key);
      }
      if (obj.TryGetComponent<TreeBase>(out var tree))
      {
        var items = tree.m_dropWhenDestroyed.GetDropList();
        foreach (var item in items)
          CreateDrop(source, item);
      }
      if (obj.TryGetComponent<TreeLog>(out var log))
      {
        var items = log.m_dropWhenDestroyed.GetDropList();
        foreach (var item in items)
          CreateDrop(source, item);
      }
    }
    finally
    {
      HandleCreated.Skip = previousSkip;
    }
  }

  public static void CreateDrop(ZDO source, GameObject item)
  {
    var hash = item.name.GetStableHashCode();
    var zdo = ZdoEntry.Spawn(hash, item.transform.position, Vector3.zero, source.GetOwner());
    if (zdo == null) return;
  }
  public static void SpawnItems(string dataName, ZDO zdo, Functions f)
  {
    var data = DataHelper.Get(dataName);
    if (data == null) return;
    var items = data.GenerateItems(f, (Vector2i)new(10000, 10000));
    var previousSkip = HandleCreated.Skip;
    HandleCreated.Skip = true;
    try
    {
      foreach (var item in items)
        item.Spawn(zdo, f);
    }
    finally
    {
      HandleCreated.Skip = previousSkip;
    }
  }
  public static void Poke(Rule info, ZDO zdo, Functions f)
  {
    if (info.Pokes == null && info.WeightedPokes == null && info.LegacyPokes == null) return;
    var pos = zdo.m_position;
    var rot = zdo.GetRotation();
    if (info.LegacyPokes != null)
    {
      var zdos = ObjectsFiltering.GetNearby(info.PokeLimit, info.LegacyPokes, pos, rot, f, zdo.m_uid, false);
      var pokeParameter = Prefab.Poke.SplitArgs(f.Replace(info.PokeParameter));
      var delay = info.PokeDelay;
      DelayedPoke.Add(delay, zdos, pokeParameter);
    }
    var weightedPoke = info.GetWeightedPoke(f);
    if (weightedPoke != null)
      DelayedPoke.Add(weightedPoke, zdo.m_uid, pos, rot, f);
    if (info.Pokes == null) return;
    foreach (var poke in info.Pokes)
      DelayedPoke.Add(poke, zdo.m_uid, pos, rot, f);
  }

  public static void PokeGlobal(Rule info, Functions f, Vector3 pos)
  {
    if (info.LegacyPokes != null)
    {
      var zdos = ObjectsFiltering.GetNearby(info.PokeLimit, info.LegacyPokes, pos, Quaternion.identity, f, null, false);
      var pokeParameter = Prefab.Poke.SplitArgs(f.Replace(info.PokeParameter));
      var delay = info.PokeDelay;
      DelayedPoke.Add(delay, zdos, pokeParameter);
    }
    var weightedPoke = info.GetWeightedPoke(f);
    if (weightedPoke != null)
      DelayedPoke.AddGlobal(weightedPoke, pos, Quaternion.identity, f);
    if (info.Pokes == null) return;
    foreach (var poke in info.Pokes)
      DelayedPoke.AddGlobal(poke, pos, Quaternion.identity, f);
  }
  public static void Terrain(Rule info, ZDO zdo, Functions f)
  {
    if (info.Terrains == null) return;
    var pos = zdo.m_position;
    var rot = Quaternion.Euler(zdo.m_rotation);
    foreach (var terrain in info.Terrains)
    {
      var delay = terrain.Delay?.Get(f) ?? 0f;
      terrain.Get(f, pos, rot, out var p, out var s, out var resetRadius, out var settings);
      DelayedTerrain.Add(delay, p, s, settings, resetRadius);
    }
  }

  public static void ObjectRpc(ObjectRpcInfo[] info, ZDO zdo, Functions f)
  {
    foreach (var i in info)
      i.Invoke(zdo, f);
  }
  public static void ClientRpc(ClientRpcInfo[] info, ZDO zdo, Functions f)
  {
    foreach (var i in info)
      i.Invoke(zdo, f);
  }
  public static void GlobalClientRpc(ClientRpcInfo[] info, Functions f)
  {
    foreach (var i in info)
      i.InvokeGlobal(f);
  }
  public static void Rpc(long source, long target, ZDOID id, int hash, object[] parameters)
  {
    var router = ZRoutedRpc.instance;
    ZRoutedRpc.RoutedRPCData routedRPCData = new()
    {
      m_msgID = router.m_id + router.m_rpcMsgID++,
      m_senderPeerID = source,
      m_targetPeerID = target,
      m_targetZDO = id,
      m_methodHash = hash
    };
    ZRpc.Serialize(parameters, ref routedRPCData.m_parameters);
    routedRPCData.m_parameters.SetPos(0);
    if (target == router.m_id || target == ZRoutedRpc.Everybody)
      router.HandleRoutedRPC(routedRPCData);
    if (target != router.m_id)
      router.RouteRPC(routedRPCData);
  }
}
