using Neo3dEngine;
using Neo3dEngine.Network;
using SampleGame.Scenes;

namespace SampleGame;

class Program
{
    /// <summary>
    /// Pick a sample with a key, or pass it as an argument:
    /// <c>dotnet run --project SampleGame -c Release -- showcase</c> (or <c>preview</c>, <c>network</c>).
    /// </summary>
    static void Main(string[] args)
    {
        string choice = args.Length > 0 ? args[0].ToLowerInvariant() : AskSample();

        Scene scene = choice switch
        {
            "preview" or "2" => new PreviewScene(),
            "network" or "3" => CreateNetworkScene(),
            _ => new ShowcaseScene(),
        };

        Console.Clear();
        new Frame(scene, new CPUConsoleScreen()).MainLoop();
    }

    private static string AskSample()
    {
        Console.WriteLine("=== Neo 3D samples ===");
        Console.WriteLine("  [1] Shader showcase (materials, lighting modes, skies, textures)");
        Console.WriteLine("  [2] Preview scene");
        Console.WriteLine("  [3] Network scene (server / client)");
        Console.Write("Select: ");
        var key = Console.ReadKey(true).Key;
        Console.WriteLine();
        return key switch
        {
            ConsoleKey.D2 or ConsoleKey.NumPad2 => "2",
            ConsoleKey.D3 or ConsoleKey.NumPad3 => "3",
            _ => "1",
        };
    }

    private static Scene CreateNetworkScene()
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("=== 3D ENGINE ONLINE SETUP ===");
        Console.ResetColor();

        Console.Write("Select Mode: [S]erver or [C]lient: ");
        var key = Console.ReadKey(true).Key;
        Console.WriteLine(key);

        bool isServer = key == ConsoleKey.S;
        string ip = "127.0.0.1";
        int port;

        if (isServer)
        {
            string localIP = NetworkUtils.GetLocalIPAddress();
            Console.WriteLine($"\nYour Local IP: {localIP}");
            Console.WriteLine("Give this IP to your friend!\n");

            Console.Write("Enter Port to listen (default 7777): ");
            if (!int.TryParse(Console.ReadLine(), out port)) port = 7777;
        }
        else
        {
            Console.Write("\nEnter Server IP (default 127.0.0.1): ");
            string? ipInput = Console.ReadLine();
            if (!string.IsNullOrWhiteSpace(ipInput)) ip = ipInput;

            Console.Write("Enter Server Port (default 7777): ");
            if (!int.TryParse(Console.ReadLine(), out port)) port = 7777;
        }

        Console.WriteLine($"\nStarting {(isServer ? "Server" : "Client")} on {ip}:{port}...");
        Thread.Sleep(500);
        return new PriviewNetworkScene(isServer, ip, port);
    }
}
