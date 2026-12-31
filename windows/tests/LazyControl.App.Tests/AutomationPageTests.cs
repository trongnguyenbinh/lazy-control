using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using Microsoft.Win32;

namespace LazyControl.AppTests;

public sealed class AutomationPageTests : IDisposable
{
    private readonly string _name = $"T{Guid.NewGuid():N}"[..20];
    private readonly FakeMachine _machine = new();
    private readonly List<JsonElement> _posts = [];
    private readonly List<string> _pills = [];
    private readonly AppHost _host;
    private readonly UiBridge _bridge;

    public AutomationPageTests()
    {
        _host = new(Dispatcher.CurrentDispatcher, AppInstance.From(["--instance", _name]), machine: _machine);
        _host.SetLanguage("en");
        _host.PillRequested += _pills.Add;
        _host.Profiles.Save(new("pc:desk", "Desk") { Approved = true });
        _bridge = new(_host, json => _posts.Add(JsonDocument.Parse(json).RootElement), _ => { }, _ => { });
    }

    public void Dispose()
    {
        _bridge.Dispose();
        _host.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\LazyControl-{_name}", throwOnMissingSubKey: false);
        if (Directory.Exists(_host.Instance.DataFolder)) Directory.Delete(_host.Instance.DataFolder, recursive: true);
    }

    [Theory]
    [InlineData("""{"action":"automations"}""")]
    [InlineData("""{"action":"addAutomation","when":"Connects"}""")]
    [InlineData("""{"action":"addAutomation","when":"Connects","do":"Format"}""")]
    [InlineData("""{"action":"addAutomation","when":"0","do":"Lock"}""")]
    [InlineData("""{"action":"addAutomation","when":"Connects, Leaves","do":"Lock"}""")]
    [InlineData("""{"action":"turnAutomation","number":1}""")]
    [InlineData("""{"action":"removeAutomation","number":"one"}""")]
    [InlineData("null")]
    [InlineData("[")]
    public void RefusesOtherCommands(string json) => Assert.Null(AutomationCommand.Parse(json));

    [Fact]
    public void ARuleIsAddedTurnedOffAndRemoved()
    {
        Assert.False(State().GetProperty("on").GetBoolean());
        Receive("""{"action":"automations","enabled":true}""");
        Assert.True(State().GetProperty("on").GetBoolean());
        Assert.True(AppInstance.From(["--instance", _name]).ReadSwitch("Automations"));

        Receive("""{"action":"addAutomation","when":"Leaves","address":"pc:desk","do":"Lock"}""");
        Assert.True(IsAdded());
        var rule = Rules().Single();
        Assert.Equal(("Leaves", "Desk", "Lock", false, true, 1), (rule.GetProperty("when").GetString(), rule.GetProperty("name").GetString(),
            rule.GetProperty("do").GetString(), rule.GetProperty("isForAll").GetBoolean(), rule.GetProperty("isOn").GetBoolean(), rule.GetProperty("number").GetInt32()));
        Receive("""{"action":"addAutomation","when":"Leaves","address":"pc:desk","do":"Lock"}""");
        Assert.False(IsAdded());

        Receive("""{"action":"turnAutomation","number":1,"enabled":false}""");
        Assert.False(Rules().Single().GetProperty("isOn").GetBoolean());
        _host.Profiles.Remove("pc:desk");
        Assert.Equal(JsonValueKind.Null, Rules().Single().GetProperty("name").ValueKind);
        Receive("""{"action":"removeAutomation","number":1}""");
        Assert.Empty(Rules());
    }

    [Theory]
    [InlineData("Lock", "lock")]
    [InlineData("Mute", "muted True")]
    [InlineData("Unmute", "muted False")]
    public void TheActionIsCarriedOut(string action, string call)
    {
        Start(action);
        Assert.True(UiThread.Until(() => !_machine.Calls.IsEmpty, 3000));
        Assert.Equal([call], _machine.Calls);
        Assert.Empty(_pills);
    }

    [Fact]
    public void AMessageNamesTheDevice()
    {
        Start("Show");
        Assert.True(UiThread.Until(() => _pills.Count > 0, 3000));
        Assert.Equal(["Files arrived from Desk"], _pills);
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public void AFailureIsShown()
    {
        _machine.Failure = new InvalidOperationException("made up");
        Start("Mute");
        Assert.True(UiThread.Until(() => _pills.Count > 0, 3000));
        Assert.Equal(["A rule for Desk could not be carried out"], _pills);
    }

    [Fact]
    public void EveryChoiceHasATextInBothLanguages()
    {
        var keys = Enum.GetNames<AutomationEvent>().SelectMany(when => new[] { $"auto.when.{when}", $"auto.rule.{when}", $"auto.said.{when}" })
            .Concat(Enum.GetNames<AutomationAction>().Select(action => $"auto.do.{action}")).ToList();
        foreach (var language in Texts.Languages) Assert.All(keys, key => Assert.NotEmpty(Texts.For(language)[key]));
        Assert.False(Texts.For("en").Entries.ContainsKey("planned.automations"));
    }

    private void Start(string action)
    {
        Receive("""{"action":"automations","enabled":true}""");
        Receive($$"""{"action":"addAutomation","when":"FilesArrive","do":"{{action}}"}""");
        _host.Activity.Add(new(ActivityEvent.FilesArrived, _host.ActivityDevices.Of("pc:desk")) { Files = 1 });
    }

    private void Receive(string json) => UiThread.Receive(_bridge, json);

    private bool IsAdded() => _posts.Last(json => json.GetProperty("type").GetString() == "automationAdded").GetProperty("isAdded").GetBoolean();

    private IReadOnlyList<JsonElement> Rules() => [.. State().GetProperty("rules").EnumerateArray()];

    private JsonElement State()
    {
        Receive("""{"action":"ready"}""");
        return _posts.Last(json => json.GetProperty("type").GetString() == "state").GetProperty("automations");
    }
}
