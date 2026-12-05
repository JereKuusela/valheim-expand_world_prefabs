using ExpandWorld.Prefab;
using NUnit.Framework;

namespace ExpandWorldPrefabs.Tests;

public class ChanceTests
{
  [TestCase(1f)]
  [TestCase(2f)]
  public void RepeatChance_GuaranteedKeepsAttemptOrder(float chance)
  {
    Assert.That(Helper.GenerateDelays(2f, 2, 3f, chance), Is.EqualTo(new[] { 8f, 5f, 2f }));
  }

  [Test]
  public void NoRepeats_PreservesSingleActionSentinel()
  {
    Assert.That(Helper.GenerateDelays(2f, 0, 3f, 1f), Is.Null);
  }
}
