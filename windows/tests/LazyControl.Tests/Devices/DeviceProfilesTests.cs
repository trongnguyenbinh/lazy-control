using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class DeviceProfilesTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}.json");

    public void Dispose()
    {
        File.Delete(_path);
        File.Delete(_path + ".bad");
        File.Delete(_path + ".tmp");
    }

    private static DeviceProfile Sample(string address) =>
        new(address, "iPad") { Approved = true, Monitor = "A", Edge = ScreenEdge.Left, Width = 1000, Height = 800 };

    [Fact]
    public void Saved_profile_loads_back()
    {
        new DeviceProfileStore(_path).Save(Sample("01"));

        var loaded = new DeviceProfileStore(_path).For("01")!;
        Assert.Empty(loaded.WakeAddresses);
        Assert.Equal(Sample("01"), loaded with { WakeAddresses = [] });
    }

    [Fact]
    public void Update_saves_the_change_and_reports_it_once()
    {
        var store = new DeviceProfileStore(_path);
        store.Save(Sample("01"));
        var changes = 0;
        store.Changed += () => changes++;

        Assert.True(store.Update("01", profile => profile?.Rotated()));

        Assert.Equal(800, new DeviceProfileStore(_path).For("01")!.Width);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Update_without_a_change_saves_nothing()
    {
        var store = new DeviceProfileStore(_path);
        var changes = 0;
        store.Changed += () => changes++;

        Assert.False(store.Update("01", profile => profile?.Rotated()));

        Assert.Empty(store.All());
        Assert.False(File.Exists(_path));
        Assert.Equal(0, changes);
    }

    [Fact]
    public void Update_is_not_undone_by_another_thread()
    {
        var store = new DeviceProfileStore(_path);
        store.Save(Sample("01"));
        var revoke = new Thread(() => store.Update("01", profile => profile?.Revoked()));

        store.Update("01", profile =>
        {
            revoke.Start();
            Assert.False(revoke.Join(200));
            return profile?.Rotated();
        });
        revoke.Join();

        Assert.False(store.For("01")!.Approved);
        Assert.Equal(800, store.For("01")!.Width);
    }

    [Fact]
    public void One_edge_holds_one_device()
    {
        var store = new DeviceProfileStore(_path);
        store.Save(Sample("01"));
        store.Save(Sample("02"));

        Assert.Null(store.For("01")!.Edge);
        Assert.Equal("02", store.At("A", ScreenEdge.Left)!.Address);
    }

    [Fact]
    public void Rotating_swaps_the_measured_size()
    {
        var rotated = Sample("01").Rotated();

        Assert.Equal(800, rotated.Width);
        Assert.Equal(1000, rotated.Height);
    }

    [Fact]
    public void Broken_file_is_kept_aside_and_starts_empty()
    {
        File.WriteAllText(_path, "{ broken");

        Assert.Empty(new DeviceProfileStore(_path).All());
        Assert.True(File.Exists(_path + ".bad"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("5")]
    [InlineData("""{"Address":"02","Name":"x","Speed":"fast"}""")]
    [InlineData("""{"Address":"02","Name":"x","Edge":"Diagonal"}""")]
    [InlineData("""{"Address":"","Name":"x"}""")]
    [InlineData("""{"Address":"02","Name":null}""")]
    [InlineData("""{"Address":"02","Name":"x","Speed":0}""")]
    [InlineData("""{"Address":"02","Name":"x","Width":-1}""")]
    [InlineData("""{"Address":"02","Name":"x","Edge":9}""")]
    [InlineData("""{"Address":"02","Name":"x","AwayFactor":0.5}""")]
    [InlineData("""{"Address":"02","Name":"x","ReturnMargin":2}""")]
    public void Invalid_entry_is_dropped_and_the_rest_is_kept(string entry)
    {
        File.WriteAllText(_path, $$"""[{{entry}}, {"Address":"01","Name":"iPad"}]""");

        Assert.Equal("01", Assert.Single(new DeviceProfileStore(_path).All()).Address);
        Assert.True(File.Exists(_path + ".bad"));
    }

    [Fact]
    public void Repeated_address_keeps_the_first_entry_and_a_copy()
    {
        const string saved = """[{"Address":"01","Name":"iPad"},{"Address":"01","Name":"Pixel"}]""";
        File.WriteAllText(_path, saved);

        var store = new DeviceProfileStore(_path);

        Assert.Equal("iPad", Assert.Single(store.All()).Name);
        Assert.Equal(saved, File.ReadAllText(_path + ".bad"));
    }

    [Fact]
    public void Locked_file_starts_empty_and_is_read_before_the_next_save()
    {
        new DeviceProfileStore(_path).Save(Sample("01"));
        DeviceProfileStore store;
        using (new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            store = new DeviceProfileStore(_path);
            Assert.Empty(store.All());
            Assert.ThrowsAny<IOException>(() => store.Save(new DeviceProfile("02", "Pixel")));
        }

        store.Save(new DeviceProfile("02", "Pixel"));

        Assert.Equal([Sample("01"), new DeviceProfile("02", "Pixel")],
            new DeviceProfileStore(_path).All().Select(profile => profile with { WakeAddresses = [] }));
    }

    [Fact]
    public async Task Update_waits_for_a_file_that_is_held_briefly()
    {
        var store = new DeviceProfileStore(_path);
        store.Save(Sample("01"));
        var calls = 0;
        var held = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var release = Task.Run(async () =>
        {
            await Task.Delay(100);
            held.Dispose();
        });

        Assert.True(store.Update("01", profile =>
        {
            calls++;
            return profile?.Rotated();
        }));
        await release;

        Assert.Equal(1, calls);
        Assert.Equal(800, new DeviceProfileStore(_path).For("01")!.Width);
    }

    [Fact]
    public async Task Reading_does_not_wait_for_the_file()
    {
        var store = new DeviceProfileStore(_path);
        store.Save(Sample("01"));
        Task<bool> update;
        using (new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            update = Task.Run(() => store.Update("01", profile => profile?.Rotated()));
            Assert.True(SpinWait.SpinUntil(() => store.For("01")!.Width == 800, 5000));
        }

        Assert.True(await update);
    }

    [Fact]
    public void Update_gives_up_on_a_file_that_stays_held()
    {
        var store = new DeviceProfileStore(_path);
        store.Save(Sample("01"));
        var saved = File.ReadAllText(_path);
        var calls = 0;
        using (new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var error = Record.Exception(() => store.Update("01", profile =>
            {
                calls++;
                return profile?.Rotated();
            }));
            Assert.True(error is IOException or UnauthorizedAccessException);
        }

        Assert.Equal(1, calls);
        Assert.Equal(saved, File.ReadAllText(_path));
    }

    [Fact]
    public void Revoke_that_cannot_be_written_still_takes_effect()
    {
        var store = new DeviceProfileStore(_path);
        store.Save(Sample("01"));
        var changes = 0;
        store.Changed += () => changes++;
        using (new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.NotNull(Record.Exception(() => store.Update("01", profile => profile?.Revoked())));

        Assert.False(store.For("01")!.Approved);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void A_missing_or_complete_file_is_not_incomplete()
    {
        var store = new DeviceProfileStore(_path);
        Assert.False(store.IsIncomplete);
        store.Save(Sample("01"));

        Assert.False(new DeviceProfileStore(_path).IsIncomplete);
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("""[5, {"Address":"01","Name":"iPad"}]""")]
    public void A_damaged_file_is_incomplete(string saved)
    {
        File.WriteAllText(_path, saved);

        Assert.True(new DeviceProfileStore(_path).IsIncomplete);
    }

    [Fact]
    public void A_locked_file_is_incomplete_until_it_is_read()
    {
        new DeviceProfileStore(_path).Save(Sample("01"));
        DeviceProfileStore store;
        using (new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            store = new DeviceProfileStore(_path);
        Assert.True(store.IsIncomplete);

        store.Save(new DeviceProfile("02", "Pixel"));

        Assert.False(store.IsIncomplete);
    }

    [Fact]
    public void Path_without_access_starts_empty()
    {
        Directory.CreateDirectory(_path);
        try
        {
            Assert.Empty(new DeviceProfileStore(_path).All());
        }
        finally
        {
            Directory.Delete(_path);
        }
    }

    [Fact]
    public void Damaged_file_is_not_overwritten_when_the_copy_fails()
    {
        File.WriteAllText(_path, "{ broken");
        Directory.CreateDirectory(_path + ".bad");
        try
        {
            var store = new DeviceProfileStore(_path);

            Assert.Empty(store.All());
            Assert.ThrowsAny<Exception>(() => store.Save(Sample("01")));
            Assert.Equal("{ broken", File.ReadAllText(_path));
        }
        finally
        {
            Directory.Delete(_path + ".bad");
        }
    }
}
