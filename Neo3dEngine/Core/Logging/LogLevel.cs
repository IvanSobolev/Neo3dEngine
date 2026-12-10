namespace Neo3dEngine;

/// <summary>Severity of a <see cref="Log"/> message, lowest first. <see cref="None"/> turns logging off.</summary>
public enum LogLevel
{
    /// <summary>Very chatty details (per-frame values, every packet).</summary>
    Trace,
    /// <summary>Diagnostics useful while hunting a bug (sizes, timings, chosen code paths).</summary>
    Debug,
    /// <summary>Normal milestones: startup, scene switches, connections, loaded assets.</summary>
    Info,
    /// <summary>Something went wrong but the engine carried on (fallbacks, missing optional files).</summary>
    Warning,
    /// <summary>An operation failed.</summary>
    Error,
    /// <summary>The process is about to die (unhandled exception).</summary>
    Fatal,
    /// <summary>Not a message level: as <see cref="Log.MinLevel"/> it disables the log.</summary>
    None,
}
