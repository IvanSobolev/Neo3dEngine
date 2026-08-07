// SPDX-License-Identifier: GPL-3.0-or-later
// by bitzuka <bitzuka.koutnet@gmail.com>
// author of project IvanSobolev https://github.com/IvanSobolev

using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Neo3dEngine.Network;

public class NetworkManager : IDisposable
{  
    private TcpClient _client;  
    private TcpListener _server;  
    private NetworkStream _stream;
    
    private readonly ConcurrentDictionary<int, ClientSession> _sessions = new();
    private int _nextClientId = 1;
    private bool _isServerRunning;
    private bool _disposed;
    
    private readonly ConcurrentQueue<(INetworkPacket packet, int senderId)> _packetQueue = new();  
  
    public void StartServer(int port)  
    {  
        _server = new TcpListener(IPAddress.Any, port);  
        _server.Start();
        _isServerRunning = true;
        Console.WriteLine($"[Server] Started on port {port}");
        Task.Run(AcceptClientsAsync);  
    }  
  
    public void Connect(string ip, int port)  
    {  
        _client = new TcpClient();  
        _client.Connect(ip, port);  
        _stream = _client.GetStream();  
        Task.Run(() => ReceiveLoopAsync(null));  
    }  
  
    public void SendPacket<T>(T packet, int senderId) where T : INetworkPacket  
    {
        if (packet == null) throw new ArgumentNullException(nameof(packet));
        
        if (senderId == -1)
        {
            BroadcastPacket(packet);
            return;
        }
        
        if (_sessions.Count > 0)
        {
            BroadcastToAllExcept(packet, senderId);
        }
        else if (_stream != null)
        {
            SendPacketToStream(packet, _stream);
        }
    }
    
    private void BroadcastPacket<T>(T packet) where T : INetworkPacket
    {
        byte[] finalBytes = SerializePacket(packet);
        
        foreach (var kv in _sessions)
        {
            try
            {
                kv.Value.Stream.Write(finalBytes);
            }
            catch
            {
                _ = Task.Run(() => RemoveClient(kv.Key));
            }
        }
    }
    
    private void BroadcastToAllExcept<T>(T packet, int excludeSenderId) where T : INetworkPacket
    {
        byte[] finalBytes = SerializePacket(packet);
        
        foreach (var kv in _sessions)
        {
            if (kv.Key == excludeSenderId) continue;
            
            try
            {
                kv.Value.Stream.Write(finalBytes);
            }
            catch
            {
                _ = Task.Run(() => RemoveClient(kv.Key));
            }
        }
    }
    
    private void SendPacketToStream<T>(T packet, NetworkStream stream) where T : INetworkPacket
    {
        byte[] finalBytes = SerializePacket(packet);
        try
        {
            stream.Write(finalBytes);
        }
        catch { }
    }
    
    private byte[] SerializePacket<T>(T packet) where T : INetworkPacket
    {
        int packetTypeId = PacketManager.GetId(packet.GetType());
        
        using var packetMs = new MemoryStream();
        using var packetWriter = new BinaryWriter(packetMs);
        packet.Serialize(packetWriter);
        byte[] packetData = packetMs.ToArray();
        
        using var finalMs = new MemoryStream();
        using var writer = new BinaryWriter(finalMs);
        
        writer.Write(packetTypeId);
        writer.Write(0);
        writer.Write(packetData.Length);
        writer.Write(packetData);
        
        return finalMs.ToArray();
    }
  
    private async Task ReceiveLoopAsync(ClientSession? session)
    {
        NetworkStream stream = session?.Stream ?? _stream;
        TcpClient client = session?.Client ?? _client;
        CancellationToken token = session?.Cts?.Token ?? CancellationToken.None;
        
        byte[] header = new byte[12];
        
        while (client != null && client.Connected)
        {
            try
            {
                int read = await stream.ReadAsync(header, 0, 12, token);
                if (read == 0) break;
                
                using var ms = new MemoryStream(header);
                using var reader = new BinaryReader(ms);
                
                int typeId = reader.ReadInt32();
                int senderId = session?.Id ?? 0;
                int length = reader.ReadInt32();
                
                byte[] data = new byte[length];
                int totalRead = 0;
                while (totalRead < length)
                {
                    totalRead += await stream.ReadAsync(data, totalRead, length - totalRead, token);
                }
                
                INetworkPacket packet = PacketManager.CreateInstance(typeId);
                
                using var dataMs = new MemoryStream(data);
                using var dataReader = new BinaryReader(dataMs);
                packet.Deserialize(dataReader);
                
                int finalSenderId = session?.Id ?? senderId;
                _packetQueue.Enqueue((packet, finalSenderId));
            }
            catch
            {
                break;
            }
        }
        
        if (session != null)
        {
            RemoveClient(session.Id);
        }
    }
      
    private async Task AcceptClientsAsync()  
    {
        while (_isServerRunning)
        {
            try
            {
                var client = await _server.AcceptTcpClientAsync();
                int clientId = Interlocked.Increment(ref _nextClientId);
                
                var session = new ClientSession(clientId, client);
                _sessions.TryAdd(clientId, session);
                
                Console.WriteLine($"[Server] Client {clientId} connected. Total: {_sessions.Count}");
                
                _ = Task.Run(() => ReceiveLoopAsync(session));
            }
            catch
            {
                break;
            }
        }
    }
    
    private void RemoveClient(int clientId)
    {
        if (_sessions.TryRemove(clientId, out var session))
        {
            session.Disconnect();
            Console.WriteLine($"[Server] Client {clientId} removed. Total: {_sessions.Count}");
        }
    }
  
    public void ProcessEvents()  
    {
        while (_packetQueue.TryDequeue(out var item))  
        {
            PacketManager.InvokeHandler(item.packet, item.senderId);  
        }
    }
    
    public void StopServer()
    {
        _isServerRunning = false;
        _server?.Stop();
        
        foreach (var kv in _sessions)
        {
            kv.Value.Disconnect();
        }
        _sessions.Clear();
        
        Console.WriteLine("[Server] Stopped");
    }
    
    public void Dispose()
    {
        if (_disposed) return;
        
        StopServer();
        _stream?.Dispose();
        _client?.Dispose();
        _server?.Stop();
        
        _disposed = true;
        GC.SuppressFinalize(this);
    }
}
