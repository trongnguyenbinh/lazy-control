using System.Security.Cryptography;

namespace LazyControl.Tests.Manage;

public sealed class TestKeysTests : IDisposable
{
    private readonly TestFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void EveryKeyIsDeletedAlsoOneThatIsGoneOrWasNeverMade()
    {
        using var keys = new TestKeys();
        var (first, second, gone) = (keys.Add(), keys.Add(), keys.Add());
        keys.Add();
        foreach (var name in new[] { first, second, gone }) Core.PcIdentity.Open(Path.Combine(_folder.Path, $"{name}.cer"), name).Dispose();
        Assert.All([first, second, gone], name => Assert.True(CngKey.Exists(name)));
        CngKey.Open(gone).Delete();
        keys.DeleteAll();
        Assert.All([first, second, gone], name => Assert.False(CngKey.Exists(name)));
        keys.DeleteAll();
    }
}
