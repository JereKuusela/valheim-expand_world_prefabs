// Shared code: keep identical in EWD, EWP and WEC (common/). Sync changes to all three.
using System.Collections.Generic;

namespace Data;

internal static class SaveRegistration
{
  internal static void Mark(ZDO? zdo, bool onlyPortals = false)
  {
    var man = ZDOMan.instance;
    if (zdo == null || man == null || ZNet.instance == null || !ZNet.instance.IsServer())
      return;
    var game = Game.instance;
    Mark(man, zdo, game ? game.PortalPrefabHash : null, onlyPortals);
  }

  internal static void Mark(ZDOMan man, ZDO zdo, List<int>? portalHashes, bool onlyPortals = false)
  {
    // The portal snapshot does not use the normal Persistent filter.
    if (portalHashes?.Contains(zdo.GetPrefab()) == true)
    {
      man.SetDirtyPortals();
      return;
    }
    if (!onlyPortals)
      man.SetDirtySector(zdo);
    // Without the prefab list, conservatively register the portal category too.
    if (portalHashes == null)
      man.SetDirtyPortals();
  }

  internal static void SetConnection(ZDO zdo, ZDOExtraData.ConnectionType type, ZDOID target)
  {
    if (type == ZDOExtraData.ConnectionType.Portal)
    {
      zdo.SetConnection(type, target);
      return;
    }

    // Native SetConnection marks portals only for the Portal connection type.
    ZDOExtraData.s_connections.TryGetValue(zdo.m_uid, out var previous);
    zdo.SetConnection(type, target);
    if (ZDOExtraData.s_connections.TryGetValue(zdo.m_uid, out var current) && !ReferenceEquals(previous, current))
      Mark(zdo, onlyPortals: true);
  }
}
