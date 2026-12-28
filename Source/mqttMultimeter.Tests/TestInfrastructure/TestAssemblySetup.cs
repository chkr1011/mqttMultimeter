using Microsoft.VisualStudio.TestTools.UnitTesting;
using ReactiveUI;
using ReactiveUI.Primitives.Concurrency;

[assembly: Parallelize(Scope = ExecutionScope.ClassLevel)]

namespace mqttMultimeter.Tests.TestInfrastructure;

[TestClass]
public static class TestAssemblySetup
{
    static ISequencer? _previousMainThreadScheduler;

    [AssemblyInitialize]
    public static void Initialize(TestContext _)
    {
        _previousMainThreadScheduler = RxSchedulers.MainThreadScheduler;
        RxSchedulers.MainThreadScheduler = ImmediateSequencer.Instance;
    }

    [AssemblyCleanup]
    public static void Cleanup()
    {
        if (_previousMainThreadScheduler != null)
        {
            RxSchedulers.MainThreadScheduler = _previousMainThreadScheduler;
        }
    }
}
