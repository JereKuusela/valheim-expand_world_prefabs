using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Data;
using ExpandWorld.Prefab;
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
  public void RegisterTransformChange_UsesNativeSaveCategory(
    [Values(false, true)] bool persistent,
    [Values("normal", "portal", "unknown")] string category,
    [Values(false, true)] bool positionChanged,
    [Values(false, true)] bool rotationChanged)
  {
    var man = (ZDOMan)FormatterServices.GetUninitializedObject(typeof(ZDOMan));
    const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    typeof(ZDOMan).GetField(nameof(ZDOMan.m_dirtyChunks), fields)!
      .SetValue(man, new HashSet<ZoneSystem.ChunkIndex>[] { [], [] });
    typeof(ZDOMan).GetField(nameof(ZDOMan.m_dirtyPortalObjects), fields)!
      .SetValue(man, new bool[2]);
    var zdo = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
    zdo.Persistent = persistent;
    zdo.m_prefab = 123;
    zdo.DataRevision = 100;
    var position = new Vector3(1, 2, 3);
    var rotation = new Vector3(0, 0, 0);
    zdo.m_position = positionChanged ? new Vector3(4, 2, 3) : position;
    zdo.m_rotation = rotationChanged ? new Vector3(0, 90, 0) : rotation;
    List<int>? portalHashes = category == "unknown" ? null : category == "portal" ? [123] : [];

    Manager.RegisterTransformChange(man, zdo, position, rotation, portalHashes);

    var changed = positionChanged || rotationChanged;
    Assert.That(man.m_dirtyChunks[0], Has.Count.EqualTo(changed && persistent && category != "portal" ? 4 : 0));
    Assert.That(man.m_dirtyPortalObjects[0], Is.EqualTo(changed && category != "normal"));
    Assert.That(man.m_dirtyChunks[1], Is.Empty);
    Assert.That(man.m_dirtyPortalObjects[1], Is.False);
    Assert.That(zdo.DataRevision, Is.EqualTo(100));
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
