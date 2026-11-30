using System;
using System.Collections.Generic;
using System.Linq;
using Data;

namespace Service;

// Stores the successfully parsed YAML for each file and rebuilds EWP data from it.
// Invalid YAML must never replace a previously valid entry during automatic reload.
public sealed class YamlFileCache
{
  private readonly Dictionary<string, Yaml.MixedFileEntries> files = new(StringComparer.OrdinalIgnoreCase);

  private Dictionary<int, List<string>>? appliedGroups;

  public void Clear()
  {
    files.Clear();
    appliedGroups = null;
  }
  public void Store(string path, Yaml.MixedFileEntries entries) => files[path] = entries;
  public bool Remove(string path) => files.Remove(path);
  public bool Contains(string path) => files.ContainsKey(path);

  // A data-only reload can also invalidate rules and config declarations.
  public void Apply(List<string> dataFiles, List<string>? prefabFiles)
  {
    DataLoading.LoadFromFiles(dataFiles, Project(dataFiles, entries => entries.DataEntries));
    if (prefabFiles == null && appliedGroups != null && !GroupsChanged(appliedGroups)) return;
    prefabFiles ??= dataFiles.Where(FileLoading.IsPrefabPath).Reverse().ToList();
    // Leave the snapshot unset if either loader throws.
    appliedGroups = null;
    ExpandWorld.Prefab.ConfigManager.LoadFromFiles(prefabFiles, Project(prefabFiles, entries => entries.ConfigEntries));
    ExpandWorld.Prefab.Loading.LoadFromFiles(prefabFiles, Project(prefabFiles, entries => entries.ScriptEntries));
    appliedGroups = ValueGroups.Snapshot();
  }

  private static bool GroupsChanged(Dictionary<int, List<string>> previous) =>
    previous.Count != ValueGroups.Count || previous.Any(pair =>
      !ValueGroups.TryGet(pair.Key, out var values) || !pair.Value.SequenceEqual(values));

  private Dictionary<string, List<T>> Project<T>(List<string> paths, Func<Yaml.MixedFileEntries, List<T>> select) =>
    paths.Where(files.ContainsKey).ToDictionary(path => path, path => select(files[path]), StringComparer.OrdinalIgnoreCase);
}
