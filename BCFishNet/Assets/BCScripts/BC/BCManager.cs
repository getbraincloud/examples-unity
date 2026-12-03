using BrainCloud;
using BrainCloud.JsonFx.Json;
using FishNet.Managing.Timing;
using FishNet.Transporting;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using BCFishNet;

public class BCManager : MonoBehaviour
{
    private static BCManager _instance;
    public static BCManager Instance
    {
        get
        {
            if (_instance == null)
            {
                // Look for an existing instance
                _instance = FindObjectOfType<BCManager>();

                if (_instance == null)
                {
                    // Create new GameObject to attach the manager to
                    GameObject managerObject = new GameObject("BCManager");
                    _instance = managerObject.AddComponent<BCManager>();
                    DontDestroyOnLoad(managerObject);
                }
            }

            return _instance;
        }
        private set
        {
            _instance = value;
        }
    }

    public const string LOBBY_TYPE = "CursorParty_V3";
    public const string LOBBY_TYPE_JIP = "CursorParty_V3_JIP";
    private const string JIP_KEY = "bcfn_joinInProgress";

    // Main menu toggle: search and host join-in-progress lobbies
    public bool JoinInProgress
    {
        get => PlayerPrefs.GetInt(JIP_KEY, 0) == 1;
        set => PlayerPrefs.SetInt(JIP_KEY, value ? 1 : 0);
    }

    public static string LOBBY_ID => Instance.JoinInProgress ? LOBBY_TYPE_JIP : LOBBY_TYPE;

    // Only join-in-progress lobbies get a PIN; others can't be joined once started
    public bool IsJipLobby => !string.IsNullOrEmpty(CurrentLobbyId) && CurrentLobbyId.Contains(":" + LOBBY_TYPE_JIP + ":");

    // A direct match exited or dropped is held for Resume; the SDK accepts a reconnect within 60s
    public const float HELD_SEAT_SECONDS = 60f;
    public string HeldLobbyId { get; private set; }
    private Dictionary<string, object> _heldRoomReady;
    private string _heldOwnerId;
    private bool _resumingAsClient;
    private float _heldUntil;

    public float HeldSecondsLeft => HeldLobbyId == null ? 0f : Mathf.Max(0f, _heldUntil - Time.realtimeSinceStartup);
    public bool HasHeldMatch => HeldLobbyId != null && HeldSecondsLeft > 0f;

    private static bool IsDirectRoom(Dictionary<string, object> roomReady)
    {
        return roomReady != null && roomReady.TryGetValue("connectData", out object raw) &&
            raw is Dictionary<string, object> connectData &&
            connectData.TryGetValue("type", out object type) && type as string == "direct";
    }

    // A lobby type that disbands on start leaves no lobby to come back to; read from lobbyTypeDef.rules
    private bool _lobbyDisbandsOnStart;

    private void NoteLobbyType(Dictionary<string, object> lobby)
    {
        if (lobby != null && lobby.TryGetValue("lobbyTypeDef", out object rawDef) && rawDef is Dictionary<string, object> def &&
            def.TryGetValue("rules", out object rawRules) && rawRules is Dictionary<string, object> rules &&
            rules.TryGetValue("disbandOnStart", out object disband) && disband is bool disbandOnStart)
        {
            _lobbyDisbandsOnStart = disbandOnStart;
        }
    }

    // Keeps the lobby seat (no LeaveLobby) so the direct match can be resumed. Not for a relay match,
    // a lobby that's gone after the start, or when nobody else is left to come back to.
    // Call before the transport shuts down, while it still knows who is connected.
    public bool HoldDirectMatch()
    {
        if (string.IsNullOrEmpty(CurrentLobbyId) || !IsDirectRoom(RoomReady) || _lobbyDisbandsOnStart) return false;
        BCFishNetTransport transport = FindObjectOfType<BCFishNetTransport>();
        if (transport == null || transport.OtherPlayerCount == 0)
        {
            Debug.Log("[BCFishNet] Not holding the match: nobody else is in it");
            return false;
        }
        ReleaseHeldMatch();
        HeldLobbyId = CurrentLobbyId;
        _heldRoomReady = RoomReady;
        _heldOwnerId = LobbyOwnerId;
        _heldUntil = Time.realtimeSinceStartup + HELD_SEAT_SECONDS;
        Debug.Log($"[BCFishNet] Holding direct match {HeldLobbyId} for {HELD_SEAT_SECONDS}s");

        CurrentLobbyId = "";
        CurrentLobbyPin = "";
        PlayerListItemManager.Instance.ClearAll();
        ClearMembers();
        return true;
    }

    public void ReleaseHeldMatch()
    {
        if (HeldLobbyId == null) return;
        Debug.Log("[BCFishNet] Releasing held match " + HeldLobbyId);
        bc.LobbyService.LeaveLobby(HeldLobbyId);
        HeldLobbyId = null;
        _heldRoomReady = null;
    }

    // Reconnects to the held direct match from its ROOM_READY
    public void ResumeHeldMatch()
    {
        if (!HasHeldMatch) return;
        Debug.Log("[BCFishNet] Resuming direct match " + HeldLobbyId);
        CurrentLobbyId = HeldLobbyId;
        RoomReady = _heldRoomReady;
        // Ownership moved on if we were the host; the transport learns the new host on connect
        LobbyOwnerId = _heldOwnerId == bc.Client.ProfileId ? string.Empty : _heldOwnerId;
        _resumingAsClient = true;
        HeldLobbyId = null;
        _heldRoomReady = null;

        SceneManager.sceneLoaded += OnGameSceneLoaded;
        SceneManager.LoadScene("Game");
    }

    // Events from a held lobby must not drive the menu
    public bool IsHeldLobbyEvent(string json)
    {
        if (HeldLobbyId == null) return false;
        var response = JsonReader.Deserialize<Dictionary<string, object>>(json);
        return response != null && response.TryGetValue("data", out object raw) && raw is Dictionary<string, object> data &&
            data.TryGetValue("lobbyId", out object lobbyId) && lobbyId as string == HeldLobbyId;
    }

    private void OnApplicationQuit()
    {
        ReleaseHeldMatch();
    }
    private BrainCloudWrapper _bc;
    public BrainCloudWrapper bc => _bc;


    public string RelayPasscode;
    public string CurrentLobbyId = "";
    public string CurrentLobbyPin = "";
    public double CurrentLobbyPinExpiresAt = 0;

    public string RoomAddress;
    public ushort RoomPort;
    // Last ROOM_READY; a direct one has no address or ports
    public Dictionary<string, object> RoomReady;

    public string LobbyOwnerId;

    public LobbyTimetable timetable = new LobbyTimetable();

    public List<LobbyMemberData> LobbyMembersData => new List<LobbyMemberData>(memberData);
    private List<LobbyMemberData> memberData = new List<LobbyMemberData>();

    private bool isGeneratingPin = false;
    void Update()
    {
        // if we are the owner and the current lobby pin is about to expire
        // create another one for this lobby
        if (HeldLobbyId != null && HeldSecondsLeft <= 0f) ReleaseHeldMatch();

        string currentLobbyPin = CurrentLobbyPin;
        if (!isGeneratingPin && IsJipLobby && currentLobbyPin != "GENERATING" &&
            LobbyOwnerId == bc.Client.ProfileId && !string.IsNullOrEmpty(CurrentLobbyId))
        {
            if (TimeUtils.GetCurrentTime() * 1000 > CurrentLobbyPinExpiresAt)
            {
                isGeneratingPin = true;
                GenerateLobbyPin();
            }
        }
    }

    public void AddMember(LobbyMemberData member)
    {
        int index = memberData.FindIndex(m => m.ProfileId == member.ProfileId);
        if (index >= 0)
        {
            memberData[index] = member;
        }
        else
        {
            memberData.Add(member);
        }
    }

    public void RemoveMember(LobbyMemberData member)
    {
        int removedCount = memberData.RemoveAll(m => m != null && m.ProfileId == member.ProfileId);
    }

    public void RemoveMember(string profileId)
    {
        int removedCount = memberData.RemoveAll(m => m != null && m.ProfileId == profileId);
    }

    public void ClearMembers()
    {
        memberData.Clear();
    }

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);

        Instance = this;

        _bc = gameObject.AddComponent<BrainCloudWrapper>();
        _bc.Init();
        // Peer to peer when the lobby type allows it; no effect on WebGL
        _bc.RelayService.EnableDirectConnect(true);

        Debug.Log("brainCloud client version: " + _bc.Client.BrainCloudClientVersion);
    }

    private string _playerName;
    public string PlayerName
    {
        get => _playerName;
        set => _playerName = value;
    }
    private string _externalId;
    public string ExternalId
    {
        get => _externalId;
        set => _externalId = value;
    }

    private void FillMemberRows(Dictionary<string, object>[] data)
    {
        foreach (Dictionary<string, object> row in data)
        {
            AddMemberRow(row);
        }
    }


    private void AddMemberRow(Dictionary<string, object> memberData)
    {
        // Parse member data into LobbyMemberData
        var lobbyMemberData = new LobbyMemberData(
            memberData["name"] as string,
            (bool)memberData["isReady"],
            memberData.ContainsKey("profileId") ? memberData["profileId"] as string : null,
            memberData.ContainsKey("netId") ? System.Convert.ToInt16(memberData["netId"]) : (short)0,
            memberData.ContainsKey("rating") ? System.Convert.ToInt32(memberData["rating"]) : 0,
            memberData.ContainsKey("cxId") ? memberData["cxId"] as string : null,
            memberData.ContainsKey("extra") ? memberData["extra"] as Dictionary<string, object> : null
        );

        AddMember(lobbyMemberData);
    }

    public void GenerateLobbyPin()
    {
        Debug.Log("Generating new lobby pin for lobby " + CurrentLobbyId);
        if (string.IsNullOrEmpty(CurrentLobbyId))
        {
            Debug.LogWarning("Cannot generate lobby pin because CurrentLobbyId is null or empty.");
            return;
        }
        CurrentLobbyPin = "GENERATING";
        // Call cloud Script to enter in the pin
        bc.ScriptService.RunScript("lobby/CreateLobbyPin",
        "{\"lobbyId\":\"" + CurrentLobbyId + "\"}", (response, _) =>
        {
            var respDict = JsonReader.Deserialize<Dictionary<string, object>>(response);
            if (respDict != null && respDict.TryGetValue("data", out var dataObj) && dataObj is Dictionary<string, object> dataDict)
            {
                if (dataDict.TryGetValue("response", out var responseObj) && responseObj is Dictionary<string, object> dataDict2)
                {
                    if (dataDict2.TryGetValue("lobbyData", out var lobbyObj) && lobbyObj is Dictionary<string, object> lobbyDataDict)
                    {
                        string pinCode = lobbyDataDict["pinCode"] as string;
                        double expiresAt = lobbyDataDict.ContainsKey("expiresAt") ? Convert.ToDouble(lobbyDataDict["expiresAt"]) : 0;

                        Debug.Log("Generated Lobby Pin: " + pinCode);
                        Debug.Log("Pin expires at (ms): " + expiresAt);

                        CurrentLobbyPin = pinCode;
                        CurrentLobbyPinExpiresAt = expiresAt;

                        Debug.Log("Time until pin expiry (ms): " + (CurrentLobbyPinExpiresAt - (TimeUtils.GetCurrentTime() * 1000)));
                        Dictionary<string, object> settings = new Dictionary<string, object>();
                        settings["pinCode"] = pinCode;
                        settings["appVersion"] = Application.version;

                        bc.LobbyService.UpdateSettings(CurrentLobbyId,
                            settings);

                        isGeneratingPin = false;
                    }
                }
            }
        });
    }
    public void OnLobbyEvent(string json)
    {
        try
        {
            Dictionary<string, object> response = JsonReader.Deserialize<Dictionary<string, object>>(json);
            Dictionary<string, object> jsonData = response["data"] as Dictionary<string, object>;

            Dictionary<string, object> lobbyData = new Dictionary<string, object>();
            Dictionary<string, object> memberData = new Dictionary<string, object>();

            string joiningMemberId = string.Empty;
            string fromMemberId = string.Empty;

            if (jsonData.ContainsKey("lobby"))
            {
                lobbyData = jsonData["lobby"] as Dictionary<string, object>;
                NoteLobbyType(lobbyData);

                string ownerCxId = lobbyData["ownerCxId"] as string;
                if (!string.IsNullOrEmpty(ownerCxId))
                {
                    string[] parts = ownerCxId.Split(':');
                    if (parts.Length >= 3)
                    {
                        LobbyOwnerId = parts[1]; // This is the profileID of the owner
                    }
                }
            }

            // ensure to sync the current lobby pin when joining
            if (lobbyData.ContainsKey("settings"))
            {
                var settingsTables = lobbyData["settings"] as Dictionary<string, object>;
                if (settingsTables != null)
                {
                    CurrentLobbyPin = settingsTables.ContainsKey("pinCode") ? settingsTables["pinCode"] as string : "";
                    CurrentLobbyPinExpiresAt = settingsTables.ContainsKey("expiresAt") ? Convert.ToDouble(settingsTables["expiresAt"]) : 0;
                    UnityEngine.Debug.LogWarning($"[brainCloud] Synchronized CurrentLobbyPin: {CurrentLobbyPin}");
                }
            }

            if (lobbyData.ContainsKey("timetable"))
            {
                var jsonTimeTable = lobbyData["timetable"] as Dictionary<string, object>;
                timetable.createdAt = Convert.ToDouble(((long)jsonTimeTable["createdAt"]));
                timetable.early = Convert.ToDouble(((long)jsonTimeTable["early"]));
                timetable.onTime = Convert.ToDouble(((long)jsonTimeTable["onTime"]));
                timetable.tooLate = Convert.ToDouble(((long)jsonTimeTable["tooLate"]));
                timetable.dropDead = Convert.ToDouble(((long)jsonTimeTable["dropDead"]));
                timetable.ignoreDropDeadUntil = Convert.ToDouble(((long)jsonTimeTable["ignoreDropDeadUntil"]));
                UnityEngine.Debug.LogWarning($"[brainCloud] Lobby timetable updated: createdAt={timetable.createdAt}, early={timetable.early}, onTime={timetable.onTime}, tooLate={timetable.tooLate}, dropDead={timetable.dropDead}, ignoreDropDeadUntil={timetable.ignoreDropDeadUntil}");
            }

            if (jsonData.ContainsKey("member"))
            {
                memberData = jsonData["member"] as Dictionary<string, object>;
                joiningMemberId = memberData["profileId"] as string;
            }
            if (jsonData.ContainsKey("from"))
            {
                var fromData = jsonData["from"] as Dictionary<string, object>;
                fromMemberId = fromData["id"] as string;
            }

            if (response.ContainsKey("operation"))
            {
                // try and always read it
                if (lobbyData.ContainsKey("members"))
                {
                    Dictionary<string, object>[] membersData = lobbyData["members"] as Dictionary<string, object>[];
                    ClearMembers();
                    FillMemberRows(membersData);
                }
                else if (jsonData.ContainsKey("members"))
                {
                    Dictionary<string, object>[] membersData2 = jsonData["members"] as Dictionary<string, object>[];
                    ClearMembers();
                    FillMemberRows(membersData2);
                }

                if (jsonData.ContainsKey("lobbyId"))
                {
                    CurrentLobbyId = jsonData["lobbyId"] as string;
                }

                var operation = response["operation"] as string;

                switch (operation)
                {
                    case "MEMBER_JOIN":
                        {
                            var lobbyMemberData = new LobbyMemberData(
                                memberData["name"] as string,
                                (bool)memberData["isReady"],
                                memberData.ContainsKey("profileId") ? memberData["profileId"] as string : null,
                                memberData.ContainsKey("netId") ? System.Convert.ToInt16(memberData["netId"]) : (short)0,
                                memberData.ContainsKey("rating") ? System.Convert.ToInt32(memberData["rating"]) : 0,
                                memberData.ContainsKey("cxId") ? memberData["cxId"] as string : null,
                                memberData.ContainsKey("extraData") ? memberData["extraData"] as Dictionary<string, object> : null
                            );

                            AddMember(lobbyMemberData);
                        }
                        break;
                    case "MEMBER_LEFT":
                        {
                            Debug.Log("OnLobbyEvent : " + json);
                            RemoveMember(joiningMemberId);
                        }
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[brainCloud] OnLobbyEvent - Exception occurred: {ex.Message}");
        }
    }

    public void LeaveCurrentLobby()
    {
        bc.LobbyService.LeaveLobby(CurrentLobbyId);
        Debug.Log("Left current lobby " + CurrentLobbyId);
        CurrentLobbyId = "";
        CurrentLobbyPin = "";

        PlayerListItemManager.Instance.ClearAll();
        ClearMembers();
    }

    private void OnAuthSuccess(string responseData, object cbObject, Action<bool> callback)
    {
        Debug.Log("Authentication successful");

        try
        {
            var response = JsonReader.Deserialize<Dictionary<string, object>>(responseData);

            if (response.TryGetValue("data", out object dataObj) &&
                dataObj is Dictionary<string, object> data &&
                data.TryGetValue("playerName", out object playerNameObj))
            {
                _playerName = playerNameObj?.ToString();
                Debug.Log($"Stored playerName: {_playerName}");
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"Failed to parse playerName from response: {ex.Message}");
        }

        callback?.Invoke(true);
    }

    private void OnAuthFailure(int error, int code, string statusMessage, object cbObject, Action<bool> callback)
    {
        Debug.LogWarning($"Authentication failed: {statusMessage} (code: {code}, error: {error})");
        callback?.Invoke(false);
    }

    public void AuthenticateAnonymous(Action<bool> callback)
    {
        SuccessCallback success = (responseData, cbObject) =>
        {
            OnAuthSuccess(responseData, cbObject, callback);
        };

        FailureCallback failure = (error, code, statusMessage, cbObject) =>
            OnAuthFailure(error, code, statusMessage, cbObject, callback);

        _bc.AuthenticateAnonymous(success, failure);
    }

    public void AuthenticateUser(string username, string password, Action<bool> callback)
    {
        SuccessCallback success = (responseData, cbObject) =>
            OnAuthSuccess(responseData, cbObject, callback);

        FailureCallback failure = (statusMessage, code, error, cbObject) =>
            OnAuthFailure(statusMessage, code, error, cbObject, callback);

        _bc.AuthenticateUniversal(username, password, true, success, failure);
    }

    public void EnableRTT(bool enabled, Action OnSuccess)
    {
        if (enabled)
        {
            SuccessCallback success = (responseData, cbObject) =>
            {
                OnSuccess();
            };
            _bc.RTTService.EnableRTT(success, OnRTTFailed);
        }
        else
        {
            _bc.RTTService.DisableRTT();
        }
    }

    private void OnRTTFailed(int statusCode, int reasonCode, string statusMessage, object cbObject)
    {
        Debug.LogWarning($"RTT disconnected: {statusMessage} (Status Code: {statusCode}, Reason Code: {reasonCode})");

        var activeScene = SceneManager.GetActiveScene().name;

        // TODO: Make Network Handling more robust
        // while in the main menu, if we are not connected show a display message and prompt to reconnect
        if (activeScene == "Main")
        {
            UIManager uiManager = FindObjectOfType<UIManager>();
            if (uiManager != null)
            {
                uiManager.UpdateState(UIManager.State.Login);
            }
        }
        else
        {
            LeaveCurrentLobby();

            SceneManager.LoadScene("Main");
        }
    }

    private List<string> listToJoinWith = new List<string>();
    public void OnRelayFailure(int statusCode, int reasonCode, string statusMessage, object cbObject)
    {
        Debug.LogWarning($"RelayService Connection Failure - statusMessage: {statusCode} code: {reasonCode} error: {statusMessage}");

        // A dropped direct match stays resumable from the main menu
        if (SceneManager.GetActiveScene().name == "Game") HoldDirectMatch();

        PlayerListItemManager.Instance.ClearAll();

        SceneManager.LoadScene("Main");
    }

    public void FindLobby(Action<string> OnEntryId)
    {
        var lobbyParams = CreateLobbyParams(OnEntryId);

        _bc.LobbyService.FindLobby(
            BCManager.LOBBY_ID,
            0,
            1,
            lobbyParams.algo,
            lobbyParams.filters,
            false,
            lobbyParams.extra,
            "all",
            null,
            lobbyParams.success
        );
    }

    public void QuickFindLobby(Action<string> OnEntryId)
    {
        var lobbyParams = CreateLobbyParams(OnEntryId);

        _bc.LobbyService.FindOrCreateLobby(
            BCManager.LOBBY_ID,
            0,
            1,
            lobbyParams.algo,
            lobbyParams.filters,
            false,
            lobbyParams.extra,
            "all",
            lobbyParams.settings,
            null,
            lobbyParams.success
        );
    }

    public void JoinLobby(string lobbyId, Action<string> OnEntryId)
    {
        var lobbyParams = CreateLobbyParams(OnEntryId);

        _bc.LobbyService.JoinLobby(lobbyId,
            true,
            lobbyParams.extra,
            "all",
            null,
            lobbyParams.success
        );
    }

    public void QuickFindLobbyWithPreviousMembers(Action<string> OnEntryId)
    {
        var lobbyParams = CreateLobbyParams(OnEntryId);

        _bc.LobbyService.FindOrCreateLobby(
            BCManager.LOBBY_ID,
            0,
            1,
            lobbyParams.algo,
            lobbyParams.filters,
            false,
            lobbyParams.extra,
            "all",
            lobbyParams.settings,
            listToJoinWith.ToArray(), // list of strings
            lobbyParams.success
        );
    }

    public Dictionary<string, object> GetLobbyExtraData()
    {
        var extra = new Dictionary<string, object>();
        string profileId = bc.Client.ProfileId;
        Color playerColor = PlayerListItemManager.Instance.GetPlayerDataByProfileId(profileId).Color;
        extra["colour"] = ColorUtility.ToHtmlStringRGB(playerColor);
        return extra;
    }

    private LobbyParams CreateLobbyParams(Action<string> OnEntryId)
    {
        // Looking for another lobby gives up the held seat
        ReleaseHeldMatch();

        var algo = new Dictionary<string, object>
        {
            ["strategy"] = "ranged-absolute",
            ["alignment"] = "center",
            ["ranges"] = new List<int> { 1000 }
        };

        var filters = new Dictionary<string, object>();
        filters["appVersion"] = Application.version;

        Dictionary<string, object> extra = GetLobbyExtraData();

        var settings = new Dictionary<string, object>();
        settings["appVersion"] = Application.version;

        SuccessCallback success = (in_response, cbObject) =>
        {
            var response = JsonReader.Deserialize<Dictionary<string, object>>(in_response);
            var data = response["data"] as Dictionary<string, object>;
            if (data != null && data.ContainsKey("entryId"))
            {
                var entryId = data["entryId"] as string;
                OnEntryId?.Invoke(entryId);
            }
        };

        return new LobbyParams
        {
            algo = algo,
            filters = filters,
            extra = extra,
            success = success,
            settings = settings
        };
    }

    public void CreateLobby(Action<string> OnSuccess)
    {
        var lobbyParams = CreateLobbyParams(OnSuccess);

        _bc.LobbyService.CreateLobby(BCManager.LOBBY_ID, 0, false, lobbyParams.extra, "all", lobbyParams.settings, null, lobbyParams.success);
    }

    public void OnGameSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode loadMode)
    {
        StartCoroutine(DelayedConnect());

        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnGameSceneLoaded;
    }

    private IEnumerator DelayedConnect()
    {
        yield return new WaitForSeconds(0.05f);

        Debug.Log("[BCFishNet] DelayedConnect called");

        BCFishNetTransport BCFishNet = FindObjectOfType<BCFishNetTransport>();
        BCFishNet.Config(_bc, RoomAddress, RelayPasscode, CurrentLobbyId, RoomPort, OnRelayFailure, OnLobbyEvent);
        BCFishNet.SetRoomReady(RoomReady);

        if (BCFishNet != null)
        {
            Debug.Log("Found BCFishNetTransport");
            // A resumed player rejoins as a client; the relay moved ownership to a player who stayed
            bool isServer = !_resumingAsClient && LobbyOwnerId == bc.Client.ProfileId;
            _resumingAsClient = false;

            if (BCFishNet.GetConnectionState(isServer) == LocalConnectionState.Stopped)
            {
                BCFishNet.SetServerBindAddress(RoomAddress, IPAddressType.IPv4);
            }

            BCFishNet.StartConnection(isServer);//Start Client
        }
    }
}

public class LobbyParams
{
    public Dictionary<string, object> algo;
    public Dictionary<string, object> filters;
    public Dictionary<string, object> extra;
    public SuccessCallback success;
    public Dictionary<string, object> settings;
}
