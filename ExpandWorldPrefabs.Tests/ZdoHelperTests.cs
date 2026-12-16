using System.Globalization;
using Data;
using NUnit.Framework;

namespace ExpandWorldPrefabs.Tests;

public class ZdoHelperTests
{
  [Test]
  public void HashOnlyDoesNotRegisterName()
  {
    const string key = "ewp_hash_only_does_not_register_7fdfe062";
    var expected = key.GetStableHashCode();

    Assert.That(ZdoHelper.HashOnly(key), Is.EqualTo(expected));
    Assert.That(ZdoHelper.ReverseHash(expected), Is.EqualTo(expected.ToString(CultureInfo.InvariantCulture)));
    Assert.That(ZdoHelper.IsServerSideHash(expected), Is.False);
    Assert.That(ZdoHelper.Hash(key), Is.EqualTo(expected));
    Assert.That(ZdoHelper.ReverseHash(expected), Is.EqualTo(key));
    Assert.That(ZdoHelper.IsServerSideHash(expected), Is.True);
  }

  [Test]
  public void HashOnlyPreservesNumericKeys()
  {
    Assert.That(ZdoHelper.HashOnly("-735824"), Is.EqualTo(-735824));
  }

  [Test]
  public void NumberKeyKeepsKnownName()
  {
    var hash = ZdoHelper.Hash("number_key_test");
    ZdoHelper.Hash(hash.ToString(CultureInfo.InvariantCulture));

    Assert.That(ZdoHelper.ReverseHash(hash), Is.EqualTo("number_key_test"));
  }

  [Test]
  public void NumberKeyFirstKeepsLaterName()
  {
    var hash = "number_first_test".GetStableHashCode();
    var number = hash.ToString(CultureInfo.InvariantCulture);
    ZdoHelper.Hash(number);

    Assert.That(ZdoHelper.ReverseHash(hash), Is.EqualTo(number));
    ZdoHelper.Hash("number_first_test");
    Assert.That(ZdoHelper.ReverseHash(hash), Is.EqualTo("number_first_test"));
  }
}
