namespace Neo3dEngine;

internal interface IInputProvider : IDisposable
{
    void Update();
    bool IsGetKey(ConsoleKey key);
    bool IsGetKey(int virtualKey);
    bool IsShift { get; }
    bool IsCtrl  { get; }
    bool IsAlt { get; }

    /// <summary>
    /// Called when <see cref="Input.IsPollingEnabled"/> changes. Providers that take over the terminal
    /// (raw mode, escape-sequence protocols) hand it back while suspended, so <c>Console.ReadKey</c> works again.
    /// </summary>
    void SetSuspended(bool suspended) { }
}