using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandWorld.Prefab;
using PrefabObject = ExpandWorld.Prefab.Object;

namespace Data;

// EWP only: player information and counting of nearby objects.
public partial class ObjectFunctions
{
  private (Dictionary<int, Dictionary<string, int>> Counts, Dictionary<string, int> Totals)? objectCounts;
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
    if (objects == null) return value == null ? "0" : defaultValue;
    if (objectCounts == null)
    {
      var counts = ObjectsFiltering.GetCounts(objects, zdo, this, out var totals);
      objectCounts = (counts, totals);
    }
    var snapshot = objectCounts.Value;
    return value == null ? snapshot.Totals.Values.Sum().ToString(CultureInfo.InvariantCulture) : GetCount(snapshot.Counts, snapshot.Totals, value, defaultValue);
  }
}
