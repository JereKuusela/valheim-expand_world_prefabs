using System;
using System.Collections.Generic;
using System.Linq;
using Data;
using HarmonyLib;
using Service;
using Common;
namespace ExpandWorld.Prefab;

public class Loading
{
  public static void LoadFromFiles(List<string> files, Dictionary<string, List<RuleYaml>> fileEntries)
  {
    if (Helper.IsClient()) return;
    RebuildFromCache(files, fileEntries);
  }

  private static void RebuildFromCache(List<string> files, Dictionary<string, List<RuleYaml>> fileEntries)
  {
    InfoManager.Clear();
    var data = files.Where(fileEntries.ContainsKey).SelectMany(f => fileEntries[f]).ToList();
    if (data.Count == 0)
    {
      RuleLog.Configure([]);
      Log.Warning($"Failed to load any prefab data.");
      InfoManager.Patch();
      return;
    }
    Log.Info($"Loaded {data.Count} prefab rules.");
    var items = data.SelectMany(FromData).ToList();
    RuleLog.Configure(items.SelectMany(item => item.LogSources ?? []).SelectMany(source => source.Files));
    foreach (var item in items)
      InfoManager.Add(item);
    InfoManager.Patch();
  }

  public static Rule[] FromData(RuleYaml data)
  {
    var waterLevel = ZoneSystem.instance.m_waterLevel;
    float? spawnDelay = data.delay == null && data.spawnDelay == null ? null : Math.Max(data.delay ?? 0f, data.spawnDelay ?? 0f);
    bool? triggerRules = data.triggerRules;

    var allSwaps = ParseSpawns(data.swap, data.swaps, spawnDelay, triggerRules);
    var allSpawns = ParseSpawns(data.spawn, data.spawns, spawnDelay, triggerRules);

    InfoType[] types = data.types == null
      ? [new InfoType(data.prefab, data.type)]
      : data.types.Select(s => new InfoType(data.prefab, s)).ToArray();
    if (data.prefab == "" && types.Any(t => t.Type != ActionType.GlobalKey && t.Type != ActionType.Key && t.Type != ActionType.Custom && t.Type != ActionType.Event && t.Type != ActionType.Time && t.Type != ActionType.RealTime && t.Type != ActionType.Config))
      Log.Warning($"Prefab missing for type {data.type}");
    HashSet<string> events = [.. Parse.ToList(data.events)];
    string[] commands = [.. data.command?.Items ?? [], .. data.commands ?? []];
    HashSet<string> environments = [.. Parse.ToList(data.environments).Select(s => s.ToLower())];
    HashSet<string> bannedEnvironments = [.. Parse.ToList(data.bannedEnvironments).Select(s => s.ToLower())];
    var locations = data.locations == null ? null : new LocationNames([.. Parse.ToList(data.locations)]);
    var bannedLocations = data.bannedLocations == null ? null : new LocationNames([.. Parse.ToList(data.bannedLocations)]);
    HashSet<string>? playerEvents = data.playerEvents == null ? null : [.. Parse.ToList(data.playerEvents)];
    HashSet<string>? bannedPlayerEvents = data.bannedPlayerEvents == null ? null : [.. Parse.ToList(data.bannedPlayerEvents)];
    HashSet<string>? groups = data.groups == null ? null : [.. Parse.ToList(data.groups)];
    HashSet<string>? bannedGroups = data.bannedGroups == null ? null : [.. Parse.ToList(data.bannedGroups)];
    var objectsLimit = data.objectsLimit == null ? null : DataValue.RangeInt(data.objectsLimit);
    var objects = data.objects == null ? null : ParseObjects(data.objects.Data);
    var bannedObjects = data.bannedObjects == null ? null : ParseObjects(data.bannedObjects.Data);
    var bannedObjectsLimit = data.bannedObjectsLimit == null ? null : DataValue.RangeInt(data.bannedObjectsLimit);

    var filters = data.filters == null && data.bannedFilters == null ? null : new Filters(data.filters, data.bannedFilters, data.filterLimit);

    var legacyPokes = data.pokes == null ? null : ParseObjects(data.pokes);

    var allPokes = data.poke == null ? null : ParsePokes(data.poke);
    var allExecs = data.exec == null ? null : ParseExecs(data.exec.Data);

    var terrains = data.terrain == null ? null : data.terrain.Select(s => new Terrain(s)).ToArray();
    var allObjectRpcs = ParseObjectRpcs(data);
    var allClientRpcs = ParseClientRpcs(data);
    var minPaint = data.minPaint != "" ? Parse.Color(data.minPaint, 0f) : data.paint != "" ? Parse.Color(data.paint, 0f) : null;
    var maxPaint = data.maxPaint != "" ? Parse.Color(data.maxPaint, 1f) : data.paint != "" ? Parse.Color(data.paint, 0f) : null;
    var condition = ParseCondition(data);
    var addItems = HandleItems(data.addItems);
    var removeItems = HandleItems(data.removeItems);
    var minTerrainHeight = data.minTerrainHeight == null ? null : DataValue.Float(data.minTerrainHeight);
    var maxTerrainHeight = data.maxTerrainHeight == null ? null : DataValue.Float(data.maxTerrainHeight);
    if (data.terrainHeight != null)
    {
      // Expected format is either single value or min;max.
      var split = Parse.Kvp(data.terrainHeight, ';');
      if (split.Value == "")
      {
        minTerrainHeight = DataValue.Float(split.Key);
        maxTerrainHeight = DataValue.Float(split.Key);
      }
      else
      {
        minTerrainHeight = DataValue.Float(split.Key);
        maxTerrainHeight = DataValue.Float(split.Value);
      }
    }
    string[] allAltBiomes = data.biomes == "" && data.bannedBiomes == ""
      ? []
      : AltBiomeList.m_altBiomes.Select(ab => ab.m_name).ToArray();
    var logSources = data.log?.Normalize(data.logFile, message =>
      Log.Warning("Rule " + data.prefab + " (" + data.type + "): " + message));
    return [.. types.Select(t =>
    {
      var d = t.Type != ActionType.Destroy ? data.data?.Name ?? "" : "";
      bool? remove = t.Type == ActionType.Destroy ? false : allSwaps != null ? true : data.remove == "" ? false : null;
      return new Rule()
      {
        Prefabs = data.prefab,
        ExcludedPrefabs = data.excludePrefab,
        Type = t.Type,
        Fallback = data.fallback,
        Args = t.Parameters,
        Remove = remove == null ? data.remove == null ? null : DataValue.Bool(data.remove) : new ConstantBoolValue(remove.Value),
        Regenerate = d != "" || data.addItems != "" || data.removeItems != "",
        RemoveDelay = data.removeDelay == null ? null : DataValue.Float(data.removeDelay),
        Drops =  data.drops == null ? null : DataValue.String(data.drops),
        Spawns = allSpawns?.Item1,
        WeightedSpawns = allSpawns?.Item2,
        Swaps = allSwaps?.Item1,
        WeightedSwaps = allSwaps?.Item2,
        Data = DataValue.String(d),
        InjectData = data.injectData,
        Commands = commands,
        LogSources = logSources,
        Weight = data.weight == null ? null : DataValue.Float(data.weight),
        Chance = data.chance == null ? null : DataValue.Float(data.chance),
        Day = data.day == null ? null : DataValue.Bool(data.day),
        Night = data.night == null ? null : DataValue.Bool(data.night),
        MinDistance = data.minDistance == null ? null : Parse.TryFloat(data.minDistance, out var minDistance) ? minDistance < 1f ? new ConstantFloatValue(minDistance * 10000f) : new ConstantFloatValue(minDistance) : DataValue.Float(data.minDistance),
        MaxDistance = data.maxDistance == null ? null : Parse.TryFloat(data.maxDistance, out var maxDistance) ? maxDistance < 1f ? new ConstantFloatValue(maxDistance * 10000f) : new ConstantFloatValue(maxDistance) : DataValue.Float(data.maxDistance),
        MinY = data.minY == null ? null : DataValue.Float(data.minY),
        MaxY = data.maxY == null ? null : DataValue.Float(data.maxY),
        MinX = data.minX == null ? null : DataValue.Float(data.minX),
        MaxX = data.maxX == null ? null : DataValue.Float(data.maxX),
        MinZ = data.minZ == null ? null : DataValue.Float(data.minZ),
        MaxZ = data.maxZ == null ? null : DataValue.Float(data.maxZ),
        MinAltitude = data.minAltitude == null ? null : DataValue.Float(data.minAltitude),
        MaxAltitude = data.maxAltitude == null ? null : DataValue.Float(data.maxAltitude),
        Biomes = Helper.ToBiomeFilter(data.biomes, true, allAltBiomes, out var altBiomes),
        AltBiomes = altBiomes,
        BannedBiomes = Helper.ToBiomeFilter(data.bannedBiomes, false, allAltBiomes, out var bannedAltBiomes),
        BannedAltBiomes = bannedAltBiomes,
        Environments = environments,
        BannedEnvironments = bannedEnvironments,
        GlobalKeys = [.. Parse.ToList(data.globalKeys).Select(FormatKey)],
        BannedGlobalKeys = [.. Parse.ToList(data.bannedGlobalKeys).Select(FormatKey)],
        Keys = [.. Parse.ToList(data.keys).Select(FormatKey)],
        BannedKeys = [.. Parse.ToList(data.bannedKeys).Select(FormatKey)],
        Events = events,
        // Distance can be set without events for any event.
        // However if event is set, there must be a distance (the default value).
        // Zero distance means no check at all.
        EventDistance = data.eventDistance ?? (events.Count > 0 ? 100f : 0f),
        LocationDistance = data.locationDistance ?? 0f,
        BannedLocationDistance = data.bannedLocationDistance ?? data.locationDistance ?? 0f,
        Locations = locations,
        BannedLocations = bannedLocations,
        PlayerEvents = playerEvents,
        BannedPlayerEvents = bannedPlayerEvents,
        Groups = groups,
        BannedGroups = bannedGroups,
        PokeLimit = data.pokeLimit,
        PokeParameter = data.pokeParameter,
        Pokes = allPokes?.Item1,
        WeightedPokes = allPokes?.Item2,
        Terrains = terrains,
        LegacyPokes = legacyPokes,
        PokeDelay = data.pokeDelay,
        ObjectsLimit = objectsLimit,
        Objects = objects,
        BannedObjects = bannedObjects,
        BannedObjectsLimit = bannedObjectsLimit,
        Filters = filters,
        TriggerRules = triggerRules ?? false,
        ObjectRpcs = allObjectRpcs?.Item1,
        WeightedObjectRpcs = allObjectRpcs?.Item2,
        ClientRpcs = allClientRpcs?.Item1,
        WeightedClientRpcs = allClientRpcs?.Item2,
        MinPaint = minPaint,
        MaxPaint = maxPaint,
        AddItems = addItems,
        RemoveItems = removeItems,
        Cancel = data.cancel == null ? null : DataValue.Bool(data.cancel),
        OwnerServer = Helper.IsServerOwner(data.owner),
        Owner = data.owner == null || Helper.IsServerOwner(data.owner) ? null : DataValue.Long(data.owner),
        Attach = data.attach == null ? null : DataValue.ZdoId(data.attach),
        Connect = data.connect == null ? null : DataValue.ZdoId(data.connect),
        MinTerrainHeight = minTerrainHeight,
        MaxTerrainHeight = maxTerrainHeight,
        Execs = allExecs?.Item1,
        WeightedExecs = allExecs?.Item2,
        Admin = data.admin == null ? null : DataValue.Bool(data.admin),
        Condition = condition,
      };
    })];
  }
  private static ConditionClause? ParseCondition(RuleYaml data)
  {
    if (string.IsNullOrWhiteSpace(data.condition)) return null;
    var rawCondition = data.condition!;
    if (Conditions.TryParse(rawCondition, out var condition, out var error)) return condition;
    Log.Warning($"Invalid condition '{rawCondition}' for prefab '{data.prefab}': {error}");
    return Conditions.False(rawCondition);
  }
  private static string FormatKey(string key)
  {
    // Parameters are case sensitive so can't be lower cased.
    if (key.Contains("<")) return key;
    // Only key should be lower cased.
    var kvp = Parse.Kvp(key, ' ');
    if (kvp.Value == "") return kvp.Key.ToLowerInvariant();
    return kvp.Key.ToLowerInvariant() + " " + kvp.Value;
  }
  private static Tuple<Spawn[]?, Spawn[]?>? ParseSpawns(SpawnEntries? entries, string[]? lines, float? delay, bool? triggerRules)
  {
    var all = entries?.Data ?? lines?.Select(SpawnYaml.FromLine).ToArray();
    return all == null ? null : ParseSpawns(all, delay, triggerRules);
  }

  private static Tuple<Spawn[]?, Spawn[]?> ParseSpawns(SpawnYaml[] spawns, float? delay, bool? triggerRules)
  {
    var allSpawns = spawns.Select(s => new Spawn(s, delay, triggerRules)).ToArray();
    var spawn = allSpawns.Where(s => s.Weight == null).ToArray();
    if (spawn.Length == 0)
      spawn = null;
    var weightedSpawns = allSpawns.Where(s => s.Weight != null).ToArray();
    if (weightedSpawns.Length == 0)
      weightedSpawns = null;
    return Tuple.Create(spawn, weightedSpawns);
  }

  private static Object[] ParseObjects(string[] objects) => ParseObjects([.. objects.Select(ObjectYaml.FromLine)]);
  private static Object[] ParseObjects(ObjectYaml[] objects) => [.. objects.Select(s => new Object(s))];
  private static Tuple<Poke[]?, Poke[]?> ParsePokes(PokeYaml[] objects)
  {
    if (objects.Length == 1)
    {
      var poke = new Poke(objects[0]) { Slot = 1 };
      return poke.Weight == null ? new([poke], null) : new(null, [poke]);
    }
    var allPokes = objects.Select((s, i) => new Poke(s) { Slot = i + 1 }).ToArray();
    var pokes = allPokes.Where(s => s.Weight == null).ToArray();
    if (pokes.Length == 0)
      pokes = null;
    var weightedPokes = allPokes.Where(s => s.Weight != null).ToArray();
    if (weightedPokes.Length == 0)
      weightedPokes = null;
    return Tuple.Create(pokes, weightedPokes);
  }
  private static Tuple<Exec[]?, Exec[]?> ParseExecs(ExecYaml[] objects)
  {
    var allExecs = objects.Select(s => new Exec(s)).ToArray();
    var execs = allExecs.Where(s => s.Weight == null).ToArray();
    if (execs.Length == 0)
      execs = null;
    var weightedExecs = allExecs.Where(s => s.Weight != null).ToArray();
    if (weightedExecs.Length == 0)
      weightedExecs = null;
    return Tuple.Create(execs, weightedExecs);
  }
  private static Tuple<ObjectRpcInfo[]?, ObjectRpcInfo[]?>? ParseObjectRpcs(RuleYaml data)
  {
    if (data.objectRpc == null || data.objectRpc.Length == 0) return null;
    var allRpcs = data.objectRpc.Select(s => new ObjectRpcInfo(s)).ToArray();
    var rpcs = allRpcs.Where(s => s.Weight == null).ToArray();
    if (rpcs.Length == 0)
      rpcs = null;
    var weightedRpcs = allRpcs.Where(s => s.Weight != null).ToArray();
    if (weightedRpcs.Length == 0)
      weightedRpcs = null;
    return Tuple.Create(rpcs, weightedRpcs);
  }
  private static Tuple<ClientRpcInfo[]?, ClientRpcInfo[]?>? ParseClientRpcs(RuleYaml data)
  {
    if (data.clientRpc == null || data.clientRpc.Length == 0) return null;
    var allRpcs = data.clientRpc.Select(s => new ClientRpcInfo(s)).ToArray();
    var rpcs = allRpcs.Where(s => s.Weight == null).ToArray();
    if (rpcs.Length == 0)
      rpcs = null;
    var weightedRpcs = allRpcs.Where(s => s.Weight != null).ToArray();
    if (weightedRpcs.Length == 0)
      weightedRpcs = null;
    return Tuple.Create(rpcs, weightedRpcs);
  }
  private static DataEntry? HandleItems(string items)
  {
    var split = Parse.Kvp(items);
    if (split.Value == "") return DataHelper.Get(items);
    DataEntry data = new()
    {
      Items = []
    };
    ItemYaml itemData = new()
    {
      prefab = split.Key,
      stack = split.Value
    };
    ItemValue item = new(itemData);
    data.Items.Add(item);
    return data;
  }
}

[HarmonyPatch(typeof(ZoneSystem), nameof(ZoneSystem.Start)), HarmonyPriority(Priority.VeryLow)]
[HarmonyAfter("expand_world_data")]
public class InitializeContent
{
  static void Postfix()
  {
    if (Helper.IsServer())
    {
      FileLoading.ReloadAll();
    }

  }
}
