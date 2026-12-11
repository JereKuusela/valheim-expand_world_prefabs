using System;
using System.Runtime.Serialization;
using Data;
using NUnit.Framework;
using Service;

namespace ExpandWorldPrefabs.Tests;

[NonParallelizable]
public class ConditionFunctionTests
{
  private Func<string, string?>? executeCode;
  private Func<string, string, string?>? executeCodeWithValue;

  [SetUp]
  public void SetUp()
  {
    executeCode = Functions.ExecuteCode;
    executeCodeWithValue = Functions.ExecuteCodeWithValue;
    Functions.ExecuteCode = _ => null;
    Functions.ExecuteCodeWithValue = (_, _) => null;
    ValueGroups.Clear();
  }

  [TearDown]
  public void TearDown()
  {
    ValueGroups.Clear();
    Functions.ExecuteCode = executeCode!;
    Functions.ExecuteCodeWithValue = executeCodeWithValue!;
  }

  private static Functions CreateFunctions() => (Functions)FormatterServices.GetUninitializedObject(typeof(Functions));

  private static void Group(string name, params string[] values) => ValueGroups.Add(new DataYaml { valueGroup = name, values = values });

  private static bool Evaluate(string condition)
  {
    Assert.That(Conditions.TryParse(condition, out var clause, out var error), Is.True, error);
    return clause!.Evaluate(CreateFunctions());
  }

  [TestCase("<min_3_5> = 3", true)]
  [TestCase("<min_3_5> < 3", false)]
  [TestCase("<testmin> = 3", true)]
  [TestCase("<testliteral> = 3", true)]
  [TestCase("<testnested> = 3", true)]
  [TestCase("<calci_<testnested>+1> = 4", true)]
  public void Evaluate_FunctionAliases(string condition, bool expected)
  {
    ValueGroups.Add(new DataYaml { value = "testmin, <min_3_5>" });
    ValueGroups.Add(new DataYaml { value = "testliteral, 3" });
    Group("testnested", "<testmin>");
    ValueGroups.Resolve();
    Assert.That(Evaluate(condition), Is.EqualTo(expected));
  }

  [Test]
  public void Evaluate_MixedGroupsExpandAllMembers()
  {
    Group("testinner", "3", "<calci_3+4>");
    Group("testouter", "2", "<testinner>", "<calci_4+5>");
    Assert.That(CreateFunctions().Replace("<testouter>", false, true), Is.EqualTo("2,3,7,9"));
    Assert.That(Evaluate("2 IN <testouter> AND 3 IN <testouter> AND 7 IN <testouter> AND 9 IN <testouter>"), Is.True);
    Assert.That(Evaluate("8 NOT IN <testouter>"), Is.True);
    ValueGroups.Resolve();
    Assert.That(Evaluate("7 IN <testouter>"), Is.True);
  }

  [Test]
  public void Evaluate_FunctionAndGroupPriorityIsPreserved()
  {
    Group("calci_3+4", "99");
    Group("testcollision", "<calci_3+4>");
    Assert.That(Evaluate("<calci_3+4> = 7"), Is.True);
    Assert.That(Evaluate("<testcollision> = 99"), Is.True);
  }

  [Test]
  public void Evaluate_GroupChosenByDataCanOnlyRunReadOnlyFunctions()
  {
    const string key = "chatprobetestgroup";
    var calls = 0;
    Functions.ExecuteCode = function => function == "chatprobeobserve" ? (++calls).ToString() : null;
    Group("chatprobegroup", "<add_2_4>", "<chatprobeobserve>");
    DataStorage.SetValue(key, "chatprobegroup");
    try
    {
      var functions = CreateFunctions();
      Assert.That(functions.Replace("<<load_chatprobetestgroup>>", false, true), Is.EqualTo("6"));
      Assert.That(calls, Is.Zero);
      Assert.That(functions.Replace("<chatprobegroup>", false, true), Is.EqualTo("6,1"));
    }
    finally
    {
      DataStorage.SetValue(key, "");
    }
  }

  [Test]
  public void Evaluate_UnknownGroupReferencesDoNotBecomeMembers()
  {
    Group("testunknown", "<testmissing>");
    Group("testmixed", "7", "<testmissing>", "<missing_<calci_3+4>>");
    Assert.That(Evaluate("<testmissing> > 0"), Is.False);
    Assert.That(Evaluate("<testunknown> > 0"), Is.False);
    Assert.That(CreateFunctions().Replace("<testunknown>", false, true), Is.EqualTo("<testunknown>"));
    Assert.That(CreateFunctions().Replace("<testmixed>", false, true), Is.EqualTo("7"));
    Assert.That(Evaluate("missing NOT IN <testmixed> AND 7 IN <testmixed>"), Is.True);
  }

  [Test]
  public void Evaluate_FunctionResultsAndEmbeddedReferencesArePreserved()
  {
    Functions.ExecuteCode = key => key == "testtext" ? "<testmissing>" : null;
    Group("testtextgroup", "<testtext>", "prefix<testmissing>", "<calci_3+4>,<calci_4+5>");
    Assert.That(CreateFunctions().Replace("<testtextgroup>", false, true), Is.EqualTo("<testmissing>,prefix<testmissing>,7,9"));
    Assert.That(Evaluate("7 IN <testtextgroup> AND 9 IN <testtextgroup>"), Is.True);
  }

  [Test]
  public void Evaluate_GroupCyclesDoNotLoseOtherMembers()
  {
    // Exercise runtime expansion without the separate load-time group flattener.
    Group("testself", "<testself>", "3");
    Group("testfirst", "<testsecond>");
    Group("testsecond", "<testfirst>", "<calci_3+4>");
    Group("testemptycycle", "<testemptycycle>");
    Assert.That(Evaluate("3 IN <testself> AND 7 IN <testfirst>"), Is.True);
    Assert.That(Evaluate("<testemptycycle> > 0"), Is.False);
  }

  [Test]
  public void Evaluate_DynamicMembersAreEvaluatedOncePerOccurrence()
  {
    var calls = 0;
    Functions.ExecuteCode = key => key == "testcounter" ? (++calls).ToString() : null;
    Group("testcountergroup", "<testcounter>", "<testcounter>");
    Assert.That(Evaluate("<testcountergroup> = 1,2"), Is.True);
    Assert.That(calls, Is.EqualTo(2));
    Assert.That(Evaluate("<testcountergroup> = 3,4"), Is.True);
    Assert.That(calls, Is.EqualTo(4));
  }

  [Test]
  public void Evaluate_FunctionReturningReferencesResolvesEachOccurrence()
  {
    var calls = 0;
    Functions.ExecuteCode = key => key switch
    {
      "testgenerator" => "<testcounter>,<testcounter>",
      "testcounter" => (++calls).ToString(),
      _ => null,
    };
    Group("testgeneratoralias", "<testgenerator>");
    Assert.That(Evaluate("<testgeneratoralias> = 1,2"), Is.True);
    Assert.That(calls, Is.EqualTo(2));
  }

  [Test]
  public void Evaluate_AliasFunctionCyclesAreBounded()
  {
    var calls = 0;
    Functions.ExecuteCode = key =>
    {
      if (key != "testselfcall" && key != "testfirstcall" && key != "testsecondcall") return null;
      if (++calls > 256) throw new AssertionException("Reference budget was not enforced.");
      return key switch
      {
        "testselfcall" => "<testselfcall>",
        "testfirstcall" => "<testsecondcall>",
        _ => "<testfirstcall>",
      };
    };
    Group("testselfalias", "<testselfcall>");
    Group("testfirstalias", "<testfirstcall>");
    var f = CreateFunctions();
    Assert.That(f.Replace("<testselfalias>", false, true), Is.EqualTo("<testselfalias>"));
    Assert.That(calls, Is.EqualTo(1));
    calls = 0;
    var error = Assert.Throws<InvalidOperationException>(() => f.Replace("<testfirstalias>", false, true));
    Assert.That(error!.Message, Is.EqualTo("Too many function references in a condition value group."));
    Assert.That(calls, Is.EqualTo(256));
    calls = 0;
    Assert.That(Evaluate("<testfirstalias> > 0"), Is.False);
    Assert.That(calls, Is.EqualTo(256));
  }

  [TestCase("<teststep> = xy")]
  [TestCase("<testinline> = xxy,7")]
  [TestCase("<teststepalias> = xy")]
  public void Evaluate_ExistingFunctionCanReturnAnotherOccurrence(string condition)
  {
    var calls = 0;
    Functions.ExecuteCode = key => key == "teststep" ? (++calls == 1 ? "x<teststep>" : "y") : null;
    Group("testinline", "x<teststep>", "<calci_3+4>", "<testmissing>");
    Group("teststepalias", "<teststep>");
    Assert.That(Evaluate(condition), Is.True);
    Assert.That(calls, Is.EqualTo(2));
  }

  [Test]
  public void Evaluate_ReferenceBudgetAllowsLongAndWideGroups()
  {
    var calls = 0;
    Functions.ExecuteCode = key => key == "testrepeat" ? (++calls < 200 ? "x<testrepeat>" : "y") : null;
    Group("testrepeatalias", "<testrepeat>");
    Assert.That(CreateFunctions().Replace("<testrepeatalias>", false, true), Is.EqualTo(new string('x', 199) + "y"));
    Assert.That(calls, Is.EqualTo(200));

    calls = 0;
    Functions.ExecuteCode = key => key == "testcounter" ? (++calls).ToString() : null;
    var members = new string[300];
    Array.Fill(members, "<testcounter>");
    Group("testwide", members);
    var result = CreateFunctions().Replace("<testwide>", false, true);
    Assert.That(result.Split(','), Has.Length.EqualTo(300));
    Assert.That(result, Does.StartWith("1,2,").And.EndWith(",299,300"));
    Assert.That(calls, Is.EqualTo(300));
  }

  [Test]
  public void Evaluate_GrowingFunctionGroupCycleStops()
  {
    var calls = 0;
    Functions.ExecuteCode = key =>
    {
      if (key != "testcyclecall") return null;
      if (++calls > 256) throw new AssertionException("Reference budget was not enforced.");
      return "7,<testcyclegroup>";
    };
    Group("testcyclegroup", "<testcyclecall>");
    var error = Assert.Throws<InvalidOperationException>(() => CreateFunctions().Replace("<testcyclegroup>", false, true));
    Assert.That(error!.Message, Is.EqualTo("Too many function references in a condition value group."));
    Assert.That(calls, Is.GreaterThan(0).And.LessThanOrEqualTo(256));
    calls = 0;
    Assert.That(Evaluate("7 IN <testcyclegroup>"), Is.False);
    Assert.That(calls, Is.GreaterThan(0).And.LessThanOrEqualTo(256));
  }

  [Test]
  public void DataValue_PreexpandedGroupsUseNormalFunctionResolution()
  {
    Group("testdatavalues", "2", "<calci_3+4>");
    var f = CreateFunctions();
    Assert.That(f.Replace("<calci_3+4>"), Is.EqualTo("7"));
    var value = DataValue.Int("<testdatavalues>");
    Assert.That(value.Match(f, 2), Is.True);
    Assert.That(value.Match(f, 7), Is.True);
    Assert.That(value.Match(f, 8), Is.False);
  }
}
