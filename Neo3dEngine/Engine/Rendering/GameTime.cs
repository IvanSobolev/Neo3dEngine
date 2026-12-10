namespace Neo3dEngine;

public static class GameTime
{
    private static DateTime _startFrameTime = DateTime.UtcNow;
    private static double _fps = 0;
    private static double _deltaTime = 0;

    /// <summary>Number of finished frames since start.</summary>
    public static int FrameCount { get; private set; }

    public static void StartFrame()
    {
        _startFrameTime = DateTime.UtcNow;
    }

    public static void EndFrame()
    {
        _deltaTime = (DateTime.UtcNow - _startFrameTime).TotalSeconds;
        _fps = _deltaTime > 0? 1 / _deltaTime : 0;
        FrameCount++;
    }

    public static double GetFps()
    { return _fps; }
    public static float GetDeltaTime()
    { return (float)_deltaTime; }
}
