using System.Collections.Generic;
using System.Linq;
using Data;
using Service;
using UnityEngine;
using Common;

namespace ExpandWorld.Prefab;


public class ObjectsFiltering
{
  private static bool HasLargeRadius(Object[] objects) => System.Array.Exists(objects, static o => o.MaxDistance > 10000);

  // Note: Can include the object itself.
  public static ZDOID[] GetNearby(int limit, Object[] objects, Vector3 pos, Quaternion rot, Functions f, ZDOID? self, bool random)
  {
    if (objects.Length == 0) return [];
    foreach (var o in objects) o.Roll(f, pos, rot);
    if (HasLargeRadius(objects))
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
    var bounds = GetSectorBounds(objects);
    if (bounds.Min.x == bounds.Max.x && bounds.Min.y == bounds.Max.y)
    {
      var manager = ZDOMan.instance;
      var sector = ZoneSystem.SectorToIndex(bounds.Min.x, bounds.Min.y);
      IEnumerable<ZDO>? candidates = manager.m_objectsBySector[sector.Sector];
      if (manager.m_portalObjects.TryGetValue(sector, out var portals))
        candidates = candidates?.Concat(portals) ?? portals;
      return candidates == null ? [] : GetObjects(limit, candidates, objects, f, self, random, connected);
    }
    List<List<ZDO>> zdoLists = [];
    AddSectors(bounds, zdoLists);
    return GetObjects(limit, zdoLists.SelectMany(z => z), objects, f, self, random, connected);
  }
  internal static ZDOID[] GetObjects(int limit, IEnumerable<ZDO> zdos, Object objects, Functions f, ZDOID? self, bool random, HashSet<ZDOID>? connected)
  {
    var query = zdos.Where(z => objects.IsValid(z, f, self));
    if (connected != null)
      query = query.Where(z => connected.Contains(z.m_uid));
    if (limit == 1 && !random) return GetClosest(query, objects);
    if (limit > 0)
      query = random ? query.OrderBy(_ => Random.value).Take(limit) : query.OrderBy(z => Utils.DistanceXZ(z.m_position, objects.CachedPosition)).Take(limit);
    return [.. query.Select(z => z.m_uid)];
  }
  private static bool MatchesAny(Object[] objects, ZDO zdo, Functions f, ZDOID? self)
  {
    foreach (var o in objects)
      if (o.IsValid(zdo, f, self)) return true;
    return false;
  }
  private static ZDOID[] GetObjects(int limit, List<List<ZDO>> zdoLists, Object[] objects, Functions f, ZDOID? self, bool random)
  {
    var query = zdoLists.SelectMany(z => z).Where(z => MatchesAny(objects, z, f, self));
    if (limit == 1 && !random) return GetClosest(query, objects[0]);
    if (limit > 0)
      query = random ? query.OrderBy(_ => Random.value).Take(limit) : query.OrderBy(z => Utils.DistanceXZ(z.m_position, objects[0].CachedPosition)).Take(limit);
    return [.. query.Select(z => z.m_uid)];
  }
  private static ZDOID[] GetObjects(int limit, Dictionary<ZDOID, ZDO>.ValueCollection zdos, Object[] objects, Functions f, ZDOID? self, bool random)
  {
    var query = zdos.Where(z => MatchesAny(objects, z, f, self));
    if (limit == 1 && !random) return GetClosest(query, objects[0]);
    if (limit > 0)
      query = random ? query.OrderBy(_ => Random.value).Take(limit) : query.OrderBy(z => Utils.DistanceXZ(z.m_position, objects[0].CachedPosition)).Take(limit);
    return [.. query.Select(z => z.m_uid)];
  }


  private static ZDOID[] GetClosest(IEnumerable<ZDO> query, Object filter)
  {
    var matches = query.ToArray();
    var closest = matches.OrderBy(z => Utils.DistanceXZ(z.m_position, filter.CachedPosition)).FirstOrDefault();
    return closest == null ? [] : [closest.m_uid];
  }

  public static bool HasNearby(IRangeIntValue? limit, Object[] objects, ZDO zdo, Functions f)
  {
    if (objects.Length == 0) return true;
    foreach (var o in objects) o.Roll(f, zdo);
    var l = limit?.Get(f);
    if (HasLargeRadius(objects))
    {
      var zdos = ZDOMan.instance.m_objectsByID.Values;
      if (l == null)
        return HasAllObjects(zdos, objects, zdo.m_uid, f);
      else
        return HasLimitObjects(zdos, l, objects, zdo.m_uid, f);
    }
    if (l == null && objects.Length == 1)
      return HasObject(objects[0], zdo.m_uid, f);
    var zdoLists = GetSectorIndices(objects);
    if (l == null)
      return HasAllObjects(zdoLists, objects, zdo.m_uid, f);
    else
      return HasLimitObjects(zdoLists, l, objects, zdo.m_uid, f);
  }
  public static bool HasNotNearby(IRangeIntValue? limit, Object[] objects, ZDO zdo, Functions f)
    => objects.Length == 0 || !HasNearby(limit, objects, zdo, f);

  public static Dictionary<int, Dictionary<string, int>> GetCounts(Object[] objects, ZDO zdo, Functions f, out Dictionary<string, int> totals)
  {
    Dictionary<int, Dictionary<string, int>> counts = [];
    totals = [];
    if (objects.Length == 0) return counts;
    foreach (var o in objects) o.Roll(f, zdo);
    IEnumerable<ZDO> candidates = HasLargeRadius(objects)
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
  }
  private static bool HasObject(Object o, ZDOID? self, Functions f)
  {
    var bounds = GetSectorBounds(o);
    if (bounds.Min.x != bounds.Max.x || bounds.Min.y != bounds.Max.y)
    {
      List<List<ZDO>> zdoLists = [];
      AddSectors(bounds, zdoLists);
      return HasObject(zdoLists, o, self, f);
    }
    var zm = ZDOMan.instance;
    var sector = ZoneSystem.SectorToIndex(bounds.Min.x, bounds.Min.y);
    var list = zm.m_objectsBySector[sector.Sector];
    zm.m_portalObjects.TryGetValue(sector, out var portals);
    if (list != null)
      foreach (var z in list)
        if (o.IsValid(z, f, self)) return true;
    if (portals != null)
      foreach (var z in portals)
        if (o.IsValid(z, f, self)) return true;
    return false;
  }
  private static bool HasObject(List<List<ZDO>> zdoLists, Object o, ZDOID? self, Functions f)
  {
    foreach (var list in zdoLists)
      foreach (var z in list)
        if (o.IsValid(z, f, self)) return true;
    return false;
  }
  private static bool HasAllObjects(Dictionary<ZDOID, ZDO>.ValueCollection zdos, Object[] objects, ZDOID? self, Functions f)
  {
    foreach (var o in objects)
      if (!HasObject(zdos, o, self, f)) return false;
    return true;
  }
  private static bool HasObject(Dictionary<ZDOID, ZDO>.ValueCollection zdos, Object o, ZDOID? self, Functions f)
  {
    foreach (var z in zdos)
      if (o.IsValid(z, f, self)) return true;
    return false;
  }
  private static Object? FirstMatching(Object[] objects, ZDO z, Functions f, ZDOID? self)
  {
    foreach (var o in objects)
      if (o.IsValid(z, f, self)) return o;
    return null;
  }

  private static bool HasLimitObjects(List<List<ZDO>> zdoLists, ValueRange<int> limit, Object[] objects, ZDOID? self, Functions f)
  {
    var counter = 0;
    var useMax = limit.Max > 0;
    foreach (var list in zdoLists)
    {
      foreach (var z in list)
      {
        var valid = FirstMatching(objects, z, f, self);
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
      var valid = FirstMatching(objects, z, f, self);
      if (valid == null) continue;
      counter += valid.Weight;
      if (useMax && limit.Max < counter) return false;
      if (limit.Min <= counter && !useMax) return true;
    }
    return limit.Min <= counter && counter <= limit.Max;
  }
  private static List<List<ZDO>> GetSectorIndices(Object[] objects)
  {
    if (objects.Length == 1) return GetSectorIndices(objects[0]);
    if (objects.Length == 0) return [];
    if (objects.Length == 2 && objects[0].MaxDistance == objects[1].MaxDistance &&
        objects[0].CachedPosition.Equals(objects[1].CachedPosition))
      return GetSectorIndices(objects[0]);
    List<List<ZDO>> zdoLists = [];
    HashSet<uint> handled = [];
    var previous = GetSectorBounds(objects[0]);
    AddSectors(previous, zdoLists, handled);
    for (int i = 1; i < objects.Length; i++)
    {
      var bounds = GetSectorBounds(objects[i]);
      if (bounds.Min.x >= previous.Min.x && bounds.Min.y >= previous.Min.y &&
          bounds.Max.x <= previous.Max.x && bounds.Max.y <= previous.Max.y)
        continue;
      AddSectors(bounds, zdoLists, handled);
      previous = bounds;
    }
    return zdoLists;
  }

  private static List<List<ZDO>> GetSectorIndices(Object objects)
  {
    List<List<ZDO>> zdoLists = [];
    AddSectors(GetSectorBounds(objects), zdoLists);
    return zdoLists;
  }

  private static (Vector2s Min, Vector2s Max) GetSectorBounds(Object o)
  {
    float radius = o.MaxDistance;
    var corner1 = ZoneSystem.GetZone(o.CachedPosition + new Vector3(-radius, 0, -radius));
    var corner2 = ZoneSystem.GetZone(o.CachedPosition + new Vector3(radius, 0, radius));
    return (corner1, corner2);
  }

  private static void AddSectors((Vector2s Min, Vector2s Max) bounds, List<List<ZDO>> zdoLists, HashSet<uint>? handled = null)
  {
    var zm = ZDOMan.instance;
    var visitedFallbackSector = false;
    for (var x = (int)bounds.Min.x; x <= bounds.Max.x; x++)
    {
      for (var y = (int)bounds.Min.y; y <= bounds.Max.y; y++)
      {
        var sector = ZoneSystem.SectorToIndex(x, y);
        if (handled != null)
        {
          if (!handled.Add(sector.Sector)) continue;
        }
        else if (sector.Sector == 0)
        {
          if (visitedFallbackSector) continue;
          visitedFallbackSector = true;
        }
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
