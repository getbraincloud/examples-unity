using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class LobbyIdDisplay : MonoBehaviour
{
    [SerializeField] private TMPro.TMP_Text _lobbyIdText, _lobbyPinText;
    // Start is called before the first frame update
    void Start()
    {
        _lobbyIdText.text = "Lobby Name: " + BCManager.Instance.CurrentLobbyId;
        UpdatePin();
    }
    void Update()
    {
        UpdatePin();
    }

    // Non join-in-progress lobbies have no PIN
    private void UpdatePin()
    {
        string pin = BCManager.Instance.CurrentLobbyPin;
        _lobbyPinText.text = string.IsNullOrEmpty(pin) ? string.Empty : "Lobby Pin: " + pin;
    }
}
