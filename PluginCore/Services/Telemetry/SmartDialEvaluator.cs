namespace SCStreamDeck.Services.Telemetry;

public sealed record SmartDialPanelEvaluation(TelemetryDisplaySettings Settings, TelemetryEvaluation Evaluation);

public sealed class SmartDialEvaluator : ITelemetryKeyEvaluator
{
    private readonly RuleKeyEvaluator[] _evaluators = [new(true), new(true), new(true)];
    private SmartDialPanelEvaluation[] _panels =
    [
        new(new TelemetryDisplaySettings(), default),
        new(new TelemetryDisplaySettings(), default),
        new(new TelemetryDisplaySettings(), default)
    ];

    public SmartDialPanelEvaluation GetPanel(int index) => Volatile.Read(ref _panels)[index];

    public TelemetryEvaluation Evaluate(
        TelemetryDisplaySettings display, TelemetrySnapshot? snapshot, TelemetrySchema schema, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(display);
        ArgumentNullException.ThrowIfNull(schema);

        SmartDialPanels panels = display.SmartDialPanels ?? new SmartDialPanels();
        TelemetryDisplaySettings[] settings = [panels.Left, panels.Center, panels.Right];
        SmartDialPanelEvaluation[] evaluations = new SmartDialPanelEvaluation[settings.Length];
        for (int i = 0; i < settings.Length; i++)
        {
            TelemetryDisplaySettings panelSettings = settings[i] ?? new TelemetryDisplaySettings();
            TelemetryEvaluation evaluation = _evaluators[i].Evaluate(panelSettings, snapshot, schema, nowUtc);
            evaluations[i] = new SmartDialPanelEvaluation(panelSettings, evaluation);
        }

        Volatile.Write(ref _panels, evaluations);
        return evaluations[1].Evaluation;
    }
}
