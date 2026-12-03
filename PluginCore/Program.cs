using BarRaider.SdTools;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Services.Core;

namespace SCStreamDeck;

internal static class Program
{
    private static void Main(string[] args)
    {
        Log.Initialize((level, message) =>
        {
            TracingLevel tracingLevel = level switch
            {
                Log.Level.Debug => TracingLevel.DEBUG,
                Log.Level.Info => TracingLevel.INFO,
                Log.Level.Warn => TracingLevel.WARN,
                Log.Level.Error => TracingLevel.ERROR,
                _ => TracingLevel.INFO
            };

            Logger.Instance.LogMessage(tracingLevel, message);
        });

        // Uncomment this line of code to allow for debugging
        //while (!System.Diagnostics.Debugger.IsAttached) { System.Threading.Thread.Sleep(100); }

        // Initialize DI container, then connect to Stream Deck right away. Stream Deck stops a plugin that does not
        // register within about 30 seconds, and the first initialization after an install regenerates the keybindings
        // from the game files, which can take that long. Keys react to the keybindings once they are loaded
        // (KeybindingsStateChanged), and only use them when pressed.
        ServiceConfiguration.BuildAndInitialize();
        InitializationService initService = ServiceLocator.GetService<InitializationService>();

        _ = Task.Run(async () =>
        {
            try
            {
                InitializationResult result = await initService.EnsureInitializedAsync().ConfigureAwait(false);

                if (!result.IsSuccess)
                {
                    Log.Warn($"[Program] Pre-initialization failed: {result.ErrorMessage}");
                }
            }
            catch (Exception ex)
            {
                Log.Err($"[Program] Pre-initialization exception: {ex.Message}", ex);
            }
        });

        SDWrapper.Run(args);
    }
}
