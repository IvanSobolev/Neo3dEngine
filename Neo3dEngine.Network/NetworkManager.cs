using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Neo3dEngine.Network;
  
public class NetworkManager  
{  
    private TcpClient? _client;
    private TcpListener? _server;
    private NetworkStream? _stream;
    private readonly ConcurrentQueue<(INetworkPacket packet, int senderId)> _packetQueue = new();  
  
    public void StartServer(int port)  
    {  
        _server = new TcpListener(IPAddress.Any, port);  
        _server.Start();
        NetworkLog.Info($"Server listening on port {port}");
        _ = Task.Run(AcceptClientsAsync);
    }  
  
    public void Connect(string ip, int port)  
    {  
        _client = new TcpClient();  
        NetworkLog.Info($"Connecting to {ip}:{port}");
        try
        {
            _client.Connect(ip, port);
        }
        catch (SocketException e)
        {
            NetworkLog.Error($"Could not connect to {ip}:{port}", e);
            throw;
        }
        NetworkLog.Info($"Connected to {ip}:{port}");
        _stream = _client.GetStream();
        _ = Task.Run(() => ReceiveLoopAsync(_client, _stream));
    }

    public void SendPacket<T>(T packet, int senderId) where T : INetworkPacket  
    {  
        if (_stream == null) return;  
  
        int packetTypeId = PacketManager.GetId(packet.GetType());  
  
        using var packetMs = new MemoryStream();  
        using var packetWriter = new BinaryWriter(packetMs);  
        packet.Serialize(packetWriter);  
        byte[] packetData = packetMs.ToArray();  
  
        using var finalMs = new MemoryStream();  
        using var writer = new BinaryWriter(finalMs);  
  
        writer.Write(packetTypeId);  
        writer.Write(senderId);  
        writer.Write(packetData.Length);  
        writer.Write(packetData);  
  
        byte[] finalBytes = finalMs.ToArray();  
          
        try { _stream.Write(finalBytes); }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            NetworkLog.Error($"Failed to send {packet.GetType().Name}", e);
        }
    }  
  
    private async Task ReceiveLoopAsync(TcpClient client, NetworkStream stream)
    {
        // Заголовок: TypeId(4) + SenderId(4) + Length(4) = 12 байт
        byte[] header = new byte[12];

        while (client.Connected)
        {
            try
            {
                int read = await stream.ReadAsync(header, 0, 12);
                if (read == 0)
                {
                    NetworkLog.Info($"Connection closed by {client.Client.RemoteEndPoint}");
                    break;
                }
  
                using var ms = new MemoryStream(header);  
                using var reader = new BinaryReader(ms);  
  
                int typeId = reader.ReadInt32();  
                int senderId = reader.ReadInt32();  
                int length = reader.ReadInt32();  
  
                byte[] data = new byte[length];  
                int totalRead = 0;  
                while (totalRead < length)  
                {  
                    totalRead += await stream.ReadAsync(data, totalRead, length - totalRead);
                }  
  
                INetworkPacket packet = PacketManager.CreateInstance(typeId);  
                  
                using var dataMs = new MemoryStream(data);  
                using var dataReader = new BinaryReader(dataMs);  
                packet.Deserialize(dataReader);  
  
                _packetQueue.Enqueue((packet, senderId));  
            }  
            catch (Exception e)
            {
                NetworkLog.Error("Receive loop stopped", e);
                break;
            }
        }  
    }  
      
    private async Task AcceptClientsAsync()  
    {  
        while (_server != null)
        {
            TcpClient client;
            try
            {
                client = await _server.AcceptTcpClientAsync();
            }
            catch (Exception e)
            {
                NetworkLog.Error("Accept loop stopped", e);
                return;
            }
            NetworkLog.Info($"Client connected: {client.Client.RemoteEndPoint}");
            var stream = client.GetStream();
            _client = client;
            _stream = stream;
            _ = Task.Run(() => ReceiveLoopAsync(client, stream));
        }
    }  
  
    public void ProcessEvents()  
    {  
        while (_packetQueue.TryDequeue(out var item))  
        {  
            PacketManager.InvokeHandler(item.packet, item.senderId);  
        }  
    }  
}