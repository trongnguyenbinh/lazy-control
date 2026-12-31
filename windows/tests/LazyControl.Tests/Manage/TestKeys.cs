using System.Collections.Concurrent;
using System.Security.Cryptography;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class TestKeys : IDisposable
{
    private readonly ConcurrentStack<string> _names = [];

    public string Add()
    {
        var name = $"LazyControl.Tests.{Guid.NewGuid():N}";
        _names.Push(name);
        return name;
    }

    public PcIdentity Open(string certificatePath) => PcIdentity.Open(certificatePath, Add());

    public void DeleteAll()
    {
        while (_names.TryPop(out var name))
            if (CngKey.Exists(name))
            {
                using var key = CngKey.Open(name);
                key.Delete();
            }
    }

    public void Dispose() => DeleteAll();
}
