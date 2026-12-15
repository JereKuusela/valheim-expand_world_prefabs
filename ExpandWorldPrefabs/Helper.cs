using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Data;
using Service;
using UnityEngine;
using Common;

namespace ExpandWorld.Prefab;

public class Helper
{

  internal static Heightmap.Biome ToBiomeFilter(string value, bool defaultAll, string[] allAltBiomes, out HashSet<string>? altBiomes)
  {
    altBiomes = null;
    if (value == "") return defaultAll ? (Heightmap.Biome)(-1) : 0;
    List<string> biomes = [];
    foreach (var name in Parse.Split(value))
    {
      if (Enum.TryParse<Heightmap.Biome>(name, true, out _))
      {
        biomes.Add(name);
        continue;
      }
      var alt = allAltBiomes.FirstOrDefault(ab => string.Equals(ab, name, StringComparison.OrdinalIgnoreCase));
      if (alt == null)
        biomes.Add(name);
      else
      {
        altBiomes ??= [];
        altBiomes.Add(alt);
      }
    }
    return ToBiomes(string.Join(",", biomes), defaultAll && altBiomes == null && value == "");
  }

  public static Heightmap.Biome ToBiomes(string biomeStr, bool defaultAll)
  {
    Heightmap.Biome result = 0;
    if (biomeStr == "")
    {
      return defaultAll ? (Heightmap.Biome)(-1) : 0;
    }
    else
    {
      var biomes = Parse.Split(biomeStr);
      foreach (var biome in biomes)
      {
        if (Enum.TryParse<Heightmap.Biome>(biome, true, out var number))
          result |= number;
        else
        {
          if (int.TryParse(biome, out var value)) result += value;
          else throw new InvalidOperationException($"Invalid biome {biome}.");
        }
      }
    }
    return result;
  }

  public static bool CheckWild(string wild, string str)
  {
    if (wild == "*")
      return true;
    // Could be optimized when data is parsed to see if it's array, wild or range.
    string[] split = wild.IndexOf(',') < 0 ? [] : Parse.Split(wild);
    if (split.Length > 1)
    {
      foreach (var s in split)
      {
        if (CheckWild(s, str))
          return true;
      }
      // No return to also compare the full value.
    }
    if (wild[0] == '*' && wild[wild.Length - 1] == '*')
      return str.ToLowerInvariant().Contains(wild.Substring(1, wild.Length - 2).ToLowerInvariant());
    if (wild[0] == '*')
      return str.EndsWith(wild.Substring(1), StringComparison.OrdinalIgnoreCase);
    if (wild[wild.Length - 1] == '*')
      return str.Length >= wild.Length - 1 && string.Compare(str, 0, wild, 0, wild.Length - 1, StringComparison.OrdinalIgnoreCase) == 0;
    var wildIndex = wild.IndexOf('*');
    if (wildIndex > 0 && wildIndex < wild.Length - 1)
    {
      var prefix = wild.Substring(0, wildIndex);
      var suffix = wild.Substring(wildIndex + 1);
      return str.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
             str.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
    }
    /*else if (Parse.TryLong(str, out var l))
    {
      var range = Parse.LongRange(wild);
      return range.Min <= l && l <= range.Max;
    }*/
    if (Parse.TryFloat(str, out var f))
    {
      if (Parse.TryFloat(wild, out var number)) return ApproxBetween(f, number, number);
      if (wild.Contains(";"))
      {
        var range = Parse.FloatRange(wild);
        return ApproxBetween(f, range.Min, range.Max);
      }
    }
    return str.Equals(wild, StringComparison.OrdinalIgnoreCase);
  }

  public static bool IsServer() => ZNet.instance && ZNet.instance.IsServer();
  // Note: Intended that is client when no Znet instance (so stuff isn't loaded in the main menu).
  public static bool IsClient() => !IsServer();

  public static bool IsZero(float a) => Mathf.Abs(a) < 0.001f;
  public static bool Approx(float a, float b) => FloatCompare.Approx(a, b);
  public static bool ApproxBetween(float a, float min, float max) => FloatCompare.ApproxBetween(a, min, max);

  // Hardcoded "owner: server" keyword, as opposed to a normal numeric owner value.
  public static bool IsServerOwner(string? owner) => owner != null && owner.Equals("server", StringComparison.OrdinalIgnoreCase);

  public static bool HasAnyGlobalKey(List<string> keys, Functions f)
  {
    foreach (var key in keys)
    {
      if (key.Contains("<"))
      {
        // Lower is required because functions can return upper case.
        if (ZoneSystem.instance.m_globalKeys.Contains(f.Replace(key).ToLowerInvariant())) return true;
      }
      else
      {
        if (ZoneSystem.instance.m_globalKeys.Contains(key)) return true;
      }
    }
    return false;
  }
  public static bool HasEveryGlobalKey(List<string> keys, Functions f)
  {
    foreach (var key in keys)
    {
      if (key.Contains("<"))
      {
        if (!ZoneSystem.instance.m_globalKeys.Contains(f.Replace(key).ToLowerInvariant())) return false;
      }
      else
      {
        if (!ZoneSystem.instance.m_globalKeys.Contains(key)) return false;
      }
    }
    return true;
  }


  public static string Format(float value) => Formatting.Format(value);
  public static string Format(double value) => Formatting.Format(value);
  public static string FormatPos(Vector3 value) => Formatting.FormatPos(value);
  public static string FormatRot(Vector3 value) => Formatting.FormatRot(value);
  public static string FormatPos2(Vector3 value) => $"{Format2(value.x)},{Format2(value.z)},{Format2(value.y)}";
  public static string FormatRot2(Vector3 value) => $"{Format2(value.y)},{Format2(value.x)},{Format2(value.z)}";
  public static string Format2(float value) => value.ToString("0.##", NumberFormatInfo.InvariantInfo);

  public static List<float>? GenerateDelays(float delay, int amount, float interval, float chance)
  {
    if (amount == 0) return null;
    List<float> delays = [];
    for (var i = 0; i < amount + 1; i++)
    {
      if (chance <= 0f || (chance < 1f && UnityEngine.Random.value > chance))
        continue;
      delays.Add(delay + interval * i);
    }
    // Reversing ensures that instant actions are executed last.
    // This ensures all actions are added before state is changed.
    delays.Reverse();
    return delays;
  }

  public static List<ZDO>? GetZDOsInSector(Vector3 pos)
  {
    var zone = ZoneSystem.GetZone(pos);
    return GetZDOsInSector(zone);
  }

  public static List<ZDO>? GetZDOsInSector(Vector2s zone)
  {
    var index = ZoneSystem.SectorToIndex(zone).Sector;
    return index >= ZDOMan.instance.m_objectsBySector.Length ? null : ZDOMan.instance.m_objectsBySector[index];
  }
}
