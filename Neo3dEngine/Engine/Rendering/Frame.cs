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
            catch
            {
                // Not every terminal lets a program set its title.
            }
        }
    }

    /// <summary>The scene currently being updated and rendered.</summary>
    public Scene ActiveScene => _activeScene;

    private bool _isRunning = true;

    public void MainLoop()
    {
        Title = _currentTitle;
        _activeScene.Start();

        while (_isRunning)
        {
            GameTime.StartFrame();

            Input.Update();

            if (Input.IsGetKey(ConsoleKey.Escape))
            {
                _isRunning = false;
                continue;
            }

            _activeScene.Time += GameTime.GetDeltaTime() * _activeScene.TimeScale;
            _activeScene.Update();

            if (_activeScene.QuitRequested)
            {
                _activeScene.ClearRequests();
                _isRunning = false;
                continue;
            }

            if (_activeScene.RequestedScene is { } next)
            {
                _activeScene.ClearRequests();
                _activeScene = next;
                _activeScene.Start();
            }

            _screen.RenderFrame(_activeScene);

            GameTime.EndFrame();
        }

        // Input is static and frees its provider itself on process exit, so another Frame can still run after this one.
        (_screen as IDisposable)?.Dispose();

        Console.ResetColor();
        Console.CursorVisible = true;
        Console.Clear();
        Console.WriteLine("Thanks for playing!");
    }
}
