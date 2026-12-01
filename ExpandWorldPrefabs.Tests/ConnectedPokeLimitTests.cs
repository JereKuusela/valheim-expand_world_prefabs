using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Data;
using ExpandWorld.Prefab;
using NUnit.Framework;
using UnityEngine;
using Object = ExpandWorld.Prefab.Object;

namespace ExpandWorldPrefabs.Tests;

public class ConnectedPokeLimitTests
{
  private static readonly FieldInfo IdField = typeof(ZDO).GetField("m_uid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

  private static ZDO NewZdo(uint id, float x)
  {
#pragma warning disable SYSLIB0050
    var zdo = (ZDO)FormatterServices.GetUninitializedObject(typeof(ZDO));
#pragma warning restore SYSLIB0050
    IdField.SetValue(zdo, new ZDOID(-7301002L, id));
    zdo.m_position = new Vector3(x, 0, 0);
    return zdo;
  }

  [Test]
  public void ConnectedTargetsAreFilteredBeforeLimit()
  {
#pragma warning disable SYSLIB0050
    var f = (Functions)FormatterServices.GetUninitializedObject(typeof(Functions));
#pragma warning restore SYSLIB0050
    var filter = new Object(new ObjectYaml { maxDistance = "10" });
    filter.Roll(f, Vector3.zero, Quaternion.identity);
    var near = NewZdo(1, 1);
    var connectedNear = NewZdo(2, 5);
    var connectedFar = NewZdo(3, 8);
    var outside = NewZdo(4, 20);
    var self = NewZdo(5, 0);
    ZDO[] candidates = [near, connectedFar, outside, connectedNear, self];
    HashSet<ZDOID> connections = [connectedNear.m_uid, connectedFar.m_uid, outside.m_uid, self.m_uid];

    ZDOID[] Select(int limit, HashSet<ZDOID>? connected, bool random = false)
      => ObjectsFiltering.GetObjects(limit, candidates, filter, f, self.m_uid, random, connected);

    Assert.That(Select(1, connections), Is.EqualTo(new[] { connectedNear.m_uid }));
    Assert.That(Select(2, connections), Is.EqualTo(new[] { connectedNear.m_uid, connectedFar.m_uid }));
    Assert.That(Select(0, connections), Is.EqualTo(new[] { connectedFar.m_uid, connectedNear.m_uid }));
    Assert.That(Select(0, connections, true), Is.EqualTo(new[] { connectedFar.m_uid, connectedNear.m_uid }));
    Assert.That(Select(1, []), Is.Empty);
    Assert.That(Select(1, null), Is.EqualTo(new[] { near.m_uid }));
  }
}
