// SPDX-License-Identifier: GPL-3.0-or-later
// by bitzuka <bitzuka.koutnet@gmail.com>
// 
// This file is part of Neo3dEngine

using System.Net.Sockets;

namespace Neo3dEngine.Network;

public class ClientSession
{
    public int Id { get; }
    public TcpClient Client { get; }
    public NetworkStream Stream { get; }
    public CancellationTokenSource Cts { get; }
    public bool IsActive { get; private set; }

    public ClientSession(int id, TcpClient client)
    {
        Id = id;
        Client = client;
        Stream = client.GetStream();
        Cts = new CancellationTokenSource();
        IsActive = true;
    }

    public void Disconnect()
    {
        IsActive = false;
        Cts.Cancel();
        try { Stream?.Close(); } catch { }
        try { Client?.Close(); } catch { }
    }
}
