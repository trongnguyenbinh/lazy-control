using System.Collections.Concurrent;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class SharedFolderTests : IDisposable
{
    private const string Laptop = "pc:1111111111111111111111111111111111111111111111111111111111111111";
    private const string Place = @"D:\Data\Lazy Control Shared";
    private const string OtherPlace = @"E:\Lazy Control Shared";
    private readonly string _folder = Directory.CreateTempSubdirectory("lazycontrol-shared-").FullName;
    private readonly FakeSystem _system = new();
    private readonly ManualClock _clock = new();
    private SharedFolder _shared;

    public SharedFolderTests() => _shared = Open();

    public void Dispose()
    {
        _shared.Dispose();
        Directory.Delete(_folder, true);
    }

    [Fact]
    public async Task A_new_right_waits_for_the_administrator()
    {
        _shared.SetFolder(Place);
        _shared.SetRight(Laptop, "Laptop", FolderRight.Read);
        await _shared.Settled();

        Assert.True(_shared.NeedsSetup);
        Assert.Null(_shared.AccessFor(Laptop));
        Assert.Equal([@"D:\Data\Lazy Control Shared: "], _system.Written);
        var request = _shared.PlanSetup();
        Assert.Equal(Place, request.Folder);
        Assert.Matches("^LazyControl-[0-9a-f]{8}$", Assert.Single(request.Accounts).Name);
    }

    [Fact]
    public async Task After_the_setup_the_pc_gets_its_access()
    {
        var account = await GiveAsync(FolderRight.Read);

        Assert.False(_shared.NeedsSetup);
        Assert.Equal(new ShareAccess(FolderRight.Read, account.Name, account.Password), _shared.AccessFor(Laptop));
        Assert.Equal($"{Place}: {account.Name}=Read", _system.Written.Last());
        Assert.Null(_shared.AccessFor("pc:2222222222222222222222222222222222222222222222222222222222222222"));
    }

    [Theory]
    [InlineData(FolderRight.Read, FolderRight.Change)]
    [InlineData(FolderRight.Change, FolderRight.Read)]
    public async Task Another_right_needs_no_administrator(FolderRight from, FolderRight to)
    {
        var account = await GiveAsync(from);

        _shared.SetRight(Laptop, "Laptop", to);
        await _shared.Settled();

        Assert.False(_shared.NeedsSetup);
        Assert.Equal($"{Place}: {account.Name}={to}", _system.Written.Last());
        Assert.Equal(new ShareAccess(to, account.Name, account.Password), _shared.AccessFor(Laptop));
    }

    [Fact]
    public async Task Taking_access_away_changes_the_password_and_closes_the_folder_without_an_administrator()
    {
        var account = await GiveAsync(FolderRight.Change);
        _system.Steps.Clear();

        _shared.SetRight(Laptop, "Laptop", null);
        Assert.Null(_shared.AccessFor(Laptop));
        await _shared.Settled();

        Assert.Equal([$"password {account.Name}", $"{Place}: "], _system.Steps);
        Assert.NotEqual(account.Password, _system.Passwords[account.Name]);
        Assert.True(_shared.NeedsSetup);
        Assert.Empty(_shared.PlanSetup().Accounts);
    }

    [Fact]
    public async Task A_password_that_cannot_be_changed_does_not_keep_the_folder_open()
    {
        await GiveAsync(FolderRight.Change);
        _system.RefusesPasswords = true;

        _shared.Remove(_shared.Devices.Single().Account);
        await _shared.Settled();

        Assert.Equal($"{Place}: ", _system.Written.Last());
        Assert.True(_shared.NeedsSetup);
    }

    [Fact]
    public async Task Removing_a_device_forgets_it_after_the_setup()
    {
        await GiveAsync(FolderRight.Read);

        _shared.Remove(_shared.Devices.Single().Account);
        Assert.Empty(_shared.Devices);
        Assert.True(_shared.NeedsSetup);
        _shared.SetupDone(_shared.PlanSetup());
        await _shared.Settled();

        Assert.False(_shared.NeedsSetup);
    }

    [Fact]
    public async Task A_device_without_an_account_leaves_nothing_to_do()
    {
        _shared.SetFolder(Place);
        _shared.SetupDone(_shared.PlanSetup());
        _shared.AddDevice("Phone", FolderRight.Read);
        Assert.True(_shared.NeedsSetup);

        _shared.Remove(_shared.Devices.Single().Account);
        await _shared.Settled();

        Assert.False(_shared.NeedsSetup);
    }

    [Fact]
    public async Task The_switch_closes_and_opens_without_new_passwords()
    {
        var account = await GiveAsync(FolderRight.Change);

        _shared.SetOn(false);
        Assert.Null(_shared.AccessFor(Laptop));
        await _shared.Settled();
        Assert.Equal($"{Place}: ", _system.Written.Last());
        Assert.Equal(account.Password, _system.Passwords[account.Name]);

        _shared.SetOn(true);
        await _shared.Settled();
        Assert.Equal(new ShareAccess(FolderRight.Change, account.Name, account.Password), _shared.AccessFor(Laptop));
    }

    [Fact]
    public async Task Another_folder_closes_the_old_one_and_waits_for_the_administrator()
    {
        var account = await GiveAsync(FolderRight.Read);

        _shared.SetFolder(OtherPlace);
        Assert.Null(_shared.AccessFor(Laptop));
        await _shared.Settled();

        Assert.Contains($"{Place}: ", _system.Written);
        Assert.True(_shared.NeedsSetup);
        Assert.Null(_shared.AccessFor(Laptop));

        _shared.SetupDone(_shared.PlanSetup());
        await _shared.Settled();
        Assert.Equal(new ShareAccess(FolderRight.Read, account.Name, account.Password), _shared.AccessFor(Laptop));
    }

    [Fact]
    public async Task An_old_folder_that_could_not_be_closed_is_tried_again_after_a_restart()
    {
        await GiveAsync(FolderRight.Read);
        _system.Unwritable = Place;
        _shared.SetFolder(OtherPlace);
        await _shared.Settled();
        Assert.True(_shared.HasProblem);

        _system.Unwritable = null;
        _system.Written.Clear();
        Restart();
        await _shared.Settled();

        Assert.Contains($"{Place}: ", _system.Written);
        Assert.False(_shared.HasProblem);
    }

    [Fact]
    public async Task A_link_closes_the_folder_until_it_is_gone()
    {
        var account = await GiveAsync(FolderRight.Read);

        _system.Links = [Place + @"\out"];
        _shared.CheckAgain();
        await _shared.Settled();
        Assert.Null(_shared.AccessFor(Laptop));
        Assert.Equal($"{Place}: ", _system.Written.Last());
        Assert.Equal([Place + @"\out"], _shared.Links);

        _system.Links = [];
        _shared.CheckAgain();
        await _shared.Settled();
        Assert.Equal(new ShareAccess(FolderRight.Read, account.Name, account.Password), _shared.AccessFor(Laptop));
        Assert.Equal(account.Password, _system.Passwords[account.Name]);
    }

    [Fact]
    public async Task Access_waits_for_the_check_after_a_start()
    {
        var account = await GiveAsync(FolderRight.Read);
        _system.Hold = new();
        _system.Written.Clear();
        Restart();
        await Until(() => !_system.Written.IsEmpty);
        await Task.Delay(100);

        Assert.Null(_shared.AccessFor(Laptop));
        Assert.Equal([$"{Place}: "], _system.Written);
        _system.Hold.Set();
        await _shared.Settled();

        Assert.Equal(new ShareAccess(FolderRight.Read, account.Name, account.Password), _shared.AccessFor(Laptop));
    }

    [Fact]
    public async Task A_right_that_was_being_taken_away_is_taken_away_after_a_restart()
    {
        var account = await GiveAsync(FolderRight.Read);
        _system.Unwritable = Place;
        _system.RefusesPasswords = true;
        _shared.SetRight(Laptop, "Laptop", null);
        await _shared.Settled();
        _system.Unwritable = null;
        _system.RefusesPasswords = false;

        Restart();
        await _shared.Settled();

        Assert.Equal($"{Place}: ", _system.Written.Last());
        Assert.NotEqual(account.Password, _system.Passwords[account.Name]);
    }

    [Fact]
    public async Task A_folder_that_cannot_be_written_gives_no_access()
    {
        _system.Unwritable = Place;
        _shared.SetFolder(Place);
        _shared.SetRight(Laptop, "Laptop", FolderRight.Read);
        Finish(_shared.PlanSetup());
        await _shared.Settled();

        Assert.True(_shared.HasProblem);
        Assert.Null(_shared.AccessFor(Laptop));
    }

    [Fact]
    public async Task A_right_taken_away_during_the_setup_stays_away()
    {
        _shared.SetFolder(Place);
        _shared.SetRight(Laptop, "Laptop", FolderRight.Read);
        var request = _shared.PlanSetup();
        _shared.SetRight(Laptop, "Laptop", null);

        Finish(request);
        await _shared.Settled();

        Assert.Null(_shared.AccessFor(Laptop));
        Assert.Equal($"{Place}: ", _system.Written.Last());
        Assert.True(_shared.NeedsSetup);
        Assert.NotEqual(request.Accounts.Single().Password, _system.Passwords[request.Accounts.Single().Name]);
    }

    [Fact]
    public async Task A_device_added_during_the_setup_waits_for_the_next_one()
    {
        _shared.SetFolder(Place);
        var request = _shared.PlanSetup();
        _shared.SetRight(Laptop, "Laptop", FolderRight.Read);

        Finish(request);
        await _shared.Settled();

        Assert.Null(_shared.AccessFor(Laptop));
        Assert.True(_shared.NeedsSetup);
    }

    [Fact]
    public async Task A_new_password_reaches_the_pc_after_it_is_set()
    {
        var account = await GiveAsync(FolderRight.Read);

        _shared.RenewPassword(account.Name);
        await _shared.Settled();

        var access = _shared.AccessFor(Laptop)!;
        Assert.NotEqual(account.Password, access.Password);
        Assert.Equal(_system.Passwords[account.Name], access.Password);
    }

    [Fact]
    public async Task A_state_that_cannot_be_saved_changes_no_password_and_still_closes()
    {
        var account = await GiveAsync(FolderRight.Read);
        var path = Path.Combine(_folder, "shared-folder.json");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<Exception>(() => _shared.SetRight(Laptop, "Laptop", null));
            await _shared.Settled();
        }

        Assert.Null(_shared.AccessFor(Laptop));
        Assert.Equal($"{Place}: ", _system.Written.Last());
        Assert.Equal(account.Password, _system.Passwords[account.Name]);
    }

    [Fact]
    public async Task Removing_the_setup_leaves_no_account_and_no_entry()
    {
        var account = await GiveAsync(FolderRight.Change);

        _shared.RemoveAll();
        await _shared.Settled();
        Assert.Equal($"{Place}: ", _system.Written.Last());
        Assert.NotEqual(account.Password, _system.Passwords[account.Name]);
        _shared.SetupRemoved();
        await _shared.Settled();

        Assert.Empty(_shared.Devices);
        Assert.False(_shared.NeedsSetup);
        _shared.AddDevice("Phone", FolderRight.Read);
        Assert.Single(_shared.PlanSetup().Accounts);
        Assert.True(_shared.NeedsSetup);
    }

    [Fact]
    public async Task A_folder_that_was_switched_off_stays_closed_after_a_restart()
    {
        await GiveAsync(FolderRight.Read);
        _system.Written.Clear();

        _shared.Dispose();
        _shared = Open(isOn: false);
        await _shared.Settled();

        Assert.Null(_shared.AccessFor(Laptop));
        Assert.All(_system.Written, line => Assert.Equal($"{Place}: ", line));
    }

    [Fact]
    public async Task Another_right_for_a_device_without_the_app_needs_no_administrator()
    {
        _shared.SetFolder(Place);
        _shared.AddDevice("Phone", FolderRight.Read);
        Finish(_shared.PlanSetup());
        await _shared.Settled();
        var account = _shared.Devices.Single().Account;

        _shared.SetDeviceRight(account, FolderRight.Change);
        await _shared.Settled();

        Assert.Equal($"{Place}: {account}=Change", _system.Written.Last());
        Assert.False(_shared.NeedsSetup);
    }

    [Fact]
    public async Task A_refused_password_is_set_by_the_setup()
    {
        var account = await GiveAsync(FolderRight.Read);
        _system.RefusesPasswords = true;
        _shared.RenewPassword(account.Name);
        await _shared.Settled();
        Assert.True(_shared.NeedsSetup);
        Assert.Equal(account.Password, _shared.AccessFor(Laptop)!.Password);

        var plan = _shared.PlanSetup();
        Assert.NotEqual(account.Password, plan.Accounts.Single().Password);
        Finish(plan);
        await _shared.Settled();
        Assert.False(_shared.NeedsSetup);
        Assert.Equal(plan.Accounts.Single().Password, _shared.AccessFor(Laptop)!.Password);

        _system.RefusesPasswords = false;
        _shared.RenewPassword(account.Name);
        await _shared.Settled();
        Assert.Equal(_system.Passwords[account.Name], _shared.AccessFor(Laptop)!.Password);
        Assert.NotEqual(plan.Accounts.Single().Password, _system.Passwords[account.Name]);
    }

    [Fact]
    public async Task The_setup_writes_the_list_again_because_accounts_can_be_new()
    {
        var account = await GiveAsync(FolderRight.Read);
        _system.Written.Clear();

        Finish(_shared.PlanSetup());
        await _shared.Settled();

        Assert.Equal([$"{Place}: {account.Name}=Read"], _system.Written);
    }

    [Fact]
    public async Task Access_given_again_before_the_setup_needs_no_new_account()
    {
        var account = await GiveAsync(FolderRight.Change);
        _shared.SetRight(Laptop, "Laptop", null);
        await _shared.Settled();

        _shared.SetRight(Laptop, "Laptop", FolderRight.Read);
        await _shared.Settled();

        Assert.False(_shared.NeedsSetup);
        Assert.Equal(new ShareAccess(FolderRight.Read, account.Name, _system.Passwords[account.Name]), _shared.AccessFor(Laptop));
        Assert.NotEqual(account.Password, _system.Passwords[account.Name]);
    }

    [Fact]
    public async Task A_folder_that_is_gone_ends_all_access()
    {
        await GiveAsync(FolderRight.Read);
        _system.IsGone = true;

        _shared.CheckAgain();
        await _shared.Settled();

        Assert.True(_shared.HasProblem);
        Assert.Null(_shared.AccessFor(Laptop));
    }

    [Fact]
    public async Task After_a_restart_a_link_is_looked_for_before_anyone_gets_access()
    {
        await GiveAsync(FolderRight.Change);
        _system.Links = [Place + @"\out"];
        _system.Written.Clear();

        Restart();
        await _shared.Settled();

        Assert.All(_system.Written, line => Assert.Equal($"{Place}: ", line));
        Assert.Null(_shared.AccessFor(Laptop));
    }

    [Fact]
    public async Task Too_many_changes_lead_to_a_check_of_the_whole_folder()
    {
        await GiveAsync(FolderRight.Read);
        _system.Hold = new();
        _system.Checked.Clear();
        _shared.CheckAgain(Place + @"\first");
        await Until(() => !_system.Checked.IsEmpty);
        for (var i = 0; i <= 1000; i++) _shared.CheckAgain($@"{Place}\f{i}");

        _system.Hold.Set();
        await _shared.Settled();

        Assert.Contains(Place, _system.Checked);
    }

    [Fact]
    public async Task Only_what_changed_is_checked()
    {
        await GiveAsync(FolderRight.Read);
        _system.Checked.Clear();

        _shared.CheckAgain(Place + @"\new.txt");
        await _shared.Settled();

        Assert.Equal([Place + @"\new.txt"], _system.Checked);
    }

    [Fact]
    public async Task An_account_that_is_gone_does_not_keep_another_one_in_the_folder()
    {
        var account = await GiveAsync(FolderRight.Read);
        _shared.AddDevice("Phone", FolderRight.Read);
        Finish(_shared.PlanSetup());
        await _shared.Settled();
        var phone = _shared.Devices.Single(device => device.PcId is null).Account;
        _system.Missing.Add(phone);

        _shared.SetRight(Laptop, "Laptop", null);
        await _shared.Settled();

        Assert.DoesNotContain(account.Name, _system.Written.Last());
        Assert.False(_shared.HasProblem);
        Assert.True(_shared.NeedsSetup);
        Assert.False(_shared.Devices.Single().HasAccount);
    }

    [Fact]
    public async Task Taking_access_away_interrupts_a_long_check()
    {
        var account = await GiveAsync(FolderRight.Read);
        _system.Hold = new();
        _system.Checked.Clear();
        _shared.CheckAgain();
        await Until(() => !_system.Checked.IsEmpty);

        _shared.SetRight(Laptop, "Laptop", null);
        await Until(() => _system.Written.Last() == $"{Place}: ");

        Assert.NotEqual(account.Password, _system.Passwords[account.Name]);
        _system.Hold.Set();
        await _shared.Settled();
    }

    [Fact]
    public async Task What_failed_is_tried_again_after_30_seconds()
    {
        await GiveAsync(FolderRight.Read);
        _system.Unwritable = Place;
        _shared.SetRight(Laptop, "Laptop", null);
        await _shared.Settled();
        _system.Unwritable = null;
        _system.Written.Clear();

        _clock.Advance(29);
        await _shared.Settled();
        Assert.Empty(_system.Written);
        _clock.Advance(1);
        await _shared.Settled();

        Assert.Equal([$"{Place}: "], _system.Written);
        Assert.False(_shared.HasProblem);
    }

    [Fact]
    public async Task A_folder_that_nobody_watches_gives_no_access()
    {
        var account = await GiveAsync(FolderRight.Read);

        _shared.SetWatched(false);
        Assert.Null(_shared.AccessFor(Laptop));
        await _shared.Settled();
        Assert.Equal($"{Place}: ", _system.Written.Last());
        Assert.True(_shared.HasProblem);

        _shared.SetWatched(true);
        await _shared.Settled();
        Assert.Equal(new ShareAccess(FolderRight.Read, account.Name, account.Password), _shared.AccessFor(Laptop));
    }

    [Fact]
    public async Task A_link_is_told_while_more_changes_arrive()
    {
        await GiveAsync(FolderRight.Read);
        var isTold = new TaskCompletionSource();
        _shared.Changed += () =>
        {
            if (_shared.Links.Count > 0) isTold.TrySetResult();
        };
        _system.OnCheck = () => _shared.CheckAgain(Place + @"\more.txt");
        _system.Links = [Place + @"\out"];

        _shared.CheckAgain(Place + @"\out");

        await isTold.Task.WaitAsync(TimeSpan.FromSeconds(5));
        _system.OnCheck = null;
        await _shared.Settled();
    }

    [Fact]
    public async Task Passwords_are_not_in_the_text_of_the_records()
    {
        var account = await GiveAsync(FolderRight.Read);

        Assert.DoesNotContain(account.Password, account.ToString());
        Assert.DoesNotContain(account.Password, _shared.AccessFor(Laptop)!.ToString());
        Assert.DoesNotContain(account.Password, _shared.Devices.Single().ToString());
    }

    [Fact]
    public void A_wrong_pc_or_too_many_devices_are_refused()
    {
        Assert.Throws<ArgumentException>(() => _shared.SetRight("AA:BB", "Pad", FolderRight.Read));
        for (var i = 0; i < 32; i++) _shared.AddDevice("Phone", FolderRight.Read);

        Assert.Throws<InvalidOperationException>(() => _shared.AddDevice("Phone", FolderRight.Read));
        Assert.Equal(32, _shared.Devices.Select(device => device.Account).Distinct().Count());
    }

    private async Task<ShareAccount> GiveAsync(FolderRight right)
    {
        _shared.SetFolder(Place);
        _shared.SetRight(Laptop, "Laptop", right);
        var request = _shared.PlanSetup();
        Finish(request);
        await _shared.Settled();
        return request.Accounts.Single();
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private void Finish(ShareSetupPlan request)
    {
        foreach (var account in request.Accounts) _system.Passwords[account.Name] = account.Password;
        _shared.SetupDone(request);
    }

    private void Restart()
    {
        _shared.Dispose();
        _shared = Open();
    }

    private SharedFolder Open(bool isOn = true) => new(new SharedFolderStore(Path.Combine(_folder, "shared-folder.json")), _system, isOn, _clock);

    private sealed class FakeSystem : IShareSystem
    {
        public ConcurrentDictionary<string, string> Passwords { get; } = new();
        public ConcurrentQueue<string> Written { get; } = new();
        public ConcurrentQueue<string> Steps { get; } = new();
        public ConcurrentQueue<string> Checked { get; } = new();
        public ConcurrentBag<string> Missing { get; } = [];
        public volatile bool RefusesPasswords;
        public volatile Action? OnCheck;
        public volatile bool IsGone;
        public volatile string? Unwritable;
        public volatile IReadOnlyList<string> Links = [];
        public volatile ManualResetEventSlim? Hold;

        public IReadOnlyList<string> WriteAccess(string folder, IReadOnlyList<ShareRight> rights)
        {
            if (folder == Unwritable) throw new UnauthorizedAccessException();
            var line = $"{folder}: {string.Join(",", rights.Select(right => $"{right.Account}={right.Right}"))}";
            Written.Enqueue(line);
            Steps.Enqueue(line);
            return rights.Select(right => right.Account).Where(Missing.Contains).ToList();
        }

        public FolderFindings Check(string folder, string path, CancellationToken stop)
        {
            Checked.Enqueue(path);
            Hold?.Wait(TimeSpan.FromSeconds(5), stop);
            OnCheck?.Invoke();
            if (IsGone) throw new DirectoryNotFoundException();
            return new(Links, []);
        }

        public void ChangePassword(string account, string from, string to)
        {
            Steps.Enqueue($"password {account}");
            if (RefusesPasswords || Passwords[account] != from) throw new UnauthorizedAccessException();
            Passwords[account] = to;
        }
    }
}
