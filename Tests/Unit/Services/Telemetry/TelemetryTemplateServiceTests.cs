using FluentAssertions;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryTemplateServiceTests
{
    private static TelemetryFormatTemplate Warning() => new()
    {
        Id = "t1", Name = "warning", TextColor = "#FFFF00", BackgroundColor = "#AA0000", ImagePath = "warn.png", FlashMs = 500
    };

    private static TelemetryTemplateGroup Group(string id, string name, params TelemetryFormatTemplate[] templates) =>
        new() { Id = id, Name = name, Templates = [.. templates] };

    private static string TempBackupPath() =>
        Path.Combine(Path.GetTempPath(), $"templates-{Guid.NewGuid():N}", TelemetryTemplateService.BackupFileName);

    [Fact]
    public void Resolve_ActiveGroupReplacesTemplatesWithTheSameNameAndLeavesTheOthers()
    {
        string path = TempBackupPath();
        try
        {
            TelemetryTemplateService service = new(() => path);
            service.Update([Warning(), new TelemetryFormatTemplate { Id = "t2", Name = "calm", TextColor = "#00FF00" }]);
            service.UpdateGroups([Group("g1", "Dark", new TelemetryFormatTemplate { Id = "x", Name = " WARNING ", TextColor = "#880000" })]);
            TelemetryRule warning = new() { TemplateId = "t1" };

            service.Resolve(warning).TextColor.Should().Be("#FFFF00", "no group is active yet");

            service.SelectGroup(1).Should().BeTrue();

            TelemetryRuleAppearance look = service.Resolve(warning);
            look.TextColor.Should().Be("#880000");
            look.BackgroundColor.Should().BeNull("the group's template replaces the main one completely");
            service.Resolve(new TelemetryRule { TemplateId = "t2" }).TextColor.Should().Be("#00FF00");
            service.Resolve(new TelemetryRule { TemplateId = "t1", TextColor = "#123456" }).TextColor.Should().Be("#123456");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void SelectGroup_CyclesThroughTheMainTemplatesAndEveryGroupAndNotifies()
    {
        string path = TempBackupPath();
        try
        {
            TelemetryTemplateService service = new(() => path);
            service.SelectGroup(1).Should().BeFalse("there are no groups");
            service.UpdateGroups([Group("g1", "Combat"), Group("g2", "Mining")]);
            int changes = 0;
            service.Changed += () => changes++;

            service.ActiveGroupName.Should().Be("Default");
            service.SelectGroup(1);
            service.ActiveGroupName.Should().Be("Combat");
            service.SelectGroup(1);
            service.ActiveGroupName.Should().Be("Mining");
            service.SelectGroup(1);
            service.ActiveGroupName.Should().Be("Default");
            service.SelectGroup(-1);
            service.ActiveGroupName.Should().Be("Mining");

            changes.Should().Be(4);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void SetActiveGroup_PicksAGroupOrTheMainTemplatesAndIgnoresUnknownIds()
    {
        string path = TempBackupPath();
        try
        {
            TelemetryTemplateService service = new(() => path);
            service.UpdateGroups([Group("g1", "Combat"), Group("g2", "Mining")]);
            int changes = 0;
            service.Changed += () => changes++;

            service.SetActiveGroup("g2").Should().BeTrue();
            service.ActiveGroupName.Should().Be("Mining");
            service.SetActiveGroup("g2").Should().BeFalse("it is already active");
            service.SetActiveGroup("deleted").Should().BeFalse();
            service.SetActiveGroup("").Should().BeFalse();
            service.SetActiveGroup(null).Should().BeFalse();
            service.ActiveGroupName.Should().Be("Mining");

            service.SetActiveGroup(TelemetryTemplateService.DefaultGroupId).Should().BeTrue();
            service.ActiveGroupName.Should().Be("Default");
            service.SetActiveGroup(TelemetryTemplateService.DefaultGroupId).Should().BeFalse();
            changes.Should().Be(2);

            service.SetActiveGroup("g1");
            TelemetryTemplateService restarted = new(() => path);
            restarted.UpdateGroups([Group("g1", "Combat"), Group("g2", "Mining")]);
            restarted.ActiveGroupName.Should().Be("Combat", "the choice is kept across restarts");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void ActiveGroup_IsKeptAcrossRestartsAndDroppedWhenTheGroupIsDeleted()
    {
        string path = TempBackupPath();
        try
        {
            TelemetryTemplateService first = new(() => path);
            first.UpdateGroups([Group("g1", "Combat"), Group("g2", "Mining")]);
            first.SelectGroup(1);
            first.SelectGroup(1);

            TelemetryTemplateService restarted = new(() => path);
            restarted.UpdateGroups([Group("g1", "Combat"), Group("g2", "Mining")]);
            restarted.ActiveGroupName.Should().Be("Mining");

            restarted.UpdateGroups([Group("g1", "Combat")]);
            restarted.ActiveGroupName.Should().Be("Default");
            restarted.Resolve(new TelemetryRule { TemplateId = "none" }).Should().Be(default(TelemetryRuleAppearance));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void ParseGroups_ReadsGroupsAndSkipsEntriesWithoutAnId()
    {
        JObject settings = JObject.Parse("""
            {
              "templateGroups": [
                { "id": "g1", "name": "Combat", "templates": [ { "id": "a", "name": "warning", "textColor": "#FF0000" } ] },
                { "name": "no id" },
                { "id": "g2", "name": "Empty", "templates": null }
              ]
            }
            """);

        IReadOnlyList<TelemetryTemplateGroup> groups = TelemetryTemplateService.ParseGroups(settings);

        groups.Select(g => g.Id).Should().Equal("g1", "g2");
        groups[0].Templates.Should().ContainSingle().Which.TextColor.Should().Be("#FF0000");
        groups[1].Templates.Should().BeEmpty();
        TelemetryTemplateService.ParseGroups(null).Should().BeEmpty();
    }

    [Fact]
    public void ApplyGlobalSettings_RestoresTemplateGroupsWhenStreamDeckLostThem()
    {
        string path = TempBackupPath();
        try
        {
            new TelemetryTemplateService(() => path).ApplyGlobalSettings(JObject.Parse(
                """{ "templateGroups": [ { "id": "g1", "name": "Combat", "templates": [] } ] }"""));

            TelemetryTemplateService reinstalled = new(() => path);
            JObject? toWrite = reinstalled.ApplyGlobalSettings(new JObject());

            TelemetryTemplateService.ParseGroups(toWrite).Select(g => g.Id).Should().Equal("g1");
            reinstalled.Groups.Should().ContainSingle().Which.Name.Should().Be("Combat");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void Resolve_FillsInWhatTheRuleDoesNotSet()
    {
        TelemetryTemplateService service = new();
        service.Update([Warning()]);

        TelemetryRuleAppearance look = service.Resolve(new TelemetryRule { TemplateId = "t1" });

        look.Should().Be(new TelemetryRuleAppearance("#FFFF00", "#AA0000", "warn.png", 500));
    }

    [Fact]
    public void Resolve_FlashTargetComesFromTheTemplateUnlessTheRuleSetsOne()
    {
        TelemetryTemplateService service = new();
        TelemetryFormatTemplate template = Warning();
        template.FlashTarget = "background";
        service.Update([template]);

        service.Resolve(new TelemetryRule { TemplateId = "t1" }).FlashTarget.Should().Be("background");
        service.Resolve(new TelemetryRule { TemplateId = "t1", FlashTarget = "text" }).FlashTarget.Should().Be("text");
    }

    [Fact]
    public void Resolve_RuleValuesOverrideTheTemplate()
    {
        TelemetryTemplateService service = new();
        service.Update([Warning()]);

        TelemetryRuleAppearance look = service.Resolve(new TelemetryRule
        {
            TemplateId = "t1", TextColor = "#00FF00", FlashMs = 1000, ImagePath = " "
        });

        look.TextColor.Should().Be("#00FF00");
        look.FlashMs.Should().Be(1000);
        look.ImagePath.Should().Be("warn.png"); // blank on the rule means "not set"
        look.BackgroundColor.Should().Be("#AA0000");
    }

    [Fact]
    public void Resolve_WithoutAKnownTemplateUsesTheRuleOnly()
    {
        TelemetryTemplateService service = new();
        TelemetryRule rule = new() { TemplateId = "gone", TextColor = "#123456" };

        service.Resolve(rule).Should().Be(new TelemetryRuleAppearance("#123456", null, null, null));

        service.Update([Warning()]);
        service.Update([]); // deleted again
        service.Resolve(new TelemetryRule { TemplateId = "t1" }).Should().Be(default(TelemetryRuleAppearance));
    }

    [Fact]
    public void Update_NotifiesOnlyWhenTheLookChanges()
    {
        TelemetryTemplateService service = new();
        int changes = 0;
        service.Changed += () => changes++;

        service.Update([Warning()]);
        service.Update([Warning()]); // same content
        TelemetryFormatTemplate edited = Warning();
        edited.TextColor = "#FFFFFF";
        service.Update([edited]);

        changes.Should().Be(2);
    }

    [Fact]
    public void Parse_ReadsTemplatesFromGlobalSettingsAndSkipsInvalidEntries()
    {
        JObject settings = JObject.Parse("""
            {
              "other": 1,
              "formatTemplates": [
                { "id": "a", "name": "warning", "textColor": "#FF0000", "flashMs": 750 },
                { "name": "no id" },
                { "id": "b", "flashMs": "not a number" },
                { "id": "c", "name": "plain" }
              ]
            }
            """);

        IReadOnlyList<TelemetryFormatTemplate> templates = TelemetryTemplateService.Parse(settings);

        templates.Select(t => t.Id).Should().Equal("a", "c");
        templates[0].FlashMs.Should().Be(750);
        TelemetryTemplateService.Parse(null).Should().BeEmpty();
        TelemetryTemplateService.Parse(new JObject()).Should().BeEmpty();
    }

    [Fact]
    public void ApplyGlobalSettings_KeepsACopyAndRestoresItWhenStreamDeckLostTheTemplates()
    {
        string path = Path.Combine(Path.GetTempPath(), $"templates-{Guid.NewGuid():N}", TelemetryTemplateService.BackupFileName);
        try
        {
            TelemetryTemplateService first = new(() => path);
            JObject withTemplates = JObject.Parse("""{ "formatTemplates": [ { "id": "a", "name": "warning", "flashMs": 750 } ] }""");
            first.ApplyGlobalSettings(withTemplates).Should().BeNull();
            File.Exists(path).Should().BeTrue();

            // After reinstalling the plugin the global settings are empty.
            TelemetryTemplateService reinstalled = new(() => path);
            JObject? toWrite = reinstalled.ApplyGlobalSettings(new JObject());

            toWrite.Should().NotBeNull();
            TelemetryTemplateService.Parse(toWrite).Select(t => t.Id).Should().Equal("a");
            reinstalled.Templates.Should().ContainSingle().Which.FlashMs.Should().Be(750);
            reinstalled.ApplyGlobalSettings(new JObject()).Should().BeNull("a restore is attempted only once");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void ApplyGlobalSettings_DoesNotRewriteTheBackupWhileTheTemplatesAreUnchanged()
    {
        string path = Path.Combine(Path.GetTempPath(), $"templates-{Guid.NewGuid():N}", TelemetryTemplateService.BackupFileName);
        try
        {
            TelemetryTemplateService service = new(() => path);
            service.ApplyGlobalSettings(JObject.Parse("""{ "formatTemplates": [ { "id": "a" } ] }"""));
            DateTime marker = new(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, marker);

            service.ApplyGlobalSettings(JObject.Parse("""{ "formatTemplates": [ { "id": "a" } ] }"""));
            File.GetLastWriteTimeUtc(path).Should().Be(marker);

            service.ApplyGlobalSettings(JObject.Parse("""{ "formatTemplates": [ { "id": "a" }, { "id": "b" } ] }"""));
            File.GetLastWriteTimeUtc(path).Should().NotBe(marker);
            File.ReadAllText(path).Should().Contain("\"b\"");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void GlobalSettingsLoaded_IsSetOnceTheGlobalSettingsWereApplied()
    {
        string path = Path.Combine(Path.GetTempPath(), $"templates-{Guid.NewGuid():N}", TelemetryTemplateService.BackupFileName);
        try
        {
            TelemetryTemplateService service = new(() => path);
            service.GlobalSettingsLoaded.Should().BeFalse();

            service.ApplyGlobalSettings(new JObject());

            service.GlobalSettingsLoaded.Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(Path.GetDirectoryName(path)!))
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }
    }

    [Fact]
    public void ApplyGlobalSettings_DoesNotRestoreAfterTheUserDeletedAllTemplates()
    {
        string path = Path.Combine(Path.GetTempPath(), $"templates-{Guid.NewGuid():N}", TelemetryTemplateService.BackupFileName);
        try
        {
            TelemetryTemplateService service = new(() => path);
            service.ApplyGlobalSettings(JObject.Parse("""{ "formatTemplates": [ { "id": "a" } ] }"""));
            service.ApplyGlobalSettings(JObject.Parse("""{ "formatTemplates": [] }""")).Should().BeNull();

            new TelemetryTemplateService(() => path).ApplyGlobalSettings(new JObject()).Should().BeNull();
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }
}
