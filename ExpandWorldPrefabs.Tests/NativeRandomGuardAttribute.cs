using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

[assembly: ExpandWorldPrefabs.Tests.NativeRandomGuard]

namespace ExpandWorldPrefabs.Tests;

// A condition may catch the RNG exception and return false instead of failing its test.
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class NativeRandomGuardAttribute : Attribute, ITestAction
{
  private readonly AsyncLocal<Observation?> current = new();

  public ActionTargets Targets => ActionTargets.Test;

  public void BeforeTest(ITest test)
  {
    current.Value = new Observation();
    AppDomain.CurrentDomain.FirstChanceException += Observe;
  }

  public void AfterTest(ITest test)
  {
    AppDomain.CurrentDomain.FirstChanceException -= Observe;
    var message = current.Value?.Message;
    current.Value = null;
    if (message != null) Assert.Fail(message);
  }

  private void Observe(object? sender, FirstChanceExceptionEventArgs args)
  {
    if (current.Value is { } observation && args.Exception is NotSupportedException exception &&
        exception.Message.StartsWith("Native Unity RNG is unavailable in the managed test host: ", StringComparison.Ordinal))
      observation.Message ??= exception.Message;
  }

  private sealed class Observation
  {
    public string? Message;
  }
}
