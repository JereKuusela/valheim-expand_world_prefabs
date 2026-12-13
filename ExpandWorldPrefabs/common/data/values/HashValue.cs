// Shared code: keep identical in EWD, EWP and WEC (common/). Sync changes to all three.
using System.Linq;
using Common;

namespace Data;

public class HashValue(string[] values) : DynamicValue(values), IHashValue
{
  private readonly int[]? LiteralHashes = values.Length > 1 &&
    values.All(v => !string.IsNullOrEmpty(v) && v.IndexOf('<') < 0 && !Wildcard.IsPattern(v))
      ? values.Select(v => v.GetStableHashCode()).ToArray()
      : null;

  public int? Get(Functions f)
  {
    var value = GetValue(f);
    if (value == null || value == "") return null;
    return value.GetStableHashCode();
  }
  public bool? Match(Functions f, int value)
  {
    if (LiteralHashes != null) return System.Array.IndexOf(LiteralHashes, value) >= 0;
    var values = GetAllValues(f);
    if (values.Count == 0) return null;
    foreach (var v in values)
      if (Wildcard.IsPattern(v) ? PrefabHelper.GetPrefabs(v, "").Contains(value) : v.GetStableHashCode() == value)
        return true;
    return false;
  }
}
public class ConstantHashValue(string value) : IHashValue
{
  private readonly int Value = value.GetStableHashCode();
  private readonly string? Pattern = Wildcard.IsPattern(value) ? value : null;

  public int? Get(Functions f) => Value;
  public bool? Match(Functions f, int value) => Pattern == null ? Value == value : PrefabHelper.GetPrefabs(Pattern, "").Contains(value);
}
public interface IHashValue
{
  int? Get(Functions f);
  bool? Match(Functions f, int value);
}
