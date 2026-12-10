namespace Neo3dEngine;

/// <summary>
/// The main loop. Per frame: input → <see cref="Scene.Update"/> → scene time → render. A scene can switch to
/// another scene (<c>SwitchTo</c>) or stop the loop (<c>Quit</c>, or Escape).
/// </summary>
public class Frame(Scene activeScene, Screen screen)
{
    private readonly Screen _screen = screen;
    private Scene _activeScene = activeScene;

    private static string _currentTitle = "Neo 3D Console";

    public static string Title
    {
        get => _currentTitle;
        set
        {
            _currentTitle = value;
            try
            {
                Console.Title = value;
            }
            catch (Exception e)
            {
                // Not every terminal lets a program set its title.
                Log.Debug($"Console title not set: {e.Message}");
            }
        }
    }

    /// <summary>The scene currently being updated and rendered.</summary>
    public Scene ActiveScene => _activeScene;

    private bool _isRunning = true;

    public void MainLoop()
    {
        Log.Info($"Main loop started: scene {_activeScene.GetType().Name}, screen {_screen.GetType().Name}");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int startFrame = GameTime.FrameCount;

        try
        {
            RunLoop();
        }
        catch (Exception e)
        {
            Log.Fatal($"Crash in scene {_activeScene.GetType().Name} at frame {GameTime.FrameCount}", e);
            Log.Flush();
            // Give the terminal back so the exception text is readable.
            (_screen as IDisposable)?.Dispose();
            Console.ResetColor();
            Console.CursorVisible = true;
            if (Log.FilePath != null) Console.Error.WriteLine($"Crash details: {Log.FilePath}");
            throw;
        }

        double seconds = clock.Elapsed.TotalSeconds;
        int frames = GameTime.FrameCount - startFrame;
        Log.Info($"Main loop finished: {frames} frames in {seconds:0.0} s ({(seconds > 0 ? frames / seconds : 0):0.0} fps avg)");

        // Input is static and frees its provider itself on process exit, so another Frame can still run after this one.
        (_screen as IDisposable)?.Dispose();

        Console.ResetColor();
        Console.CursorVisible = true;
        Console.Clear();
        Console.WriteLine("Thanks for playing!");
    }

    private void RunLoop()
    {
        Title = _currentTitle;
        _activeScene.Start();

        while (_isRunning)
        {
            GameTime.StartFrame();

            Input.Update();

            if (Input.IsGetKey(ConsoleKey.Escape))
            {
                Log.Info("Escape pressed, quitting");
                _isRunning = false;
                continue;
            }

            _activeScene.Time += GameTime.GetDeltaTime() * _activeScene.TimeScale;
            _activeScene.Update();

            if (_activeScene.QuitRequested)
            {
                Log.Info($"Scene {_activeScene.GetType().Name} requested quit");
                _activeScene.ClearRequests();
                _isRunning = false;
                continue;
            }

            if (_activeScene.RequestedScene is { } next)
            {
                Log.Info($"Switching scene {_activeScene.GetType().Name} -> {next.GetType().Name}");
                _activeScene.ClearRequests();
                _activeScene = next;
                _activeScene.Start();
            }

            _screen.RenderFrame(_activeScene);

            GameTime.EndFrame();
        }
    }
}
