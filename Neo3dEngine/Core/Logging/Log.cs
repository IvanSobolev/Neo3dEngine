using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Neo3dEngine;

/// <summary>
/// File log, thread-safe. A normal run records only <see cref="LogLevel.Warning"/> and worse, and creates no file
/// until there is something to write. A verbose run is turned on with the <c>NEO3D_LOG</c> environment variable or
/// with <see cref="Configure"/> on the command line: <c>--log</c> (= debug) or <c>--log=trace|debug|info|warning|error|none</c>,
/// <c>--log-dir=path</c>.
/// <para>
/// Files: <c>logs/neo3d_yyyy-MM-dd_HH-mm-ss.log</c> next to the executable, one per run, the newest
/// <see cref="MaxFiles"/> kept. Unhandled exceptions (any thread) and unobserved task exceptions are logged as fatal.
/// </para>
/// <para>
/// The console belongs to the renderer, so nothing is echoed there. In hot paths (per pixel, per frame) guard
/// formatting with <see cref="IsEnabled"/>: <c>if (Log.IsEnabled(LogLevel.Trace)) Log.Trace($"...")</c>.
/// </para>
/// </summary>
public static class Log
{
    public const string EnvironmentVariable = "NEO3D_LOG";
    private const string LoggedKey = "Neo3dEngine.Log.Logged";

    private static readonly object Sync = new();
    private static StreamWriter? _writer;
    private static Timer? _flushTimer;
    private static bool _openFailed;
    private static volatile LogLevel _minLevel = LogLevel.Warning;

    /// <summary>Messages below this level are dropped. Default <see cref="LogLevel.Warning"/>.</summary>
    public static LogLevel MinLevel
    {
        get => _minLevel;
        set => _minLevel = value;
    }

    /// <summary>Folder of the log files. Change it before the first message is written.</summary>
    public static string Directory { get; set; } = Path.Combine(AppContext.BaseDirectory, "logs");

    /// <summary>How many log files to keep; older ones are deleted when a new file is opened.</summary>
    public static int MaxFiles { get; set; } = 10;

    /// <summary>Path of this run's log file, or null while nothing has been written.</summary>
    public static string? FilePath { get; private set; }

    static Log()
    {
        string? fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment) && TryParseLevel(fromEnvironment, out var level))
            _minLevel = level;

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                if (!ex.Data.Contains(LoggedKey)) Fatal("Unhandled exception", ex, "AppDomain");
            }
            else Fatal($"Unhandled non-exception object: {e.ExceptionObject}", null, "AppDomain");
            Shutdown();
        };
        TaskScheduler.UnobservedTaskException += (_, e) => Error("Unobserved task exception", e.Exception, "TaskScheduler");
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Shutdown();
    }

    /// <summary>
    /// Reads the log switches (<c>--log</c>, <c>--log=level</c>, <c>--log-dir=path</c>) from the command line;
    /// they win over <c>NEO3D_LOG</c>. Returns the remaining arguments for the game.
    /// </summary>
    public static string[] Configure(string[] args)
    {
        var rest = new List<string>(args.Length);
        foreach (string arg in args)
        {
            if (arg.Equals("--log", StringComparison.OrdinalIgnoreCase) || arg.Equals("--verbose", StringComparison.OrdinalIgnoreCase))
            {
                MinLevel = LogLevel.Debug;
            }
            else if (arg.StartsWith("--log=", StringComparison.OrdinalIgnoreCase))
            {
                string value = arg["--log=".Length..];
                if (TryParseLevel(value, out var level)) MinLevel = level;
                else Warning($"Unknown log level '{value}', keeping {MinLevel}.");
            }
            else if (arg.StartsWith("--log-dir=", StringComparison.OrdinalIgnoreCase))
            {
                Directory = Path.GetFullPath(arg["--log-dir=".Length..]);
            }
            else
            {
                rest.Add(arg);
            }
        }
        return rest.ToArray();
    }

    public static bool TryParseLevel(string text, out LogLevel level)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "trace" or "all": level = LogLevel.Trace; return true;
            case "debug" or "1" or "true" or "on": level = LogLevel.Debug; return true;
            case "info": level = LogLevel.Info; return true;
            case "warning" or "warn": level = LogLevel.Warning; return true;
            case "error": level = LogLevel.Error; return true;
            case "fatal": level = LogLevel.Fatal; return true;
            case "none" or "off" or "0" or "false": level = LogLevel.None; return true;
            default: level = LogLevel.Warning; return false;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsEnabled(LogLevel level) => level >= _minLevel && level != LogLevel.None;

    public static void Trace(string message, [CallerFilePath] string source = "") => Write(LogLevel.Trace, message, null, source);
    public static void Debug(string message, [CallerFilePath] string source = "") => Write(LogLevel.Debug, message, null, source);
    public static void Info(string message, [CallerFilePath] string source = "") => Write(LogLevel.Info, message, null, source);
    public static void Warning(string message, Exception? exception = null, [CallerFilePath] string source = "") => Write(LogLevel.Warning, message, exception, source);
    public static void Error(string message, Exception? exception = null, [CallerFilePath] string source = "") => Write(LogLevel.Error, message, exception, source);
    public static void Fatal(string message, Exception? exception = null, [CallerFilePath] string source = "") => Write(LogLevel.Fatal, message, exception, source);

    /// <summary>
    /// Writes one entry. <paramref name="source"/> is a file path (from <c>[CallerFilePath]</c>, shortened to the
    /// file name) or any tag such as <c>"Network"</c>.
    /// </summary>
    public static void Write(LogLevel level, string message, Exception? exception = null, string source = "")
    {
        if (!IsEnabled(level)) return;

        if (level == LogLevel.Fatal && exception != null)
        {
            // Rethrown after logging (Frame.MainLoop): the unhandled-exception hook then skips it.
            try { exception.Data[LoggedKey] = true; }
            catch (Exception e) when (e is NotSupportedException or ArgumentException) { }
        }

        var line = new StringBuilder(96 + message.Length);
        line.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(' ').Append(LevelTag(level))
            .Append(" [").Append(SourceName(source)).Append(']')
            .Append(" (T").Append(Environment.CurrentManagedThreadId).Append(") ")
            .Append(message);
        if (exception != null)
            line.AppendLine().Append("    ").Append(exception.ToString().Replace("\n", "\n    "));

        lock (Sync)
        {
            if (!EnsureOpen()) return;
            try
            {
                _writer!.WriteLine(line);
                if (level >= LogLevel.Warning) _writer.Flush();   // problems reach the disk even if the process dies
            }
            catch (IOException)
            {
                // Disk full or file gone: logging must never take the game down.
            }
        }
    }

    /// <summary>Writes buffered entries to disk.</summary>
    public static void Flush()
    {
        lock (Sync)
        {
            try { _writer?.Flush(); }
            catch (IOException) { }
        }
    }

    private static void Shutdown()
    {
        lock (Sync)
        {
            if (_writer == null) return;
            _flushTimer?.Dispose();
            _flushTimer = null;
            try
            {
                _writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} ===== log closed =====");
                _writer.Dispose();
            }
            catch (IOException) { }
            _writer = null;
        }
    }

    private static bool EnsureOpen()
    {
        if (_writer != null) return true;
        if (_openFailed) return false;

        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            DeleteOldFiles();

            string name = $"neo3d_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log";
            string path = Path.Combine(Directory, name);
            // Two runs in the same second (e.g. server + client): don't fight over one file.
            for (int i = 2; File.Exists(path); i++)
                path = Path.Combine(Directory, $"{Path.GetFileNameWithoutExtension(name)}_{i}.log");

            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = false };
            FilePath = path;

            using var process = Process.GetCurrentProcess();
            _writer.WriteLine($"===== Neo 3D log, {DateTime.Now:yyyy-MM-dd HH:mm:ss} =====");
            _writer.WriteLine($"Level: {MinLevel}, PID {process.Id}, {Environment.OSVersion}, .NET {Environment.Version}, " +
                              $"{Environment.ProcessorCount} cores");
            _writer.WriteLine($"Command line: {Environment.CommandLine}");
            _writer.WriteLine();
            _writer.Flush();

            // Debug/info lines are buffered; push them out every second so a killed process still leaves its trail.
            _flushTimer = new Timer(_ => Flush(), null, 1000, 1000);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            _openFailed = true;   // read-only folder etc.: run without a log rather than fail
            return false;
        }
    }

    private static void DeleteOldFiles()
    {
        if (MaxFiles <= 0) return;
        var files = new DirectoryInfo(Directory).GetFiles("neo3d_*.log");
        if (files.Length < MaxFiles) return;

        Array.Sort(files, (a, b) => a.CreationTimeUtc.CompareTo(b.CreationTimeUtc));
        for (int i = 0; i <= files.Length - MaxFiles; i++)   // leave room for the new file
        {
            try { files[i].Delete(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // still open by another run
        }
    }

    private static string LevelTag(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Info => "INFO ",
        LogLevel.Warning => "WARN ",
        LogLevel.Error => "ERROR",
        _ => "FATAL",
    };

    /// <summary>"C:\src\Engine\Frame.cs" → "Frame". Splits on both separators: paths are baked in at compile time.</summary>
    private static ReadOnlySpan<char> SourceName(string source)
    {
        ReadOnlySpan<char> name = source;
        int slash = name.LastIndexOfAny('/', '\\');
        if (slash >= 0) name = name[(slash + 1)..];
        if (name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) name = name[..^3];
        return name.IsEmpty ? "?" : name;
    }
}
