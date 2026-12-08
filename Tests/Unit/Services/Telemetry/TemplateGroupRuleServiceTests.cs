using FluentAssertions;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.VJoy;

namespace Tests.Unit.Services.Telemetry;

public sealed class TemplateGroupRuleServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"group-rules-{Guid.NewGuid():N}");
    private readonly TelemetryTemplateService _templates;
    private readonly TelemetryFlagService _flags;
    private readonly TemplateGroupRuleService _service;
    private readonly TelemetryService _telemetry = new(new IdleSource());
    private readonly VJoyService _vjoy = new(new StubVJoyDriver());

    public TemplateGroupRuleServiceTests()
    {
        _templates = new TelemetryTemplateService(() => Path.Combine(_directory, TelemetryTemplateService.BackupFileName));
        _templates.UpdateGroups([Group("g1", "Combat"), Group("g2", "Mining")]);
        _flags = new TelemetryFlagService(() => Path.Combine(_directory, TelemetryFlagService.BackupFileName));
        _flags.Update([new TelemetryFlag { Id = "combat" }, new TelemetryFlag { Id = "mining" }]);
        _service = new TemplateGroupRuleService(
            _telemetry, _templates, _flags, _vjoy, new LiveSettingsService(() => Path.Combine(_directory, "live.json")),
            () => Path.Combine(_directory, TemplateGroupRuleService.BackupFileName));
    }

    public void Dispose()
    {
        _service.Dispose();
        _telemetry.Dispose();
        _vjoy.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    private sealed class IdleSource : ITelemetryStreamSource
    {
        public async IAsyncEnumerable<TelemetrySnapshot> StreamAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            yield break;
        }
    }

    private sealed class StubVJoyDriver : IVJoyDriver
    {
        public bool IsAvailable => true;
        public bool DeviceExists(int device) => true;
        public bool Acquire(int device) => true;
        public void Relinquish(int device)
        {
        }

        public bool TryGetAxisRange(int device, int axis, out int min, out int max)
        {
            min = 0;
            max = 100;
            return true;
        }

        public bool SetAxis(int device, int axis, int value) => true;
        public int GetButtonCount(int device) => 8;
        public bool SetButton(int device, int button, bool pressed) => true;
    }

    private static TelemetryTemplateGroup Group(string id, string name) => new() { Id = id, Name = name, Templates = [] };

    [Fact]
    public void RulesCanTestTheLastValueSetOnVJoy()
    {
        _service.Update(
        [
            new TemplateGroupRule
            {
                Id = "gear",
                Group = "g1",
                Conditions = [new TelemetryCondition { FieldPath = VJoyService.AxisPath(1, "x"), Op = "gt", Value = "60" }]
            }
        ]);
        _templates.ActiveGroupName.Should().Be("Default", "the axis was not set yet");

        _vjoy.Apply(new VJoyAction { Target = "axis", Axis = "x", Mode = "set", Value = 80 });
        _templates.ActiveGroupName.Should().Be("Combat", "the rule is checked right after vJoy changed");
    }

    private static TemplateGroupRule WhenFlag(string flag, string group) => new()
    {
        Id = flag,
        Group = group,
        Conditions = [new TelemetryCondition { FieldPath = TelemetryFlagService.PathFor(flag), Op = "eq", Value = "true" }]
    };

    private static TemplateGroupRule Always(string group) => new() { Id = "always", Group = group };

    [Fact]
    public void ActivatesTheGroupOfTheFirstMatchingRuleOnlyWhenTheMatchingRuleChanges()
    {
        _service.Update([WhenFlag("combat", "g1"), WhenFlag("mining", "g2")]);
        _templates.ActiveGroupName.Should().Be("Default", "no rule matches yet, so nothing changes");

        _flags.Set("mining", true);
        _templates.ActiveGroupName.Should().Be("Mining");

        _flags.Set("combat", true);
        _templates.ActiveGroupName.Should().Be("Combat", "the first matching rule wins");

        _templates.SetActiveGroup("g2");
        _flags.Set("mining", false);
        _templates.ActiveGroupName.Should().Be("Mining", "the same rule still matches, so a manual switch stays");

        _flags.Set("combat", false);
        _templates.ActiveGroupName.Should().Be("Mining", "no rule matches, so nothing changes");
    }

    [Fact]
    public void RuleWithoutConditionsAlwaysMatchesAndCanSelectTheMainTemplates()
    {
        _service.Update([WhenFlag("combat", "g1"), Always(TelemetryTemplateService.DefaultGroupId)]);
        _templates.ActiveGroupName.Should().Be("Default");

        _flags.Set("combat", true);
        _templates.ActiveGroupName.Should().Be("Combat");

        _flags.Set("combat", false);
        _templates.ActiveGroupName.Should().Be("Default", "the fallback rule takes over");
    }

    [Fact]
    public void ChangedRulesAreAppliedAgainButIdenticalOnesAreNot()
    {
        _service.Update([Always("g1")]);
        _templates.ActiveGroupName.Should().Be("Combat");

        _templates.SetActiveGroup("g2");
        _service.Update([Always("g1")]);
        _templates.ActiveGroupName.Should().Be("Mining", "the same rules do not apply again");

        _service.Update([Always("g1"), WhenFlag("combat", "g2")]);
        _templates.ActiveGroupName.Should().Be("Combat", "edited rules are applied right away");
    }

    [Fact]
    public void RulesWithoutAGroupOrWithADeletedGroupDoNothing()
    {
        _service.Update([Always(""), new TemplateGroupRule { Group = null }]);
        _templates.ActiveGroupName.Should().Be("Default");

        _service.Update([Always("deleted")]);
        _templates.ActiveGroupName.Should().Be("Default");
    }

    [Fact]
    public void DefaultGroup_IsActiveWhileNoRuleMatchesAndOverridesManualSwitches()
    {
        _service.Update([WhenFlag("combat", "g1")], "g2");
        _templates.ActiveGroupName.Should().Be("Mining", "no rule matches, so the default group is active");

        _flags.Set("combat", true);
        _templates.ActiveGroupName.Should().Be("Combat");

        _templates.SetActiveGroup("g2");
        _templates.ActiveGroupName.Should().Be("Combat", "the rules decide, so a manual switch is undone");

        _flags.Set("combat", false);
        _templates.ActiveGroupName.Should().Be("Mining");

        _service.Update([WhenFlag("combat", "g1")], TelemetryTemplateService.DefaultGroupId);
        _templates.ActiveGroupName.Should().Be("Default", "the default can be the main templates");
    }

    [Fact]
    public void DefaultGroup_WorksWithoutRulesAndIsReadFromGlobalSettings()
    {
        _service.ApplyGlobalSettings(JObject.Parse("""{ "templateGroupRulesDefault": "g1" }""")).Should().BeNull();
        _templates.ActiveGroupName.Should().Be("Combat");

        _service.Update([], null);
        _templates.SetActiveGroup("g2");
        _templates.ActiveGroupName.Should().Be("Mining", "without a default group nothing is enforced");
    }

    [Fact]
    public void ApplyGlobalSettings_ReadsTheRulesAndSkipsMalformedEntries()
    {
        JObject settings = JObject.Parse("""
            {
              "templateGroupRules": [
                { "id": "r1", "match": "any", "group": "g2",
                  "conditions": [ { "fieldPath": "flag.mining", "op": "eq", "value": "true" } ] },
                "not a rule"
              ]
            }
            """);

        _service.ApplyGlobalSettings(settings).Should().BeNull();
        _service.GlobalSettingsLoaded.Should().BeTrue();

        _flags.Set("mining", true);
        _templates.ActiveGroupName.Should().Be("Mining");
    }
}
