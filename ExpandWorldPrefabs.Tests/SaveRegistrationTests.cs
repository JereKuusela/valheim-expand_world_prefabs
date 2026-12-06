using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Data;
using NUnit.Framework;
using UnityEngine;

namespace ExpandWorldPrefabs.Tests;

public class SaveRegistrationTests
{
  private const int PortalPrefab = 123;
  private static ZDOMan Manager()
  {
    var man = (ZDOMan)FormatterServices.GetUninitializedObject(typeof(ZDOMan));
    var fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    typeof(ZDOMan).GetField(nameof(ZDOMan.m_dirtyChunks), fields)!
      .SetValue(man, new HashSet<ZoneSystem.ChunkIndex>[] { [], [] });
    typeof(ZDOMan).GetField(nameof(ZDOMan.m_dirtyPortalObjects), fields)!
      .SetValue(man, new bool[2]);
    return man;
  }

  private static ZDO Object(bool persistent, bool portal)
  {
    var zdo = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
    zdo.Persistent = persistent;
    zdo.m_prefab = portal ? PortalPrefab : PortalPrefab + 1;
    return zdo;
  }

  [TestCase(true, false, false, 4, false)]
  [TestCase(false, false, false, 0, false)]
  [TestCase(true, true, false, 0, true)]
  [TestCase(false, true, false, 0, true)]
  [TestCase(true, false, true, 0, false)]
  [TestCase(true, true, true, 0, true)]
  [TestCase(false, true, true, 0, true)]
  public void Register_UsesCorrectSaveCategory(bool persistent, bool portal, bool onlyPortals,
    int chunks, bool portals)
  {
    var man = Manager();
    var zdo = Object(persistent, portal);
    SaveRegistration.Mark(man, zdo, [PortalPrefab], onlyPortals);

    Assert.That(man.m_dirtyChunks[0], Has.Count.EqualTo(chunks));
    Assert.That(man.m_dirtyPortalObjects[0], Is.EqualTo(portals));
    Assert.That(man.m_dirtyChunks[1], Is.Empty);
    Assert.That(man.m_dirtyPortalObjects[1], Is.False);
  }

  [TestCase(true)]
  [TestCase(false)]
  public void MissingPortalList_ConservativelyRegistersBothCategories(bool persistent)
  {
    var man = Manager();
    SaveRegistration.Mark(man, Object(persistent, true), null);

    Assert.That(man.m_dirtyChunks[0], Has.Count.EqualTo(persistent ? 4 : 0));
    Assert.That(man.m_dirtyPortalObjects[0], Is.True);
  }

  [TestCase(true)]
  [TestCase(false)]
  public void RegistrationDuringSave_SurvivesNativeSaveCompletion(bool success)
  {
    var man = Manager();
    var zdo = Object(true, false);
    var oldZdo = Object(true, false);
    oldZdo.m_position = new Vector3(1024, 0, 1024);
    var oldChunk = ZoneSystem.GetZonesChunk(oldZdo.GetSectorIndex());
    var newChunk = ZoneSystem.GetZonesChunk(zdo.GetSectorIndex());
    SaveRegistration.Mark(man, oldZdo, [PortalPrefab]);
    man.BeginSave();
    SaveRegistration.Mark(man, zdo, [PortalPrefab]);
    SaveRegistration.Mark(man, Object(false, true), [PortalPrefab]);
    Assert.That(man.m_dirtyChunks[0], Does.Contain(oldChunk).And.Not.Contain(newChunk));
    Assert.That(man.m_dirtyPortalObjects[0], Is.False);
    Assert.That(man.m_dirtyChunks[1], Has.Count.EqualTo(4));
    Assert.That(man.m_dirtyChunks[1], Does.Contain(newChunk).And.Not.Contain(oldChunk));
    Assert.That(man.m_dirtyPortalObjects[1], Is.True);

    man.EndSave(success);
    man.UpdateSaveState();
    Assert.That(man.m_dirtyChunks[0], Does.Contain(newChunk));
    Assert.That(man.m_dirtyChunks[0].Contains(oldChunk), Is.EqualTo(!success));
    Assert.That(man.m_dirtyPortalObjects[0], Is.True);
    Assert.That(man.m_dirtyChunks[1], Is.Empty);
    Assert.That(man.m_dirtyPortalObjects[1], Is.False);
  }

  [Test]
  public void RegistrationBeforeAndAfterPersistenceChange_KeepsOldAndNewChunks()
  {
    var man = Manager();
    var zdo = Object(true, false);
    var oldChunk = ZoneSystem.GetZonesChunk(zdo.GetSectorIndex());
    SaveRegistration.Mark(man, zdo, [PortalPrefab]);
    zdo.Persistent = false;
    zdo.m_position = new Vector3(1024, 0, 1024);
    var newChunk = ZoneSystem.GetZonesChunk(zdo.GetSectorIndex());
    Assert.That(newChunk, Is.Not.EqualTo(oldChunk));

    SaveRegistration.Mark(man, zdo, [PortalPrefab]);
    Assert.That(man.m_dirtyChunks[0], Does.Contain(oldChunk).And.Not.Contain(newChunk));
    zdo.Persistent = true;
    SaveRegistration.Mark(man, zdo, [PortalPrefab]);
    Assert.That(man.m_dirtyChunks[0], Does.Contain(oldChunk).And.Contain(newChunk));
  }
}
