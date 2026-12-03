using Newtonsoft.Json.Linq;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     The plugin's global settings hold the lists shared by all telemetry keys (format templates, template groups,
///     flags and the rules that activate template groups).
/// </summary>
public static class TelemetryGlobalSettings
{
    /// <summary>
    ///     Hands the global settings to the template, flag and group rule services. Returns the settings to write back
    ///     to Stream Deck when any list had to be restored from its backup, otherwise null.
    /// </summary>
    public static JObject? Apply(
        TelemetryTemplateService templates, TelemetryFlagService flags, JObject? settings, TemplateGroupRuleService? groupRules = null)
    {
        ArgumentNullException.ThrowIfNull(templates);
        ArgumentNullException.ThrowIfNull(flags);

        JObject? restoredTemplates = templates.ApplyGlobalSettings(settings);
        JObject? restoredFlags = flags.ApplyGlobalSettings(restoredTemplates ?? settings);
        JObject? restoredRules = groupRules?.ApplyGlobalSettings(restoredFlags ?? restoredTemplates ?? settings);
        return restoredRules ?? restoredFlags ?? restoredTemplates;
    }
}
