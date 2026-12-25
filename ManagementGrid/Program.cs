using System.Text;
using ManagementGrid.Scenes;
using Neo3dEngine;

namespace ManagementGrid;

/// <summary>
/// Управленческая решётка Блейка–Моутон в 3D прямо в консоли.
/// <c>dotnet run --project ManagementGrid -c Release</c>; стартовая страница: <c>-- overview|methods|lewin|sim</c> (лог: <c>--log</c>).
/// </summary>
class Program
{
    static void Main(string[] args)
    {
        args = Log.Configure(args);
        ScenePage page = args.Length == 0 ? ScenePage.Style : args[0].ToLowerInvariant() switch
        {
            "overview" or "schema" => ScenePage.Overview,
            "methods" => ScenePage.Methods,
            "lewin" or "styles" => ScenePage.Lewin,
            "sim" or "simulator" => ScenePage.Simulator,
            _ => ScenePage.Style,
        };
        Console.OutputEncoding = Encoding.UTF8;
        Console.Clear();
        Frame.Title = "Управленческая решётка — Neo 3D";
        new Frame(new GridScene(page), new GPUConsoleScreen()).MainLoop();
    }
}
