using BrainCloud.JsonFx.Json;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using Unity.Netcode;
using UnityEngine;
using System;
using System.Net;

public class ServerConnectionManager : NetworkBehaviour
{
    public bool IsDedicatedServer;

    public BrainCloudS2S S2SWrapper
    {
        get => BrainCloudManager.Singleton.S2SWrapper;
    }

    private Dictionary<ulong, UserInfo> _connectedClients;
    private Lobby _currentLobby;

    private Coroutine _serverShutdownCR;
    private string _publicIP;
    private string _lobbyId;
    private BrainCloudS2SPrl _prl; // Pre Ready Launch Support for custom servers launched by brainCloud


    private void Awake()
    {
        Debug.Log("[ServerConnectionManager - Awake()]");

        StartCoroutine(GetPublicIP());

        IsDedicatedServer = Application.isBatchMode && !Application.isEditor;

        DontDestroyOnLoad(this);

        if (IsDedicatedServer)
        {
            Debug.Log("[ServerConnectionManager - Awake()] We are dedicated");
            _lobbyId = Environment.GetEnvironmentVariable("LOBBY_ID");
            _connectedClients = new Dictionary<ulong, UserInfo>();
            Debug.Log("[ServerConnectionManager - Awake()] Got LobbyID? " + _lobbyId);

            if (BrainCloudS2SPrl.IsPreReadyLaunch())
            {
                Debug.Log("[ServerConnectionManager] PRE_READY_LAUNCH mode — authenticating S2S, then starting PRL flow.");
                _prl = new BrainCloudS2SPrl();
                S2SWrapper.Authenticate(OnS2SAuthenticatedForPRL);
            }
            else
            {
                RequestLobbyData();
            }
        }
    }

    private void Update()
    {
        _prl?.Update();
    }

    private void OnS2SAuthenticatedForPRL(string responseString)
    {
        if (S2SWrapper.SessionId == null)
        {
            Debug.LogError("[ServerConnectionManager] S2S authentication failed — cannot start PRL. Shutting down.");
            Application.Quit();
            return;
        }
        Debug.Log("[ServerConnectionManager] S2S authenticated. Starting PRL flow.");
        _prl.Start(S2SWrapper, _lobbyId, OnPrlComplete);
    }

    private void OnPrlComplete(bool proceedWithLaunch)
    {
        if (!proceedWithLaunch)
        {
            Debug.Log("[ServerConnectionManager] PRL did not proceed — shutting down.");
            Application.Quit();
            return;
        }
        Debug.Log("[ServerConnectionManager] PRL complete — requesting lobby data.");
        RequestLobbyData();
    }

    private void RequestLobbyData()
    {
        var requestJson = new Dictionary<string, object>();
        requestJson["service"] = "lobby";
        requestJson["operation"] = "GET_LOBBY_DATA";

        var requestDataJson = new Dictionary<string, object>();
        requestDataJson["lobbyId"] = _lobbyId;

        requestJson["data"] = requestDataJson;

        string jsonString = JsonWriter.Serialize(requestJson);
        S2SWrapper.Request(jsonString, OnLobbyDataResponse);
    }

    private void Start()
    {
        //connect to server
        NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnectedCallback;
        NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnectedCallback;
        BrainCloudManager.Singleton.SceneTransitionHandler.OnClientLoadedScene += ClientLoadedScene;

    }

    private void OnLobbyDataResponse(string response)
    {
        Debug.Log("Lobby data response: " + response);

        Dictionary<string, object> responseJson = JsonReader.Deserialize<Dictionary<string, object>>(response);
        Dictionary<string, object> jsonData = responseJson["data"] as Dictionary<string, object>;

        if ((int)responseJson["status"] == 200)
        {
            _currentLobby = new Lobby(jsonData,
                jsonData["id"] as string);

            Debug.Log("Got lobby definition");
            foreach (UserInfo user in _currentLobby.Members)
            {
                Debug.Log("Member: " + user.Username);
            }

            //Tell brainCloud we are ready with S2S call
            var requestJson = new Dictionary<string, object>();
            requestJson["service"] = "lobby";
            requestJson["operation"] = "SYS_ROOM_READY";

            var requestDataJson = new Dictionary<string, object>();
            requestDataJson["lobbyId"] = _currentLobby.LobbyID;
            var requestConnectDataJson = new Dictionary<string, object>();
            requestConnectDataJson["address"] = _publicIP;
            requestConnectDataJson["port"] = BrainCloudManager.Singleton.UnityTransport.ConnectionData.Port;
            requestDataJson["connectInfo"] = requestConnectDataJson;

            requestJson["data"] = requestDataJson;

            string jsonString = JsonWriter.Serialize(requestJson);
            S2SWrapper.Request(jsonString, OnLobbyReadyResponse);
        }
        else
        {
            Debug.Log("Invalid lobby, shutting down server");
            OnSessionEnded();
            Application.Quit();
        }
    }

    private void OnSessionEnded()
    {
        //Tell brainCloud we are ready with S2S call
        var requestJson = new Dictionary<string, object>();
        requestJson["service"] = "roomServer";
        requestJson["operation"] = "SYS_ROOM_SESSION_ENDED";

        var requestDataJson = new Dictionary<string, object>();
        requestDataJson["serverId"] = Environment.GetEnvironmentVariable("SERVER_ID");
        requestDataJson["serverContext"] = BrainCloudS2SPrl.ParseServerContext();

        requestJson["data"] = requestDataJson;

        string jsonString = JsonWriter.Serialize(requestJson);
        S2SWrapper.Request(jsonString, null);
    }

    private IEnumerator GetPublicIP()
    {
        using (WebClient client = new WebClient())
        {
            // Make a request to the ipify API
            string response = null;
            try
            {
                response = client.DownloadString("https://api.ipify.org");
            }
            catch (WebException e)
            {
                Debug.LogError("Error getting public IP: " + e.Message);
                yield break;
            }

            // Parse and print the public IP address
            _publicIP = response.Trim();
            Debug.Log("Public IP Address: " + _publicIP);
        }
    }

    private void OnLobbyReadyResponse(string response)
    {
        Debug.Log("Received lobby ready response: " + response);
    }

    private void OnClientConnectedCallback(ulong clientId)
    {
        if (IsDedicatedServer)
        {
            Debug.Log("Client connected: " + clientId);
            Debug.Log("Owner client ID: " + OwnerClientId);

            if (_serverShutdownCR != null)
            {
                Debug.Log("Player connected during shutdown timer, canceling shutdown");
                StopCoroutine(_serverShutdownCR);
                _serverShutdownCR = null;
            }
        }
        else
        {
            //Send server validation request
            UserInfo localUserInfo = BrainCloudManager.Singleton.LocalUserInfo;
            Debug.Log($"Sending request for cId:{clientId} pId:{localUserInfo.ProfileID} passCode:{localUserInfo.PassCode}");
            ValidateConnectedClientServerRpc(clientId, localUserInfo.ProfileID, localUserInfo.PassCode);
        }
    }

    private void OnClientDisconnectedCallback(ulong clientId)
    {
        if (IsDedicatedServer)
        {
            Debug.Log("Client disconnected: " + clientId);
            Debug.Log("Owner client ID: " + OwnerClientId);

            if (_connectedClients.ContainsKey(clientId))
            {
                _connectedClients.Remove(clientId);
            }

            CheckServerEmpty();
        }
    }

    public void CheckServerEmpty()
    {
        Debug.Log($"Checking if servers empty: Players left: ${_connectedClients.Count}");
        if (IsDedicatedServer)
        {
            if (_connectedClients.Count == 0)
            {
                if (_serverShutdownCR != null)
                {
                    StopCoroutine(_serverShutdownCR);
                }

                Debug.Log("All players left the server, starting shutdown timer");

                _serverShutdownCR = StartCoroutine(InitServerShutdownTimer());
            }
        }
    }

    private IEnumerator InitServerShutdownTimer()
    {
        //shut down after 15 seconds, unless a player reconnects in that time, then stop and clear this coroutine
        yield return new WaitForSeconds(15f);

        Debug.Log("Server been empty for 15 seconds. Shutting down.");
        OnSessionEnded();
        Application.Quit();
    }

    private void ClientLoadedScene(ulong clientId)
    {
        if (IsDedicatedServer)
        {
            Debug.Log("Client loaded scene: " + clientId);
            Debug.Log("Owner client ID: " + OwnerClientId);
        }
    }

    private void OnAllLoaded()
    {
        //everyone's here, allegedly.
        //start the game
        Debug.Log("Everyone is here let's load up the game");
        BrainCloudManager.Singleton.SceneTransitionHandler.SwitchScene("InGame");
    }

    [ClientRpc]
    public void ValidateConnectedClientClientRpc(bool isValid)
    {
        Debug.Log($"Received server validation. Am I valid? ${isValid}");
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void ValidateConnectedClientServerRpc(ulong clientId, string playerId, string passCode)
    {
        Debug.Log($"Received validation request for cId:{clientId} pId:{playerId} passCode:{passCode}");
        //match with playerId and passcode found in lobby data
        if (_currentLobby != null)
        {
            UserInfo foundMember = _currentLobby.FindMemberByPlayerId(playerId);
            if (foundMember != null)
            {
                //check pass code
                if (foundMember.PassCode.Equals(passCode))
                {
                    //player connection is valid
                    Debug.Log($"Player {playerId} has valid passcode");
                    _connectedClients.Add(clientId, foundMember);

                    Debug.Log("Connected Players: " + _connectedClients.Count + "/" + _currentLobby.Members.Count);

                    if (_connectedClients.Count == _currentLobby.Members.Count)
                    {
                        OnAllLoaded();
                    }
                }
                else
                {
                    //player connection invalid - kick them out
                    Debug.LogWarning($"Player {playerId} has invalid passcode");
                }
            }
            else
            {
                //member not found in lobby data
            }
        }
        else
        {
            //current lobby data is invalid
        }
    }
}
