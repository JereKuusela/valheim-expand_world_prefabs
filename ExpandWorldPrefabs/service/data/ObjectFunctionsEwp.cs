using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Common;
using ExpandWorld.Prefab;
using Service;
using PrefabObject = ExpandWorld.Prefab.Object;

namespace Data;

// EWP only: player information and counting of nearby objects.
public partial class ObjectFunctions
{
  private Dictionary<int, Dictionary<string, int>>? objectCounts;
  private Dictionary<string, int> objectTotals = [];
  private PrefabObject[]? objects;
  public void SetObjectCounts(PrefabObject[] value)
  {
    objectCounts = null;
    objects = value;
  }

  partial void GetHostFunction(string key, ref string? result) =>
    result = key switch
    {
      "pid" => PeerManager.GetPid(zdo),
      "cid" => PeerManager.GetCid(zdo)?.ToString() ?? "",
      "platform" => PeerManager.GetPlatform(zdo),
      "pname" => PeerManager.GetPName(zdo),
      "pchar" => PeerManager.GetPChar(zdo),
      "pvisible" => PeerManager.GetPVisible(zdo),
      "objectcount" => ResolveRuleObjectCount(null, ""),
      _ => null,
    };

  partial void GetHostValueFunction(string key, string value, string defaultValue, ref string? result) =>
    result = key switch
    {
      "pdata" => PeerManager.GetPlayerData(zdo, value),
      "objectcount" => ResolveRuleObjectCount(value, defaultValue),
      _ => null,
    };

  // Counts describe the original rule search, not a new search around each candidate.
  private string? ResolveRuleObjectCount(string? value, string defaultValue)
  {
    if (RuleContext != null)
      return (RuleContext as ObjectFunctions)?.ResolveRuleObjectCount(value, defaultValue);
    return value == null ? (objects == null ? "0" : GetObjectTotals().Values.Sum().ToString(CultureInfo.InvariantCulture)) : GetObjectCount(value, defaultValue);
  }

  private Dictionary<int, Dictionary<string, int>> GetObjectCounts() => objectCounts ??= objects == null ? [] : ObjectsFiltering.GetCounts(objects, zdo, this, out objectTotals);

  private Dictionary<string, int> GetObjectTotals()
  {
    GetObjectCounts();
    return objectTotals;
  }

  private string GetObjectCount(string value, string defaultValue) =>
    objects == null ? defaultValue : GetCount(GetObjectCounts(), objectTotals, value, defaultValue);
}
