using System.Collections.Generic;
using System.Linq;
using Data;
using Service;
using UnityEngine;
using Common;

namespace ExpandWorld.Prefab;


public class ObjectsFiltering
{
  // Note: Can include the object itself.
  public static ZDOID[] GetNearby(int limit, Object[] objects, Vector3 pos, Quaternion rot, Functions f, ZDOID? self, bool random)
  {
    if (objects.Length == 0) return [];
    foreach (var o in objects) o.Roll(f, pos, rot);
    var maxRadius = objects.Max(o => o.MaxDistance);
    if (maxRadius > 10000)
    {
      var zdos = ZDOMan.instance.m_objectsByID.Values;
      return GetObjects(limit, zdos, objects, f, self, random);
    }
    var zdoLists = GetSectorIndices(objects);
    return GetObjects(limit, zdoLists, objects, f, self, random);
  }
  public static ZDOID[] GetNearby(int limit, Object objects, Vector3 pos, Quaternion rot, Functions f, ZDOID? self, bool random)
    => GetNearby(limit, objects, pos, rot, f, self, random, null);

  internal static ZDOID[] GetNearby(int limit, Object objects, Vector3 pos, Quaternion rot, Functions f, ZDOID? self, bool random, HashSet<ZDOID>? connected)
  {
    objects.Roll(f, pos, rot);
    var maxRadius = objects.MaxDistance;
    if (maxRadius > 10000)
    {
      var zdos = ZDOMan.instance.m_objectsByID.Values;
      return GetObjects(limit, zdos, objects, f, self, random, connected);
    }
    var zdoLists = GetSectorIndices(objects);
    return GetObjects(limit, zdoLists.SelectMany(z => z), objects, f, self, random, connected);
  }
  internal static ZDOID[] GetObjects(int limit, IEnumerable<ZDO> zdos, Object objects, Functions f, ZDOID? self, bool random, HashSet<ZDOID>? connected)
  {
    var query = zdos.Where(z => objects.IsValid(z, f, self));
    if (connected != null)
      query = query.Where(z => connected.Contains(z.m_uid));
    if (limit > 0)
      query = random ? query.OrderBy(_ => Random.value).Take(limit) : query.OrderBy(z => Utils.DistanceXZ(z.m_position, objects.CachedPosition)).Take(limit);
    return [.. query.Select(z => z.m_uid)];
  }
  private static ZDOID[] GetObjects(int limit, List<List<ZDO>> zdoLists, Object[] objects, Functions f, ZDOID? self, bool random)
  {
    var query = zdoLists.SelectMany(z => z).Where(z => objects.Any(o => o.IsValid(z, f, self)));
    if (limit > 0)
      query = random ? query.OrderBy(_ => Random.value).Take(limit) : query.OrderBy(z => Utils.DistanceXZ(z.m_position, objects[0].CachedPosition)).Take(limit);
    return [.. query.Select(z => z.m_uid)];
  }
  private static ZDOID[] GetObjects(int limit, Dictionary<ZDOID, ZDO>.ValueCollection zdos, Object[] objects, Functions f, ZDOID? self, bool random)
  {
    var query = zdos.Where(z => objects.Any(o => o.IsValid(z, f, self)));
    if (limit > 0)
      query = random ? query.OrderBy(_ => Random.value).Take(limit) : query.OrderBy(z => Utils.DistanceXZ(z.m_position, objects[0].CachedPosition)).Take(limit);
    return [.. query.Select(z => z.m_uid)];
  }



  public static bool HasNearby(IRangeIntValue? limit, Object[] objects, ZDO zdo, Functions f)
  {
    if (objects.Length == 0) return true;
    foreach (var o in objects) o.Roll(f, zdo.m_position, zdo.GetRotation());
    var l = limit?.Get(f);
    var maxRadius = objects.Max(o => o.MaxDistance);
    if (maxRadius > 10000)
    {
      var zdos = ZDOMan.instance.m_objectsByID.Values;
      if (l == null)
        return HasAllObjects(zdos, objects, zdo.m_uid, f);
      else
        return HasLimitObjects(zdos, l, objects, zdo.m_uid, f);
    }
    var zdoLists = GetSectorIndices(objects);
    if (l == null)
      return HasAllObjects(zdoLists, objects, zdo.m_uid, f);
    else
      return HasLimitObjects(zdoLists, l, objects, zdo.m_uid, f);
  }
  public static bool HasNotNearby(IRangeIntValue? limit, Object[] objects, ZDO zdo, Functions f)
  {
    if (objects.Length == 0) return true;
    foreach (var o in objects) o.Roll(f, zdo.m_position, zdo.GetRotation());
    var l = limit?.Get(f);
    // Match the broad-search strategy used by HasNearby and GetNearby.
    // Large absence checks must not enumerate a square of empty sectors.
    if (objects.Max(o => o.MaxDistance) > 10000)
    {
      var zdos = ZDOMan.instance.m_objectsByID.Values;
      return l == null
        ? !HasAllObjects(zdos, objects, zdo.m_uid, f)
        : !HasLimitObjects(zdos, l, objects, zdo.m_uid, f);
    }
    var zdoLists = GetSectorIndices(objects);
    if (l == null)
      return !HasAllObjects(zdoLists, objects, zdo.m_uid, f);
    else
      return !HasLimitObjects(zdoLists, l, objects, zdo.m_uid, f);
  }

  public static Dictionary<int, Dictionary<string, int>> GetCounts(Object[] objects, ZDO zdo, Functions f, out Dictionary<string, int> totals)
  {
    Dictionary<int, Dictionary<string, int>> counts = [];
    totals = [];
    if (objects.Length == 0) return counts;
    foreach (var o in objects) o.Roll(f, zdo.m_position, zdo.GetRotation());
    var maxRadius = objects.Max(o => o.MaxDistance);
    IEnumerable<ZDO> candidates = maxRadius > 10000
      ? ZDOMan.instance.m_objectsByID.Values
      : GetSectorIndices(objects).SelectMany(z => z);
    foreach (var z in candidates)
    {
      string? name = null;
      var counted = false;
      for (var index = 0; index < objects.Length; index++)
      {
        if (!objects[index].IsValid(z, f, zdo.m_uid)) continue;
        name ??= ZNetScene.instance.GetPrefab(z.GetPrefab())?.name;
        if (name == null) break;
        if (!counted)
        {
          totals.TryGetValue(name, out var total);
          totals[name] = total + objects[index].Weight;
          counted = true;
        }
        if (!counts.TryGetValue(index + 1, out var slot))
          counts[index + 1] = slot = [];
        slot.TryGetValue(name, out var current);
        slot[name] = current + objects[index].Weight;
      }
    }
    return counts;
  }

  private static bool HasAllObjects(List<List<ZDO>> zdoLists, Object[] objects, ZDOID? self, Functions f)
  {
    foreach (var o in objects)
      if (!HasObject(zdoLists, o, self, f)) return false;
    return true;

    static bool HasObject(List<List<ZDO>> lists, Object filter, ZDOID? id, Functions functions)
    {
      foreach (var list in lists)
        foreach (var z in list)
          if (filter.IsValid(z, functions, id)) return true;
      return false;
    }
  }
  private static bool HasAllObjects(Dictionary<ZDOID, ZDO>.ValueCollection zdos, Object[] objects, ZDOID? self, Functions f)
  {
    foreach (var o in objects)
      if (!HasObject(zdos, o, self, f)) return false;
    return true;

    static bool HasObject(Dictionary<ZDOID, ZDO>.ValueCollection candidates, Object filter, ZDOID? id, Functions functions)
    {
      foreach (var z in candidates)
        if (filter.IsValid(z, functions, id)) return true;
      return false;
    }
  }
  private static bool HasLimitObjects(List<List<ZDO>> zdoLists, ValueRange<int> limit, Object[] objects, ZDOID? self, Functions f)
  {
    var counter = 0;
    var useMax = limit.Max > 0;
    foreach (var list in zdoLists)
    {
      foreach (var z in list)
      {
        var valid = objects.FirstOrDefault(o => o.IsValid(z, f, self));
        if (valid == null) continue;
        counter += valid.Weight;
        if (useMax && limit.Max < counter) return false;
        if (limit.Min <= counter && !useMax) return true;
      }
    }
    return limit.Min <= counter && counter <= limit.Max;
  }

  private static bool HasLimitObjects(Dictionary<ZDOID, ZDO>.ValueCollection zdos, ValueRange<int> limit, Object[] objects, ZDOID? self, Functions f)
  {
    var counter = 0;
    var useMax = limit.Max > 0;
    foreach (var z in zdos)
    {
      var valid = objects.FirstOrDefault(o => o.IsValid(z, f, self));
      if (valid == null) continue;
      counter += valid.Weight;
      if (useMax && limit.Max < counter) return false;
      if (limit.Min <= counter && !useMax) return true;
    }
    return limit.Min <= counter && counter <= limit.Max;
  }
  private static List<List<ZDO>> GetSectorIndices(Object[] objects)
  {
    List<List<ZDO>> zdoLists = [];
    HashSet<ZoneSystem.SectorIndex> handled = [];
    foreach (var o in objects)
      GetSectorIndices(o, zdoLists, handled);
    return zdoLists;
  }

  private static List<List<ZDO>> GetSectorIndices(Object objects)
  {
    List<List<ZDO>> zdoLists = [];
    HashSet<ZoneSystem.SectorIndex> handled = [];
    GetSectorIndices(objects, zdoLists, handled);
    return zdoLists;
  }

  private static void GetSectorIndices(Object o, List<List<ZDO>> zdoLists, HashSet<ZoneSystem.SectorIndex> handled)
  {
    float radius = o.MaxDistance;
    var corner1 = ZoneSystem.GetZone(o.CachedPosition + new Vector3(-radius, 0, -radius));
    var corner2 = ZoneSystem.GetZone(o.CachedPosition + new Vector3(radius, 0, radius));
    var zm = ZDOMan.instance;
    for (var x = corner1.x; x <= corner2.x; x++)
    {
      for (var y = corner1.y; y <= corner2.y; y++)
      {
        var sector = ZoneSystem.SectorToIndex(new Vector2s(x, y));
        if (!handled.Add(sector)) continue;
        var list = zm.m_objectsBySector[sector.Sector];
        if (list != null)
          zdoLists.Add(list);
        // Portals are not added to m_objectsBySector, so have to be handled separately.
        if (zm.m_portalObjects.TryGetValue(sector, out var portalList))
          zdoLists.Add(portalList);
      }
    }
  }
}
