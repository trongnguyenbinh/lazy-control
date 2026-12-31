using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class SharedFolderStoreTests : IDisposable
{
    private const string Laptop = "pc:1111111111111111111111111111111111111111111111111111111111111111";
    private readonly string _folder = Directory.CreateTempSubdirectory("lazycontrol-shared-").FullName;
    private string FilePath => Path.Combine(_folder, "shared-folder.json");

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void What_was_saved_comes_back_and_no_password_is_readable_in_the_file()
    {
        var device = new SharedDevice("LazyControl-0123abcd", "Laptop", Laptop, FolderRight.Change, "old password", "new password", true);
        new SharedFolderStore(FilePath).Save(new(@"D:\Lazy Control Shared", @"E:\Lazy Control Shared", [@"E:\Lazy Control Shared"], [device]));

        var loaded = new SharedFolderStore(FilePath).Load();

        Assert.Equal(@"D:\Lazy Control Shared", loaded.Folder);
        Assert.Equal(@"E:\Lazy Control Shared", loaded.SharedAt);
        Assert.Equal([@"E:\Lazy Control Shared"], loaded.ToClose);
        Assert.Equal([device], loaded.Devices);
        Assert.DoesNotContain("password\"", File.ReadAllText(FilePath).Replace("\"password\"", "").Replace("\"newPassword\"", ""));
        Assert.DoesNotContain("old password", File.ReadAllText(FilePath));
        Assert.False(File.Exists(FilePath + ".tmp"));
    }

    [Fact]
    public void Without_a_file_nothing_is_shared()
    {
        var loaded = new SharedFolderStore(FilePath).Load();

        Assert.Null(loaded.Folder);
        Assert.Empty(loaded.Devices);
    }

    [Theory]
    [InlineData("[")]
    [InlineData("null")]
    [InlineData("""{"folder":"D:\\Lazy Control Shared","devices":7}""")]
    public void A_damaged_file_is_kept_as_a_copy(string content)
    {
        File.WriteAllText(FilePath, content);

        Assert.Empty(new SharedFolderStore(FilePath).Load().Devices);

        Assert.Equal(content, File.ReadAllText(FilePath + ".bad"));
    }

    [Theory]
    [InlineData("LazyControl-0123abcd", "Administrator")]
    [InlineData("LazyControl-0123abcd", "LazyControl-0123ABCD")]
    [InlineData("LazyControl-0123abcd", "LazyControl-0123abcd1")]
    [InlineData("\"Change\"", "7")]
    [InlineData("pc:1111", "pc:zz11")]
    [InlineData("Laptop", "")]
    [InlineData("\"password\": \"", "\"password\": \"AAAA")]
    public void A_device_with_a_wrong_value_is_left_out(string right, string wrong)
    {
        var good = new SharedDevice("LazyControl-ffffffff", "Phone", null, FolderRight.Read, "one", null, true);
        var device = new SharedDevice("LazyControl-0123abcd", "Laptop", Laptop, FolderRight.Change, "two", null, true);
        new SharedFolderStore(FilePath).Save(new(@"D:\Lazy Control Shared", null, [], [device, good]));
        var text = File.ReadAllText(FilePath);
        var at = text.IndexOf(right, StringComparison.Ordinal);
        File.WriteAllText(FilePath, text[..at] + wrong + text[(at + right.Length)..]);

        var loaded = new SharedFolderStore(FilePath).Load();

        Assert.Equal([good], loaded.Devices);
        Assert.True(File.Exists(FilePath + ".bad"));
    }

    [Theory]
    [InlineData(@"C:\Windows")]
    [InlineData(@"Lazy Control Shared")]
    [InlineData(@"\\server\share\Lazy Control Shared")]
    [InlineData(@"D:\x\..\Lazy Control Shared")]
    public void A_folder_that_the_app_cannot_have_made_is_left_out(string folder)
    {
        new SharedFolderStore(FilePath).Save(new(folder, folder, [folder], []));

        var loaded = new SharedFolderStore(FilePath).Load();

        Assert.Null(loaded.Folder);
        Assert.Null(loaded.SharedAt);
        Assert.Empty(loaded.ToClose);
        Assert.True(File.Exists(FilePath + ".bad"));
    }

    [Fact]
    public void Passwords_have_every_kind_of_character_and_no_letters_that_look_alike()
    {
        var passwords = Enumerable.Range(0, 200).Select(_ => ShareAccount.NewPassword()).ToList();

        Assert.Equal(200, passwords.Distinct().Count());
        Assert.All(passwords, password =>
        {
            Assert.Matches("^([A-HJ-NP-Za-km-np-z2-9]{6}-){3}[A-HJ-NP-Za-km-np-z2-9]{6}$", password);
            Assert.Contains(password, char.IsAsciiLetterUpper);
            Assert.Contains(password, char.IsAsciiLetterLower);
            Assert.Contains(password, char.IsAsciiDigit);
        });
    }
}
