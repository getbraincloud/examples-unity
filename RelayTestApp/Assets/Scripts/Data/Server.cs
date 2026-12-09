using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class Server
{
    public string Host;
    // Full wss:// URL from connectData.secureUrl, used as-is for WSS; empty when not offered.
    public string SecureUrl;
    public int WsPort      = -1;
    public int TcpPort     = -1;
    public int UdpPort     = -1;
    public int i3dPort     = -1;
    // GameLift only exposes a WebSocket port — BrainCloudManager forces WEBSOCKET when set.
    public int GameliftPort = -1;
    public string Passcode;
    public string LobbyId;
    public string RoomReadyJson;

    public Server(Dictionary<string, object> serverJson, string roomReadyJson)
    {
        RoomReadyJson = roomReadyJson;
        LobbyId = serverJson.TryGetValue("lobbyId", out var lobbyId) ? lobbyId as string : null;
        // A direct ROOM_READY names the lobby and has no relay address, ports or passcode.
        if (!serverJson.TryGetValue("connectData", out var data) ||
            !(data is Dictionary<string, object> connectData)) return;
        if (connectData.TryGetValue("ports", out var portData) && portData is Dictionary<string, object> ports)
        {
            TryGetPort(ports, "i3d", ref i3dPort);
            TryGetPort(ports, "gamelift", ref GameliftPort);
        }
        SecureUrl = connectData.TryGetValue("secureUrl", out var secureUrl) ? secureUrl as string : null;
    }

    public Server(Dictionary<string, object> serverJson, bool noServerSelected)
    {
        var connectData = serverJson["connectInfo"] as Dictionary<string, object>;
        var ports = connectData["ports"] as Dictionary<string, object>;

        Host = connectData["address"] as string;
        SecureUrl = connectData.ContainsKey("secureUrl") ? connectData["secureUrl"] as string : null;
        TryGetPort(ports, "ws",       ref WsPort);
        TryGetPort(ports, "tcp",      ref TcpPort);
        TryGetPort(ports, "udp",      ref UdpPort);
        TryGetPort(ports, "i3d",      ref i3dPort);
        TryGetPort(ports, "gamelift", ref GameliftPort);

        Passcode = serverJson["passcode"] as string;
    }

    private static void TryGetPort(Dictionary<string, object> ports, string key, ref int field)
    {
        if (!ports.ContainsKey(key) || ports[key] == null) return;
        int p = Convert.ToInt32(ports[key]);
        if (p > 0) field = p;
    }
}
