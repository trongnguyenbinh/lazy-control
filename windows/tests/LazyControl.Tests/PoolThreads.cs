using System.Runtime.CompilerServices;

namespace LazyControl.Tests;

internal static class PoolThreads
{
    private const int Enough = 64;

    [ModuleInitializer]
    internal static void Provide()
    {
        ThreadPool.GetMinThreads(out _, out var ports);
        ThreadPool.SetMinThreads(Enough, ports);
    }
}
