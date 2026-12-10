namespace Neo3dEngine.Network;

/// <summary>
/// Diagnostics of the network library. It doesn't reference the engine, so it only raises events; the game
/// forwards them to its log, e.g. <c>NetworkLog.Message += (isError, text, ex) => ...</c>.
/// Handlers may be called from network threads.
/// </summary>
public static class NetworkLog
{
    /// <summary>(isError, message, exception or null).</summary>
    public static event Action<bool, string, Exception?>? Message;

    internal static void Info(string message) => Message?.Invoke(false, message, null);

    internal static void Error(string message, Exception? exception = null) => Message?.Invoke(true, message, exception);
}
