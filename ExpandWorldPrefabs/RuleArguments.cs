using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Common;

namespace ExpandWorld.Prefab;

internal sealed class RuleArguments(List<Rule> rules)
{
  private const int MinimumRules = 32;
  private static readonly char[] PatternChars = ['*', ',', ';'];
  private static readonly ConditionalWeakTable<List<Rule>, RuleArguments> Cache = new();
  private readonly int Count = rules.Count;
  private readonly ILookup<string, int> ByName = Enumerable.Range(0, rules.Count)
    .ToLookup(i => IndexKey(rules[i]), StringComparer.OrdinalIgnoreCase);

  private static string IndexKey(Rule rule)
  {
    var name = rule.Args.FirstOrDefault();
    return name is { Length: > 0 } && name.IndexOfAny(PatternChars) < 0 && !Parse.TryFloat(name, out _) ? name : "";
  }

  internal static IEnumerable<Rule> Candidates(List<Rule> rules, string[] args)
  {
    if (rules.Count < MinimumRules || rules[0].Type is not (ActionType.Poke or ActionType.State) ||
        args.Length == 0 || args[0] is not { Length: > 0 } name)
      return rules;
    var index = Cache.GetValue(rules, static list => new(list));
    if (index.Count != rules.Count) return rules;
    var exact = index.ByName[name];
    var patterns = index.ByName[""];
    var skipped = rules.Count - exact.Count() - patterns.Count();
    return skipped >= MinimumRules && skipped >= rules.Count / 2 ? Merge(rules, exact, patterns) : rules;
  }

  private static IEnumerable<Rule> Merge(List<Rule> rules, IEnumerable<int> exact, IEnumerable<int> patterns)
  {
    using var other = patterns.GetEnumerator();
    var more = other.MoveNext();
    foreach (var pos in exact)
    {
      for (; more && other.Current < pos; more = other.MoveNext())
        yield return rules[other.Current];
      yield return rules[pos];
    }
    for (; more; more = other.MoveNext())
      yield return rules[other.Current];
  }

  internal static bool Match(Rule rule, string[] args)
  {
    if (rule.Args.Length == 0) return true;
    if (rule.Args.Length > args.Length) return false;
    for (var i = 0; i < rule.Args.Length; ++i)
      if (!Helper.CheckWild(rule.Args[i], args[i])) return false;
    return true;
  }
}
