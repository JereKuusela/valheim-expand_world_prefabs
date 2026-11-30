using System.Runtime.Serialization;
using Data;
using NUnit.Framework;
using UnityEngine;

namespace ExpandWorldPrefabs.Tests;

public class TransformInjectionTests
{
  private static Functions CreateFunctions() =>
    (Functions)FormatterServices.GetUninitializedObject(typeof(Functions));

  [TestCase(null, null, null, false)]
  [TestCase("1,2,3", null, null, true)]
  [TestCase("4,5,6", null, null, true)]
  [TestCase(null, null, "ewp_transform_test", false)]
  [TestCase("4,5,6", null, "ewp_transform_test", true)]
  [TestCase("<none>", "<none>", null, false)]
  [TestCase("<none>", "<none>", "ewp_transform_test", false)]
  [TestCase(null, null, "transform_test", true)]
  [TestCase("4,5,6", null, "transform_test", true)]
  public void LoadForInjection_DistinguishesRequests(string? position, string? rotation, string? key, bool synced)
  {
    ZdoEntry entry = new(0, new Vector3(1, 3, 2), new Vector3(10, 20, 30), 0);
    DataEntry data = new(new DataYaml
    {
      position = position,
      rotation = rotation,
      ints = key == null ? null : [$"{key}, 7"],
    });

    Assert.That(entry.LoadForInjection(data, CreateFunctions(), null), Is.EqualTo(synced));
    Vector3? expectedPosition = position == "1,2,3" ? new Vector3(1, 3, 2) :
      position == "4,5,6" ? new Vector3(4, 6, 5) : null;
    Assert.That(entry.Position, Is.EqualTo(expectedPosition));
    Assert.That(entry.Rotation, Is.Null);
    if (key == "ewp_transform_test")
    {
      Assert.That(entry.ServerInts![ZdoHelper.Hash(key)], Is.EqualTo(7));
      Assert.That(entry.Ints, Is.Null);
    }
    else if (key != null)
      Assert.That(entry.Ints![ZdoHelper.Hash(key)], Is.EqualTo(7));
  }

  [Test]
  public void RegularLoad_PreservesSpawnTransform()
  {
    Vector3 position = new(1, 3, 2);
    Vector3 rotation = new(10, 20, 30);
    ZdoEntry entry = new(0, position, rotation, 0);

    entry.Load(new DataEntry(), CreateFunctions(), null);

    Assert.That(entry.Position, Is.EqualTo(position));
    Assert.That(entry.Rotation, Is.EqualTo(rotation));
  }
}
