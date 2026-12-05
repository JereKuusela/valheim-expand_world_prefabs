using System.Collections.Generic;
using HarmonyLib;
using Data;

namespace ExpandWorld.Prefab;

public class PrefabConnector
{
  private static bool IsPatched = false;
  private static readonly Dictionary<ZDOID, ZDOID> SwappedZDOs = [];
  private static readonly Dictionary<ZDOID, ZDOID> ReverseConnectionTable = [];

  public static void Patch(Harmony harmony, bool shouldPatch)
  {
    if (shouldPatch && !IsPatched)
      DoPatch(harmony);
    if (!shouldPatch && IsPatched)
      DoUnpatch(harmony);
    if (!shouldPatch)
    {
      SwappedZDOs.Clear();
      ReverseConnectionTable.Clear();
    }
  }

  private static void DoPatch(Harmony harmony)
  {
    IsPatched = true;
    var method = AccessTools.Method(typeof(ZDOExtraData), nameof(ZDOExtraData.SetConnection));
    var patch = AccessTools.Method(typeof(PrefabConnector), nameof(Prefix));
    harmony.Patch(method, prefix: new HarmonyMethod(patch));
  }

  private static void DoUnpatch(Harmony harmony)
  {
    IsPatched = false;
    var method = AccessTools.Method(typeof(ZDOExtraData), nameof(ZDOExtraData.SetConnection));
    var patch = AccessTools.Method(typeof(PrefabConnector), nameof(Prefix));
    harmony.Unpatch(method, patch);
  }

  public static void AddSwap(ZDOID from, ZDOID to)
  {
    SwappedZDOs[from] = to;
    // If the swapped ZDO is connected, update the connection.
    if (ZDOExtraData.s_connections.TryGetValue(from, out var conn))
    {
      ZDOExtraData.s_connections.Remove(from);
      ZDOExtraData.s_connections[to] = conn;
      if (from != to)
      {
        SaveRegistration.Mark(ZDOMan.instance.GetZDO(from));
        SaveRegistration.Mark(ZDOMan.instance.GetZDO(to));
      }
      // No need to use RPC here because the new ZDO was just created.
    }
    // If some other ZDO is connected to the swapped ZDO, update the connection.
    if (ReverseConnectionTable.TryGetValue(from, out var target))
    {
      if (ZDOExtraData.s_connections.TryGetValue(target, out var otherConn))
      {
        ZDOExtraData.s_connections[target] = new(otherConn.m_type, to);
        var zdo = ZDOMan.instance.GetZDO(target);
        if (zdo == null) return;
        if (otherConn.m_target != to)
          SaveRegistration.Mark(zdo);
        // This should guarantee that the change gets through even when not the owner.
        zdo.DataRevision += 100;
        ZDOMan.instance.ForceSendZDO(target);
      }
    }
  }
  // The idea is that if something tries to connect to a swapped ZDO, it will instead connect to the new ZDO.
  private static void Prefix(ZDOID zid, ZDOExtraData.ConnectionType connectionType, ref ZDOID target)
  {
    if (SwappedZDOs.TryGetValue(target, out var newZid))
    {
      target = newZid;
      var zdo = ZDOMan.instance.GetZDO(zid);
      // Deserialize can call SetConnection directly, without a ZDO revision change.
      if (!ZDOExtraData.s_connections.TryGetValue(zid, out var previous) ||
          previous.m_type != connectionType || previous.m_target != target)
        SaveRegistration.Mark(zdo);
      // This should guarantee that the change gets through even when not the owner.
      zdo.DataRevision += 100;
      ZDOMan.instance.ForceSendZDO(zid);
    }
    ReverseConnectionTable[target] = zid;
  }
}