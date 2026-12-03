using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Logging;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     A named, reusable look: colors, image and flash interval. Rules refer to it by <see cref="Id" />, so renaming
///     a template or editing its look updates every rule that uses it.
/// </summary>
public sealed class TelemetryFormatTemplate
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;

    [JsonProperty("name")] public string? Name { get; set; }

    [JsonProperty("textColor")] public string? TextColor { get; set; }

    [JsonProperty("backgroundColor")] public string? BackgroundColor { get; set; }

    [JsonProperty("imagePath")] public string? ImagePath { get; set; }

    [JsonProperty("flashMs")] public int? FlashMs { get; set; }

    [JsonProperty("flashTarget")] public string? FlashTarget { get; set; }
}

/// <summary>
///     A named set of format templates (for example "Combat" or "Mining") that replaces the look of the templates
///     with the same name while it is the active group. Templates of the group without a counterpart of that name
///     among the main templates are not used.
/// </summary>
public sealed class TelemetryTemplateGroup
{
    [JsonProperty("id")] public string Id { get; set; } = string.Empty;

    [JsonProperty("name")] public string? Name { get; set; }

    [JsonProperty("templates")] public List<TelemetryFormatTemplate>? Templates { get; set; } = [];
}

/// <summary>
///     The look a rule ends up with after applying its template.
/// </summary>
public readonly record struct TelemetryRuleAppearance(
    string? TextColor, string? BackgroundColor, string? ImagePath, int? FlashMs, string? FlashTarget = null);

/// <summary>
///     Holds the format templates and template groups shared by all telemetry keys (stored in the Stream Deck
///     plugin's global settings) and resolves a rule's look: values set on the rule itself win, the template fills in
///     the rest. While a group is active, a rule's template is replaced by the template of that group with the same
///     name (matched ignoring case), so the same keys can take on another color scheme.
/// </summary>
public sealed class TelemetryTemplateService
{
    public const string GlobalSettingsKey = "formatTemplates";
    public const string GroupsGlobalSettingsKey = "templateGroups";
    public const string BackupFileName = "telemetry-format-templates.json";
    public const string GroupsBackupFileName = "telemetry-template-groups.json";
    public const string ActiveGroupFileName = "telemetry-active-template-group.json";

    /// <summary>Name shown while no group is active and the main templates are used.</summary>
    public const string DefaultGroupName = "Default";

    /// <summary>Id that group rules use for "no group": the main templates.</summary>
    public const string DefaultGroupId = "default";

    private readonly GlobalSettingsListBackup _backup;
    private readonly GlobalSettingsListBackup _groupsBackup;
    private readonly Func<string> _activeGroupPath;
    private readonly object _groupGate = new();

    private volatile IReadOnlyDictionary<string, TelemetryFormatTemplate> _byId =
        new Dictionary<string, TelemetryFormatTemplate>();

    private volatile IReadOnlyDictionary<string, TelemetryFormatTemplate>? _activeByName;
    private List<TelemetryTemplateGroup> _groups = [];
    private string _groupsSignature = "[]";
    private string? _activeGroupId;
    private bool _activeGroupLoaded;

    public TelemetryTemplateService() : this(DefaultBackupPath)
    {
    }

    // The group files go next to the template backup, so a test (or a different backup location) stays isolated.
    internal TelemetryTemplateService(Func<string> backupPath)
    {
        ArgumentNullException.ThrowIfNull(backupPath);
        _backup = new GlobalSettingsListBackup(GlobalSettingsKey, "format template(s)", backupPath);
        _groupsBackup = new GlobalSettingsListBackup(
            GroupsGlobalSettingsKey, "template group(s)", () => Sibling(backupPath, GroupsBackupFileName));
        _activeGroupPath = () => Sibling(backupPath, ActiveGroupFileName);
    }

    public event Action? Changed;

    public IReadOnlyCollection<TelemetryFormatTemplate> Templates => _byId.Values.ToList();

    public IReadOnlyList<TelemetryTemplateGroup> Groups
    {
        get
        {
            lock (_groupGate)
            {
                return [.. _groups];
            }
        }
    }

    /// <summary>The group whose templates are in use, or null when the main templates are used.</summary>
    public TelemetryTemplateGroup? ActiveGroup
    {
        get
        {
            lock (_groupGate)
            {
                EnsureActiveGroupLoadedLocked();
                return FindActiveLocked();
            }
        }
    }

    /// <summary>Name of the active group, <see cref="DefaultGroupName" /> when none is active.</summary>
    public string ActiveGroupName =>
        ActiveGroup is { } group && !string.IsNullOrWhiteSpace(group.Name) ? group.Name.Trim() : DefaultGroupName;

    /// <summary>
    ///     A copy outside the plugin folder, which Stream Deck replaces when the plugin is installed again.
    /// </summary>
    public static string DefaultBackupPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCStreamDeck", BackupFileName);

    /// <summary>
    ///     Applies the plugin's global settings. Templates and groups are also copied to <see cref="DefaultBackupPath" />
    ///     (and the files next to it); when the settings contain no such list at all (a fresh or reinstalled plugin)
    ///     the copy is restored instead. Returns the global settings to write back to Stream Deck after a restore,
    ///     otherwise null.
    /// </summary>
    public JObject? ApplyGlobalSettings(JObject? globalSettings)
    {
        JObject? restoredTemplates = _backup.Apply(globalSettings, settings => Update(Parse(settings)));
        JObject? restoredGroups = _groupsBackup.Apply(
            restoredTemplates ?? globalSettings, settings => UpdateGroups(ParseGroups(settings)));
        return restoredGroups ?? restoredTemplates;
    }

    /// <summary>Whether the global settings have been received and applied at least once.</summary>
    public bool GlobalSettingsLoaded => _backup.HasApplied;

    /// <summary>
    ///     Reads the templates from the plugin's global settings; invalid entries are ignored.
    /// </summary>
    public static IReadOnlyList<TelemetryFormatTemplate> Parse(JObject? globalSettings)
    {
        if (globalSettings?[GlobalSettingsKey] is not JArray array)
        {
            return [];
        }

        List<TelemetryFormatTemplate> result = [];
        foreach (JToken token in array)
        {
            try
            {
                if (token.ToObject<TelemetryFormatTemplate>() is { Id.Length: > 0 } template)
                {
                    result.Add(template);
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidCastException or FormatException)
            {
                // Skip a malformed entry rather than losing all templates.
            }
        }

        return result;
    }

    /// <summary>
    ///     Replaces the known templates and notifies listeners when something changed.
    /// </summary>
    public void Update(IEnumerable<TelemetryFormatTemplate>? templates)
    {
        Dictionary<string, TelemetryFormatTemplate> next = new(StringComparer.Ordinal);
        foreach (TelemetryFormatTemplate template in templates ?? [])
        {
            next[template.Id] = template;
        }

        IReadOnlyDictionary<string, TelemetryFormatTemplate> previous = _byId;
        _byId = next;

        if (!SameTemplates(previous, next))
        {
            Changed?.Invoke();
        }
    }

    public TelemetryRuleAppearance Resolve(TelemetryRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        TelemetryFormatTemplate? template =
            !string.IsNullOrWhiteSpace(rule.TemplateId) && _byId.TryGetValue(rule.TemplateId, out TelemetryFormatTemplate? found)
                ? found
                : null;

        if (template != null && NameKey(template.Name) is { } name &&
            _activeByName is { } active && active.TryGetValue(name, out TelemetryFormatTemplate? replacement))
        {
            template = replacement;
        }

        return new TelemetryRuleAppearance(
            FirstNonEmpty(rule.TextColor, template?.TextColor),
            FirstNonEmpty(rule.BackgroundColor, template?.BackgroundColor),
            FirstNonEmpty(rule.ImagePath, template?.ImagePath),
            rule.FlashMs is > 0 ? rule.FlashMs : template?.FlashMs,
            FirstNonEmpty(rule.FlashTarget, template?.FlashTarget));
    }

    /// <summary>
    ///     Reads the template groups from the plugin's global settings; invalid entries are ignored.
    /// </summary>
    public static IReadOnlyList<TelemetryTemplateGroup> ParseGroups(JObject? globalSettings)
    {
        if (globalSettings?[GroupsGlobalSettingsKey] is not JArray array)
        {
            return [];
        }

        List<TelemetryTemplateGroup> result = [];
        foreach (JToken token in array)
        {
            try
            {
                if (token.ToObject<TelemetryTemplateGroup>() is { Id.Length: > 0 } group)
                {
                    group.Templates = group.Templates?.Where(t => t != null).ToList() ?? [];
                    result.Add(group);
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidCastException or FormatException)
            {
                // Skip a malformed entry rather than losing all groups.
            }
        }

        return result;
    }

    /// <summary>
    ///     Replaces the known template groups and notifies listeners when something changed. The active group stays
    ///     active while it exists.
    /// </summary>
    public void UpdateGroups(IEnumerable<TelemetryTemplateGroup>? groups)
    {
        Dictionary<string, TelemetryTemplateGroup> next = new(StringComparer.Ordinal);
        foreach (TelemetryTemplateGroup group in groups ?? [])
        {
            next[group.Id] = group;
        }

        string signature = JsonConvert.SerializeObject(next.Values);
        lock (_groupGate)
        {
            EnsureActiveGroupLoadedLocked();
            if (signature == _groupsSignature)
            {
                return;
            }

            _groups = [.. next.Values];
            _groupsSignature = signature;
            RebuildActiveLocked();
        }

        Changed?.Invoke();
    }

    /// <summary>
    ///     Makes the next (<paramref name="direction" /> above 0) or previous group active; the main templates
    ///     (<see cref="DefaultGroupName" />) come before the first group and after the last one. The choice is kept
    ///     in a file next to the template backup. Returns whether another group became active.
    /// </summary>
    public bool SelectGroup(int direction)
    {
        lock (_groupGate)
        {
            EnsureActiveGroupLoadedLocked();
            if (direction == 0 || _groups.Count == 0)
            {
                return false;
            }

            int count = _groups.Count + 1;
            int current = FindActiveLocked() is { } active ? _groups.IndexOf(active) + 1 : 0;
            int next = (((current + Math.Sign(direction)) % count) + count) % count;
            _activeGroupId = next == 0 ? null : _groups[next - 1].Id;
            RebuildActiveLocked();
            SaveActiveGroupLocked();
        }

        Changed?.Invoke();
        return true;
    }

    /// <summary>
    ///     Makes the group with this id active, or the main templates for <see cref="DefaultGroupId" />. Unknown ids
    ///     (for example a deleted group) change nothing. The choice is kept like <see cref="SelectGroup" />. Returns
    ///     whether another group became active.
    /// </summary>
    public bool SetActiveGroup(string? groupId)
    {
        lock (_groupGate)
        {
            EnsureActiveGroupLoadedLocked();

            string? target;
            if (groupId == DefaultGroupId)
            {
                target = null;
            }
            else if (!string.IsNullOrWhiteSpace(groupId) && _groups.Any(g => g.Id == groupId))
            {
                target = groupId;
            }
            else
            {
                return false;
            }

            if (target == FindActiveLocked()?.Id)
            {
                return false;
            }

            _activeGroupId = target;
            RebuildActiveLocked();
            SaveActiveGroupLocked();
        }

        Changed?.Invoke();
        return true;
    }

    private TelemetryTemplateGroup? FindActiveLocked() =>
        _activeGroupId == null ? null : _groups.FirstOrDefault(g => g.Id == _activeGroupId);

    private void RebuildActiveLocked()
    {
        if (FindActiveLocked() is not { } group)
        {
            _activeByName = null;
            return;
        }

        Dictionary<string, TelemetryFormatTemplate> byName = new(StringComparer.OrdinalIgnoreCase);
        foreach (TelemetryFormatTemplate template in group.Templates ?? [])
        {
            if (NameKey(template.Name) is { } name)
            {
                byName[name] = template;
            }
        }

        _activeByName = byName;
    }

    // The active group is read when the groups are first needed, so a service that never sees groups touches no file.
    private void EnsureActiveGroupLoadedLocked()
    {
        if (_activeGroupLoaded)
        {
            return;
        }

        _activeGroupLoaded = true;
        try
        {
            string path = _activeGroupPath();
            if (File.Exists(path) && JObject.Parse(File.ReadAllText(path))["groupId"] is { Type: JTokenType.String } id)
            {
                _activeGroupId = id.Value<string>();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Warn($"[{nameof(TelemetryTemplateService)}] Cannot read the active template group: {ex.Message}");
        }
    }

    private void SaveActiveGroupLocked()
    {
        try
        {
            string path = _activeGroupPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temp = path + ".tmp";
            File.WriteAllText(temp, new JObject { ["groupId"] = _activeGroupId }.ToString(Formatting.Indented));
            File.Move(temp, path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Log.Warn($"[{nameof(TelemetryTemplateService)}] Cannot save the active template group: {ex.Message}");
        }
    }

    private static string Sibling(Func<string> path, string fileName) =>
        Path.Combine(Path.GetDirectoryName(path()) ?? string.Empty, fileName);

    private static string? NameKey(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static string? FirstNonEmpty(string? first, string? second) =>
        !string.IsNullOrWhiteSpace(first) ? first : string.IsNullOrWhiteSpace(second) ? null : second;

    private static bool SameTemplates(
        IReadOnlyDictionary<string, TelemetryFormatTemplate> a, Dictionary<string, TelemetryFormatTemplate> b) =>
        a.Count == b.Count && a.All(pair =>
            b.TryGetValue(pair.Key, out TelemetryFormatTemplate? other) &&
            pair.Value.Name == other.Name &&
            pair.Value.TextColor == other.TextColor && pair.Value.BackgroundColor == other.BackgroundColor &&
            pair.Value.ImagePath == other.ImagePath && pair.Value.FlashMs == other.FlashMs &&
            pair.Value.FlashTarget == other.FlashTarget);
}
