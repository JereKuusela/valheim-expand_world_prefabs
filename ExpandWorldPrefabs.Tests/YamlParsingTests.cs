using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using NUnit.Framework;
using Service;

namespace ExpandWorldPrefabs.Tests;

public class YamlParsingTests
{
  [Test]
  public void MixedYamlParsingIsAtomic()
  {
    const string source = "- prefab: Player\n  type: create\n- name: valid_data\n  value: example\n- config: Custom\n  key: [unclosed\n";
    Assert.That(Yaml.ParseMixed("mixed.yaml", source, out var entries, out var error), Is.False);
    Assert.That(error, Is.Not.Empty);
    Assert.That(entries.ScriptEntries, Is.Empty);
    Assert.That(entries.DataEntries, Is.Empty);
    Assert.That(entries.ConfigEntries, Is.Empty);
  }

  [Test]
  public void FixedYamlCanBeParsedAfterMixedSyntaxError()
  {
    const string broken = "- prefab: Player\n  type: create\n- name: valid_data\n  value: example\n- config: Custom\n  key: [unclosed\n";
    const string fixedYaml = "- prefab: Player\n  type: create\n- name: valid_data\n  value: example\n";
    Assert.That(Yaml.ParseMixed("mixed.yaml", broken, out _, out _), Is.False);
    Assert.That(Yaml.ParseMixed("mixed.yaml", fixedYaml, out var repaired, out var error), Is.True, error);
    Assert.That(repaired.ScriptEntries, Has.Count.EqualTo(1));
    Assert.That(repaired.DataEntries, Has.Count.EqualTo(1));
  }

  [Test]
  public void FilterShorthandPreservesAliasesAndEmptyValues()
  {
    const string yaml = """
    - prefab: Player
      "fi\u006cter": &check stone
      bannedFilter:
      objects:
      - { prefab: Stone, filter: *check, bannedFilter: [one, two] }
      - { prefab: Boar, filter: '', bannedFilter: 'null' }
      objectRpc:
      - ?
        : value
    """;
    Assert.That(Yaml.ParseMixed("filters.yaml", yaml, out var entries, out var error), Is.True, error);
    var rule = entries.ScriptEntries.Single();
    var objects = rule.objects!.Data;
    Assert.That(rule.filters, Is.EqualTo(new[] { "stone" }));
    Assert.That(rule.bannedFilters, Is.Null);
    Assert.That(objects[0].filters, Is.EqualTo(rule.filters));
    Assert.That(objects[0].bannedFilters, Is.EqualTo(new[] { "one", "two" }));
    Assert.That(objects[1].filters, Is.EqualTo(new[] { "" }));
    Assert.That(objects[1].bannedFilters, Is.EqualTo(new[] { "null" }));
    Assert.That(rule.objectRpc![0]["null"], Is.EqualTo("value"));
  }

  [TestCase("- name: check\n  value: okay\n  unknownProperty: ignored\n")]
  [TestCase("- prefab: Player\n  filter: check\n  unknownProperty: ignored\n")]
  [NonParallelizable]
  public void UnknownYamlFieldStillReportsStrictParserError(string yaml)
  {
    var loggerField = typeof(Log).GetField("Logger", BindingFlags.Static | BindingFlags.NonPublic)!;
    var previousLogger = loggerField.GetValue(null);
    using var listener = new ErrorListener();
    using var source = new ManualLogSource("YAML fallback test");
    BepInEx.Logging.Logger.Listeners.Add(listener);
    BepInEx.Logging.Logger.Sources.Add(source);
    try
    {
      Log.Init(source);
      Assert.That(Yaml.ParseMixed("fallback-check.yaml", yaml, out _, out _, allowFallback: false), Is.False);
      Assert.That(listener.Errors, Is.Empty);
      Assert.That(Yaml.ParseMixed("fallback-check.yaml", yaml, out var entries, out var error), Is.True, error);
      Assert.That(entries.DataEntries.Count + entries.ScriptEntries.Count, Is.EqualTo(1));
      Assert.That(listener.Errors.Any(message => message.Contains("fallback-check.yaml")), Is.True,
        "A successful tolerant parse must still report the strict parser error.");
    }
    finally
    {
      BepInEx.Logging.Logger.Sources.Remove(source);
      BepInEx.Logging.Logger.Listeners.Remove(listener);
      loggerField.SetValue(null, previousLogger);
    }
  }

  private sealed class ErrorListener : ILogListener
  {
    public readonly List<string> Errors = [];
    public LogLevel LogLevelFilter => LogLevel.Error;
    public void LogEvent(object sender, LogEventArgs eventArgs)
    {
      if (eventArgs.Level == LogLevel.Error)
        Errors.Add(eventArgs.Data?.ToString() ?? "");
    }
    public void Dispose() { }
  }
}
