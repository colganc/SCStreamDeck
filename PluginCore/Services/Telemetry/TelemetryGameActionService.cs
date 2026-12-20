using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using SCStreamDeck.Logging;
using Sc.Game.Telemetry.V1;

namespace SCStreamDeck.Services.Telemetry;

/// <summary>
///     Calls the game's local telemetry API to list and trigger game actions.
/// </summary>
public sealed class TelemetryGameActionService : IDisposable
{
    private static readonly Marshaller<ListTriggerableActionsRequest> s_listRequest =
        Marshallers.Create<ListTriggerableActionsRequest>(request => request.ToByteArray(),
            bytes => ListTriggerableActionsRequest.Parser.ParseFrom(bytes));
    private static readonly Marshaller<ListTriggerableActionsResponse> s_listResponse =
        Marshallers.Create<ListTriggerableActionsResponse>(response => response.ToByteArray(),
            bytes => ListTriggerableActionsResponse.Parser.ParseFrom(bytes));
    private static readonly Marshaller<TriggerGameActionRequest> s_triggerRequest =
        Marshallers.Create<TriggerGameActionRequest>(request => request.ToByteArray(),
            bytes => TriggerGameActionRequest.Parser.ParseFrom(bytes));
    private static readonly Marshaller<TriggerGameActionResponse> s_triggerResponse =
        Marshallers.Create<TriggerGameActionResponse>(response => response.ToByteArray(),
            bytes => TriggerGameActionResponse.Parser.ParseFrom(bytes));

    private static readonly Method<ListTriggerableActionsRequest, ListTriggerableActionsResponse> s_listActions =
        new(MethodType.Unary, TelemetrySchema.ServiceFullName, "ListTriggerableActions", s_listRequest, s_listResponse);
    private static readonly Method<TriggerGameActionRequest, TriggerGameActionResponse> s_triggerAction =
        new(MethodType.Unary, TelemetrySchema.ServiceFullName, "TriggerGameAction", s_triggerRequest, s_triggerResponse);

    public const int MaxHoldMs = 10_000;

    private readonly GrpcChannel _channel;
    private readonly CallInvoker _callInvoker;
    private readonly TelemetryPassphraseSettings _passphrases;

    public TelemetryGameActionService(TelemetryPassphraseSettings passphrases)
    {
        _passphrases = passphrases ?? throw new ArgumentNullException(nameof(passphrases));
        _channel = GrpcChannel.ForAddress(GrpcTelemetryStreamSource.DefaultAddress);
        _callInvoker = _channel.CreateCallInvoker();
    }

    public void Dispose() => _channel.Dispose();

    public async Task<IReadOnlyList<TriggerableAction>> ListTriggerableActionsAsync(
        CancellationToken cancellationToken = default)
    {
        using AsyncUnaryCall<ListTriggerableActionsResponse> call = _callInvoker.AsyncUnaryCall(
            s_listActions,
            null,
            new CallOptions(
                headers: GrpcTelemetryStreamSource.CreateHeaders(_passphrases.Passphrase),
                deadline: DateTime.UtcNow.AddSeconds(5),
                cancellationToken: cancellationToken),
            new ListTriggerableActionsRequest());

        ListTriggerableActionsResponse response = await call.ResponseAsync.ConfigureAwait(false);
        return response.Actions;
    }

    public async Task<bool> TriggerGameActionAsync(
        string actionName,
        int? holdMs = null,
        CancellationToken cancellationToken = default)
    {
        TriggerGameActionRequest request = BuildRequest(actionName, holdMs);

        using AsyncUnaryCall<TriggerGameActionResponse> call = _callInvoker.AsyncUnaryCall(
            s_triggerAction,
            null,
            new CallOptions(
                headers: GrpcTelemetryStreamSource.CreateHeaders(_passphrases.Passphrase),
                deadline: DateTime.UtcNow.AddSeconds(5),
                cancellationToken: cancellationToken),
            request);

        TriggerGameActionResponse response = await call.ResponseAsync.ConfigureAwait(false);
        if (response.Status == TriggerGameActionStatus.Ok)
        {
            Log.Debug($"[{nameof(TelemetryGameActionService)}] Triggered '{request.ActionName}'.");
            return true;
        }

        Log.Warn($"[{nameof(TelemetryGameActionService)}] Could not trigger '{request.ActionName}': {response.Status} {response.Message}".TrimEnd());
        return false;
    }

    internal static TriggerGameActionRequest BuildRequest(string actionName, int? holdMs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionName);
        if (holdMs is < 0 or > MaxHoldMs)
        {
            throw new ArgumentOutOfRangeException(nameof(holdMs), $"Hold duration must be between 0 and {MaxHoldMs} ms.");
        }

        TriggerGameActionRequest request = new() { ActionName = actionName.Trim() };
        if (holdMs is > 0)
        {
            request.HoldMs = (uint)holdMs.Value;
        }

        return request;
    }
}
