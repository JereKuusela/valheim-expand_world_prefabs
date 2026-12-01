using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using Data;
using ExpandWorld.Prefab;
using NUnit.Framework;
using Service;

namespace ExpandWorldPrefabs.Tests;

[NonParallelizable]
public class ValueGroupReloadTests
{
  private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
  private const string Group = "ReloadTestGroup";
  private const string Nested = "ReloadTestNested";
  private const string Default = "ReloadTestDefault";

  [TestCase("Wolf", "Wolf,Boar", true, false)]
  [TestCase("Wolf", "Boar", true, false)]
  [TestCase("Wolf,Boar", "Wolf", true, false)]
  [TestCase("Wolf", null, true, false)]
  [TestCase(null, "Wolf", true, false)]
  [TestCase("Wolf", "Wolf", false, false)]
  [TestCase("Wolf,Boar", "Boar,Wolf", true, false)]
  [TestCase("Wolf", "Wolf", true, true)]
  public void ReloadComparesResolvedGroupsAndRegistrations(string? before, string? after, bool refresh, bool prefabChanged)
  {
    var groups = (Dictionary<int, List<string>>)typeof(ValueGroups).GetField("Groups", StaticPrivate)!.GetValue(null)!;
    var defaults = (Dictionary<int, List<string>>)typeof(ValueGroups).GetField("DefaultGroups", StaticPrivate)!.GetValue(null)!;
    var fileEntries = (Dictionary<string, List<DataYaml>>)typeof(DataLoading).GetField("FileEntries", StaticPrivate)!.GetValue(null)!;
    var savedGroups = ValueGroups.Snapshot();
    var savedDefaults = new Dictionary<int, List<string>>(defaults);
    var savedEntries = new Dictionary<string, List<DataYaml>>(fileEntries);
    var savedData = DataLoading.Data;
    var logger = typeof(Log).GetField("Logger", StaticPrivate)!;
    var savedLogger = logger.GetValue(null);
    var savedConfig = Config.Main;
    using var paths = new TestPathScope();
    var cache = new YamlFileCache();
    var dataFile = Path.Combine(FileLoading.BaseDirectory, "expand_data_reload_test.yaml");
    var prefabFile = Path.Combine(FileLoading.BaseDirectory, "expand_prefabs_reload_test.yaml");
    var applied = typeof(YamlFileCache).GetField("appliedGroups", BindingFlags.Instance | BindingFlags.NonPublic)!;
    cache.Store(prefabFile, new Yaml.MixedFileEntries { ScriptEntries = [new RuleYaml { prefab = Group, type = "create" }] });
    try
    {
      Log.Init(new ManualLogSource("ValueGroupReloadTests"));
      DataLoading.Data = [];
      Config.Main = null;
      // Default groups are normally populated by the Unity scene.
      defaults[ValueGroups.Hash(Default)] = ["Wolf"];
      Load(cache, dataFile, prefabFile, before, "first", true);
      var previous = applied.GetValue(cache);
      Assert.That(previous, Is.Not.Null);
      var initial = Register(Group);
      Assert.That(initial, Is.EquivalentTo(Hashes(before)));

      Load(cache, dataFile, prefabFile, after, "second", prefabChanged);
      // The managed host skips native registration, but Apply must still reach the rebuild branch.
      Assert.That(ReferenceEquals(applied.GetValue(cache), previous), Is.EqualTo(!refresh));
      Assert.That(Register(Group), Is.EquivalentTo(Hashes(after)));
      if (after != null)
      {
        Assert.That(ValueGroups.TryGet(Nested, out var values), Is.True);
        Assert.That(values, Is.EqualTo(after.Split(',')));
        Assert.That(Register(Nested), Is.EquivalentTo(Hashes(after)));
      }
    }
    finally
    {
      groups.Clear();
      foreach (var pair in savedGroups) groups.Add(pair.Key, pair.Value);
      defaults.Clear();
      foreach (var pair in savedDefaults) defaults.Add(pair.Key, pair.Value);
      fileEntries.Clear();
      foreach (var pair in savedEntries) fileEntries.Add(pair.Key, pair.Value);
      DataLoading.Data = savedData;
      Config.Main = savedConfig;
      PrefabHelper.ClearCache();
      logger.SetValue(null, savedLogger);
    }
  }

  private static void Load(YamlFileCache cache, string dataFile, string prefabFile, string? members, string dataName, bool prefabChanged)
  {
    List<DataYaml> entries = [new() { valueGroup = Nested, values = ["<" + Group + ">"] }, new() { name = dataName }];
    if (members != null)
      entries.Add(new DataYaml { valueGroup = Group, values = members.Split(',') });
    cache.Store(dataFile, new Yaml.MixedFileEntries { DataEntries = entries });
    cache.Apply([dataFile, prefabFile], prefabChanged ? [prefabFile] : null);
    // The test host has no ZNetScene; supply only the prefab names used by this fixture.
    typeof(PrefabHelper).GetField("PrefabCache", StaticPrivate)!.SetValue(null, new Dictionary<string, int>
    {
      ["Wolf"] = "Wolf".GetStableHashCode(),
      ["Boar"] = "Boar".GetStableHashCode()
    });
  }

  private static int[] Register(string group)
  {
    var info = new PrefabInfo();
    info.Add(new Rule { Prefabs = group });
    return [.. info.Separate.Keys];
  }

  private static IEnumerable<int> Hashes(string? members) =>
    (members?.Split(',') ?? []).Select(member => member.GetStableHashCode());
}
