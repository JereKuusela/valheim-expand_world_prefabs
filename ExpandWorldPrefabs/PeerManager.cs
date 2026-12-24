using System.Collections.Generic;
using Data;
using HarmonyLib;
using Splatform;

namespace ExpandWorld.Prefab;

public class PeerManager
{
  private static bool IsPatched = false;
  private static readonly Dictionary<long, ZNetPeer> PeersByOwner = [];
  private static readonly Dictionary<ZNetPeer, PlatformUserID> PeerIds = [];

  private static readonly HashSet<ZNetPeer> HandledPeers = [];

  public static void Patch(Harmony harmony, bool shouldPatch)
  {
    if (shouldPatch && !IsPatched)
      DoPatch(harmony);
    if (!shouldPatch && IsPatched)
      DoUnpatch(harmony);
  }

  private static void DoPatch(Harmony harmony)
  {
    IsPatched = true;
    var method = AccessTools.Method(typeof(ZNet), nameof(ZNet.Disconnect));
    var patch = AccessTools.Method(typeof(PeerManager), nameof(DisconnectPrefix));
    harmony.Patch(method, prefix: new HarmonyMethod(patch));
    method = AccessTools.Method(typeof(ZNet), nameof(ZNet.ClearPlayerData));
    patch = AccessTools.Method(typeof(PeerManager), nameof(ClearPlayerDataPostfix));
    harmony.Patch(method, postfix: new HarmonyMethod(patch));
    method = AccessTools.Method(typeof(ZNet), nameof(ZNet.StopAll));
    patch = AccessTools.Method(typeof(PeerManager), nameof(Clear));
    harmony.Patch(method, postfix: new HarmonyMethod(patch));
  }

  private static void DoUnpatch(Harmony harmony)
  {
    IsPatched = false;
    var method = AccessTools.Method(typeof(ZNet), nameof(ZNet.Disconnect));
    var patch = AccessTools.Method(typeof(PeerManager), nameof(DisconnectPrefix));
    harmony.Unpatch(method, patch);
    method = AccessTools.Method(typeof(ZNet), nameof(ZNet.ClearPlayerData));
    patch = AccessTools.Method(typeof(PeerManager), nameof(ClearPlayerDataPostfix));
    harmony.Unpatch(method, patch);
    method = AccessTools.Method(typeof(ZNet), nameof(ZNet.StopAll));
    patch = AccessTools.Method(typeof(PeerManager), nameof(Clear));
    harmony.Unpatch(method, patch);
    Clear();
  }

  private static void Clear()
  {
    PeersByOwner.Clear();
    PeerIds.Clear();
    HandledPeers.Clear();
  }

  public static ZNetPeer? GetPeer(ZDO zdo) => GetPeer(zdo.GetOwner());
  public static ZNetPeer? GetPeer(long owner)
  {
    if (owner == 0 || !ZNet.instance) return null;
    if (!IsPatched) return ZNet.instance.GetPeer(owner);
    if (PeersByOwner.TryGetValue(owner, out var peer)) return peer;
    peer = ZNet.instance.GetPeer(owner);
    if (peer != null)
      PeersByOwner[owner] = peer;
    return peer;
  }

  private static void RemoveCachedPeer(long owner, ZNetPeer peer)
  {
    if (owner != 0)
      PeersByOwner.Remove(owner);

    var ownersToRemove = new List<long>();
    foreach (var entry in PeersByOwner)
    {
      if (entry.Value == peer)
        ownersToRemove.Add(entry.Key);
    }
    foreach (var cachedOwner in ownersToRemove)
      PeersByOwner.Remove(cachedOwner);
  }

  private static void DisconnectPrefix(ZNetPeer peer)
  {
    RemoveCachedPeer(peer.m_uid, peer);
    PeerIds.Remove(peer);
    HandledPeers.Remove(peer);
    var zdo = ZDOMan.instance.GetZDO(peer.m_characterID);
    if (zdo == null) return;
    Manager.Handle(ActionType.State, ["leave"], zdo);
  }

  private static readonly int PlayerHash = ZdoHelper.Hash("Player");
  public static void HandlePlayerCreatedState(ZDO zdo)
  {
    if (zdo.m_prefab != PlayerHash) return;
    // Chat messages rely on player list, so must update it immediatelly to work reliably.
    ZNet.instance.UpdatePlayerList();
    if (!IsPatched) return;
    var owner = zdo.GetOwner();
    var peer = GetPeer(owner);
    if (peer == null) return;
    if (HandledPeers.Contains(peer))
    {
      Manager.Handle(ActionType.State, ["respawn"], zdo);
    }
    else
    {
      HandledPeers.Add(peer);
      Manager.Handle(ActionType.State, ["join"], zdo);
    }
  }

  public static string GetPid(ZDO zdo)
  {
    var peer = GetPeer(zdo);
    if (peer != null && peer.IsReady())
      return GetPeerPid(peer);
    else if (Player.m_localPlayer)
      return "Server";
    return "";
  }
  public static long? GetCid(ZDO zdo)
  {
    var peer = GetPeer(zdo);
    if (peer != null)
    {
      var characterZdo = ZDOMan.instance.GetZDO(peer.m_characterID);
      if (characterZdo != null)
      {
        var cid = ZdoHelper.TryGetLong(characterZdo, ZDOVars.s_playerID);
        if (cid != null)
          return cid.Value;
      }
    }
    else if (Player.m_localPlayer)
      return Player.m_localPlayer.GetPlayerID();
    return null;
  }
  public static string GetPlatform(ZDO zdo)
  {
    var peer = GetPeer(zdo);
    if (peer != null && peer.IsReady())
      return GetPeerPlatform(peer);
    else if (Player.m_localPlayer)
      return "Server";
    return "";
  }
  public static string GetPName(ZDO zdo)
  {
    var peer = GetPeer(zdo);
    if (peer != null)
      return peer.m_playerName;
    else if (Player.m_localPlayer)
      return Player.m_localPlayer.GetPlayerName();
    return "";
  }
  public static string GetPChar(ZDO zdo)
  {
    var peer = GetPeer(zdo);
    if (peer != null)
      return peer.m_characterID.ToString();
    else if (Player.m_localPlayer)
      return Player.m_localPlayer.GetPlayerID().ToString();
    return "";
  }
  public static string GetPVisible(ZDO zdo)
  {
    var peer = GetPeer(zdo);
    if (peer != null)
      return peer.m_publicRefPos.ToString();
    else if (ZNet.instance)
      return ZNet.instance.IsReferencePositionPublic().ToString();
    return "";
  }
  public static string GetPlayerData(ZDO zdo, string key)
  {
    var peer = GetPeer(zdo);
    if (peer != null)
      return peer.m_serverSyncedPlayerData.TryGetValue(key, out var data) ? data : "";
    else if (Player.m_localPlayer)
      return ZNet.instance.m_serverSyncedPlayerData.TryGetValue(key, out var data) ? data : "";
    return "";
  }
  public static bool IsAdmin(ZDO zdo)
  {
    var peer = GetPeer(zdo);
    return peer != null ? ZNet.instance.IsAdmin(peer.m_socket.GetHostName()) : false;
  }

  private static string GetPeerPid(ZNetPeer peer) => GetPeerId(peer).m_userID.ToString();
  private static string GetPeerPlatform(ZNetPeer peer) => GetPeerId(peer).m_platform.ToString();
  private static PlatformUserID GetPeerId(ZNetPeer peer)
  {
    if (!IsPatched) return GetUserId(peer);
    if (!PeerIds.TryGetValue(peer, out var id))
      PeerIds[peer] = id = GetUserId(peer);
    return id;
  }
  private static PlatformUserID GetUserId(ZNetPeer peer)
  {
    if (ZNet.m_onlineBackend == OnlineBackendType.Steamworks)
      return new PlatformUserID(ZNet.instance.m_steamPlatform, peer.m_socket.GetHostName());
    else
      return new PlatformUserID(peer.m_socket.GetHostName());
  }
  private static void ClearPlayerDataPostfix(ZNetPeer peer)
  {
    RemoveCachedPeer(peer.m_uid, peer);
    PeerIds.Remove(peer);
    HandledPeers.Remove(peer);
  }
}

[HarmonyPatch(typeof(ZNet), nameof(ZNet.Awake))]
public class PeerManagerStartPatch
{
  static void Postfix(ZNet __instance) => PeerManager.Patch(EWP.Harmony, __instance.IsServer());
}
