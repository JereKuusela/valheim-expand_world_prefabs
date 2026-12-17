using System.Collections.Generic;
using System.Linq;
using Data;
using Service;
using UnityEngine;

namespace ExpandWorld.Prefab;

public class InfoSelector
{
  public static Rule? SelectWeighted(ActionType type, ZDO zdo, string[] args, Functions f)
  {
    var infos = InfoManager.Select(type);
    if (!infos.TryGetWeightedValue(zdo.m_prefab, out var data)) return null;
    return SelectInfo(data, zdo, args, f);
  }
  public static Rule? SelectFallback(ActionType type, ZDO zdo, string[] args, Functions f)
  {
    var infos = InfoManager.Select(type);
    if (!infos.TryGetFallbackValue(zdo.m_prefab, out var data)) return null;
    return SelectInfo(data, zdo, args, f);
  }
  public static Rule[]? SelectSeparate(ActionType type, ZDO zdo, string[] args, Functions f)
  {
    var infos = InfoManager.Select(type);
    if (!infos.TryGetSeparateValue(zdo.m_prefab, out var data)) return null;
    return SelectInfos(data, zdo.m_position, zdo, args, f);
  }

  private static Rule? SelectInfo(List<Rule> data, ZDO zdo, string[] args, Functions f)
  {
    var infos = SelectInfos(data, zdo.m_position, zdo, args, f);
    if (infos == null || infos.Length == 0) return null;
    return Randomize(infos, f);
  }

  private static Rule[]? SelectInfos(List<Rule> data, Vector3 pos, ZDO zdo, string[] args, Functions f)
  {
    if (data.Count == 0) return null;
    float? distance = null;
    bool? day = null;
    float? altitude = null;
    Heightmap.Biome? biome = null;
    var candidates = RuleArguments.Candidates(data, args)
      .Where(d =>
      {
        if (!RuleArguments.Match(d, args)) return false;
        if (d.Biomes == (Heightmap.Biome)(-1) && d.BannedBiomes == 0) return true;
        var current = biome ??= WorldGenerator.instance.GetBiome(pos);
        return ((d.Biomes & current) == current || d.AltBiomes != null) && (d.BannedBiomes & current) == 0;
      })
      .Where(d => d.Day?.GetBool(f) != false || (day ??= EnvMan.IsDay()) == false)
      .Where(d => d.Night?.GetBool(f) != false || (day ??= EnvMan.IsDay()) == true)
      .Where(d =>
        (d.MinDistance == null || !d.MinDistance.TryGet(f, out var min) || min < (distance ??= Utils.LengthXZ(pos))) &&
        (d.MaxDistance == null || !d.MaxDistance.TryGet(f, out var max) || max >= (distance ??= Utils.LengthXZ(pos))))
      .Where(d => d.MinY == null || !d.MinY.TryGet(f, out var v) || v < pos.y)
      .Where(d => d.MaxY == null || !d.MaxY.TryGet(f, out var v) || v >= pos.y)
      .Where(d => d.MinX == null || !d.MinX.TryGet(f, out var v) || v < pos.x)
      .Where(d => d.MaxX == null || !d.MaxX.TryGet(f, out var v) || v >= pos.x)
      .Where(d => d.MinZ == null || !d.MinZ.TryGet(f, out var v) || v < pos.z)
      .Where(d => d.MaxZ == null || !d.MaxZ.TryGet(f, out var v) || v >= pos.z)
      .Where(d =>
        (d.MinAltitude == null || !d.MinAltitude.TryGet(f, out var min) || min < (altitude ??= pos.y - ZoneSystem.instance.m_waterLevel)) &&
        (d.MaxAltitude == null || !d.MaxAltitude.TryGet(f, out var max) || max >= (altitude ??= pos.y - ZoneSystem.instance.m_waterLevel)))
      .Where(d => Helper.HasEveryGlobalKey(d.GlobalKeys, f))
      .Where(d => !Helper.HasAnyGlobalKey(d.BannedGlobalKeys, f))
      .Where(d => DataStorage.HasEveryKey(d.Keys, f))
      .Where(d => !DataStorage.HasAnyKey(d.BannedKeys, f))
      .Where(d => d.Condition == null || d.Condition.Evaluate(f));
    // Minor optimization to resolve simpler checks first (not measured).
    Rule[] linq = [.. candidates];
    if (linq.Length == 0) return null;
    if (linq.Any(d => d.AltBiomes != null || d.BannedAltBiomes != null))
    {
      var matchedBiome = biome ??= WorldGenerator.instance.GetBiome(pos);
      var altBiomes = WorldGenerator.instance.GetBiomeSector(pos).AltBiomes;
      linq = [.. linq.Where(d => CheckBiomes(d, matchedBiome, altBiomes))];
    }
    var checkEnvironments = false;
    var checkEvents = false;
    var checkObjects = false;
    var checkBannedObjects = false;
    var checkLocations = false;
    var checkPlayerEvents = false;
    var checkGroups = false;
    var checkFilters = false;
    var checkPaint = false;
    var checkTerrainHeight = false;
    var checkAdmin = false;
    foreach (var d in linq)
    {
      checkEnvironments |= d.Environments.Count > 0 || d.BannedEnvironments.Count > 0;
      checkEvents |= d.EventDistance != 0f;
      checkObjects |= d.Objects != null;
      checkBannedObjects |= d.BannedObjects != null;
      checkLocations |= d.Locations != null || d.BannedLocations != null;
      checkPlayerEvents |= d.PlayerEvents != null || d.BannedPlayerEvents != null;
      checkGroups |= d.Groups != null || d.BannedGroups != null;
      checkFilters |= d.Filters != null;
      checkPaint |= d.MinPaint != null || d.MaxPaint != null;
      checkTerrainHeight |= d.MinTerrainHeight != null || d.MaxTerrainHeight != null;
      checkAdmin |= d.Admin != null;
    }
    if (checkTerrainHeight)
    {
      var height = WorldGenerator.instance.GetHeight(pos.x, pos.z);
      linq = [.. linq.Where(d =>
        (d.MinTerrainHeight == null && d.MaxTerrainHeight == null)
        || Helper.ApproxBetween(height, d.MinTerrainHeight?.Get(f) ?? -1000000, d.MaxTerrainHeight?.Get(f) ?? 1000000)
      )];
    }
    if (checkEnvironments)
    {
      var environment = GetEnvironment(WorldGenerator.instance.GetBiomeSector(pos));
      linq = [.. linq
        .Where(d => d.Environments.Count == 0 || d.Environments.Contains(environment))
        .Where(d => !d.BannedEnvironments.Contains(environment))];
    }
    if (checkEvents)
    {
      var ev = ExpandWorldData.GetCurrentEvent(pos);
      // Three cases:
      // 1. Nothing set, always true.
      // 2. Only event distance set, any event is fine.
      // 3. Event name set, only that event is fine.
      // Event distance is zero only if nothing is set.
      linq = [.. linq.Where(d => d.EventDistance == 0f || (ev != null && (d.Events.Contains(ev.m_name) || d.Events.Count == 0) && d.EventDistance >= Utils.DistanceXZ(pos, ev.m_pos)))];
    }
    if (checkObjects)
    {
      linq = [.. linq.Where(d => d.Objects == null || ObjectsFiltering.HasNearby(d.ObjectsLimit, d.Objects, zdo, f))];
    }
    if (checkBannedObjects)
    {
      linq = [.. linq.Where(d => d.BannedObjects == null || ObjectsFiltering.HasNotNearby(d.BannedObjectsLimit, d.BannedObjects, zdo, f))];
    }
    if (checkAdmin)
    {
      var admin = PeerManager.IsAdmin(zdo);
      linq = [.. linq.Where(d => d.Admin == null || d.Admin.GetBool(f) == admin)];
    }
    if (checkLocations)
    {
      var zone = ZoneSystem.GetZone(pos);
      linq = [.. linq.Where(d => CheckLocations(d, pos, zone))];
    }
    if (checkPlayerEvents)
    {
      var eventData = PeerManager.GetPlayerData(zdo, "possibleEvents");
      var events = eventData.Split(',');
      linq = [.. linq.Where(d =>
      {
        if (d.BannedPlayerEvents != null && events.Any(ev => d.BannedPlayerEvents.Contains(ev))) return false;
        if (d.PlayerEvents == null) return true;
        return events.Any(ev => d.PlayerEvents.Contains(ev));
      })];
    }
    if (checkGroups)
    {
      var pid = PeerManager.GetPid(zdo);
      var cid = PeerManager.GetCid(zdo) ?? 0;
      linq = [.. linq.Where(d => CheckGroups(d, pid, cid))];
    }
    if (checkFilters)
    {
      linq = [.. linq.Where(d => d.Filters == null || d.Filters.Match(f, zdo))];
    }
    if (checkPaint)
    {
      var paint = Paint.GetPaint(pos, biome ??= WorldGenerator.instance.GetBiome(pos));
      linq = [.. linq.Where(d =>
        (d.MinPaint == null || (d.MinPaint.Value.b <= paint.b && d.MinPaint.Value.g <= paint.g && d.MinPaint.Value.r <= paint.r && d.MinPaint.Value.a <= paint.a)) &&
        (d.MaxPaint == null || (d.MaxPaint.Value.b >= paint.b && d.MaxPaint.Value.g >= paint.g && d.MaxPaint.Value.r >= paint.r && d.MaxPaint.Value.a >= paint.a)))];
    }
    return linq.Length == 0 ? null : linq;
  }
  private static bool CheckGroups(Rule d, string pid, long cid)
  {
    if (d.BannedGroups != null && d.BannedGroups.Any(group => Api.IsInGroup(pid, cid, group))) return false;
    if (d.Groups == null) return true;
    return d.Groups.Any(group => Api.IsInGroup(pid, cid, group));
  }
  private static bool CheckLocations(Rule d, Vector3 pos, Vector2s zone)
  {
    var locations = d.Locations;
    var exclusions = d.BannedLocations;
    if (locations == null && exclusions == null) return true;
    // +1 because the location can be at zone edge, so any distance can be on the next zone.
    int requiredSpan = (int)(d.LocationDistance / 64f) + 1;
    int bannedSpan = (int)(d.BannedLocationDistance / 64f) + 1;
    if (locations != null && exclusions != null && requiredSpan != bannedSpan)
      return Scan(null, exclusions, bannedSpan) && Scan(locations, null, requiredSpan);
    return Scan(locations, exclusions, exclusions == null ? requiredSpan : bannedSpan);

    bool Scan(LocationNames? required, LocationNames? banned, int span)
    {
      bool found = required == null;
      for (int i = zone.x - span; i <= zone.x + span; i++)
      {
        for (int j = zone.y - span; j <= zone.y + span; j++)
        {
          if (!ZoneSystem.instance.m_locationInstances.TryGetValue(new Vector2s(i, j), out var loc)) continue;
          var name = loc.m_location.m_prefabName;
          bool excluded = banned?.Contains(name) == true;
          var distance = excluded ? Utils.DistanceXZ(loc.m_position, pos) : 0f;
          if (excluded && distance <= (d.BannedLocationDistance == 0 ? loc.m_location.m_exteriorRadius : d.BannedLocationDistance))
            return false;
          if (found || !required!.Contains(name)) continue;
          if (!excluded) distance = Utils.DistanceXZ(loc.m_position, pos);
          if (distance <= (d.LocationDistance == 0 ? loc.m_location.m_exteriorRadius : d.LocationDistance))
          {
            if (banned == null) return true;
            found = true;
          }
        }
      }
      return found;
    }
  }
  private static Rule? Randomize(Rule[] valid, Functions f)
  {
    if (valid.Length == 0) return null;
    if (valid.Length == 1)
    {
      var rule = valid[0];
      var weight = rule.Weight?.Get(f) ?? 1f;
      if (weight >= 1f) return rule;
      return Random.Range(0f, Mathf.Max(1f, weight)) - weight <= 0f ? rule : null;
    }
    if (valid.Length == 2)
    {
      var first = valid[0].Weight?.Get(f) ?? 1f;
      var second = valid[1].Weight?.Get(f) ?? 1f;
      var roll = Random.Range(0f, Mathf.Max(1f, (float)(0d + first + second))) - first;
      if (roll <= 0f) return valid[0];
      return roll - second <= 0f ? valid[1] : null;
    }
    var weights = new float[valid.Length];
    double sum = 0;
    for (int i = 0; i < valid.Length; i++)
    {
      var weight = valid[i].Weight?.Get(f) ?? 1f;
      weights[i] = weight;
      sum += weight;
    }
    var totalWeight = Mathf.Max(1f, (float)sum);
    var random = Random.Range(0f, totalWeight);
    for (int i = 0; i < valid.Length; i++)
    {
      random -= weights[i];
      if (random <= 0f) return valid[i];
    }
    return null;
  }
  internal static bool CheckBiomes(Rule data, Heightmap.Biome biome, List<AltBiome> altBiomes) =>
    ((data.Biomes & biome) == biome || HasAltBiome(data.AltBiomes, altBiomes))
    && (data.BannedBiomes & biome) == 0
    && !HasAltBiome(data.BannedAltBiomes, altBiomes);

  private static bool HasAltBiome(HashSet<string>? names, List<AltBiome> altBiomes)
  {
    if (names == null) return false;
    foreach (var alt in altBiomes)
      if (names.Contains(alt.m_name)) return true;
    return false;
  }

  private static string GetEnvironment(BiomeSector biome)
  {
    var em = EnvMan.instance;
    var availableEnvironments = em.GetAvailableEnvironments(biome);
    if (availableEnvironments == null || availableEnvironments.Count == 0) return "";
    Random.State state = Random.state;
    var num = (long)ZNet.instance.GetTimeSeconds() / em.m_environmentDuration;
    Random.InitState((int)num);
    var env = em.SelectWeightedEnvironment(availableEnvironments);
    Random.state = state;
    return env.m_name.ToLower();
  }
  public static Rule? SelectGlobalWeighted(ActionType type, string[] args, Functions f, Vector3 pos, bool remove)
  {
    var infos = InfoManager.SelectGlobal(type);
    return SelectGlobalInfo(infos.Weighted, args, f, pos, remove);
  }
  public static Rule? SelectGlobalFallback(ActionType type, string[] args, Functions f, Vector3 pos, bool remove)
  {
    var infos = InfoManager.SelectGlobal(type);
    return SelectGlobalInfo(infos.Fallback, args, f, pos, remove);
  }
  public static Rule[]? SelectGlobalSeparate(ActionType type, string[] args, Functions f, Vector3 pos, bool remove)
  {
    var infos = InfoManager.SelectGlobal(type);
    return SelectGlobalInfos(infos.Separate, args, f, pos, remove);
  }

  private static Rule? SelectGlobalInfo(List<Rule> data, string[] args, Functions f, Vector3 pos, bool remove)
  {
    var infos = SelectGlobalInfos(data, args, f, pos, remove);
    if (infos == null || infos.Length == 0) return null;
    return Randomize(infos, f);
  }

  private static Rule[]? SelectGlobalInfos(List<Rule> data, string[] args, Functions f, Vector3 pos, bool remove)
  {
    if (data.Count == 0) return null;
    bool? day = null;
    float? distance = null;
    float? altitude = null;
    var linq = data
      .Where(d => RuleArguments.Match(d, args))
      .Where(d => remove == (d.Remove?.GetBool(f) == true))
      .Where(d => d.Day?.GetBool(f) != false || (day ??= EnvMan.IsDay()) == false)
      .Where(d => d.Night?.GetBool(f) != false || (day ??= EnvMan.IsDay()) == true)
      .Where(d =>
        (d.MinDistance == null || (distance ??= Utils.LengthXZ(pos)) >= d.MinDistance.Get(f)) &&
        (d.MaxDistance == null || (distance ??= Utils.LengthXZ(pos)) < d.MaxDistance.Get(f)))
      .Where(d => d.MinY == null || !d.MinY.TryGet(f, out var v) || v < pos.y)
      .Where(d => d.MaxY == null || !d.MaxY.TryGet(f, out var v) || v >= pos.y)
      .Where(d =>
        (d.MinAltitude == null || !d.MinAltitude.TryGet(f, out var min) || min < (altitude ??= pos.y - ZoneSystem.instance.m_waterLevel)) &&
        (d.MaxAltitude == null || !d.MaxAltitude.TryGet(f, out var max) || max >= (altitude ??= pos.y - ZoneSystem.instance.m_waterLevel)))
      .Where(d => Helper.HasEveryGlobalKey(d.GlobalKeys, f))
      .Where(d => !Helper.HasAnyGlobalKey(d.BannedGlobalKeys, f))
      .Where(d => DataStorage.HasEveryKey(d.Keys, f))
      .Where(d => !DataStorage.HasAnyKey(d.BannedKeys, f))
      .Where(d => d.Condition == null || d.Condition.Evaluate(f));


    Rule[] result = [.. linq];
    return result.Length == 0 ? null : result;
  }
}
