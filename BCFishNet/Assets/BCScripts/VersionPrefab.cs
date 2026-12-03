using BCFishNet;
using TMPro;
using UnityEngine;

public class VersionPrefab : MonoBehaviour
{
    [SerializeField] private TMP_Text _appVersionText, _brainCloudVersionText;

    private TMP_Text _relayText;
    private BCFishNetTransport _transport;

    private void Start()
    {
        _appVersionText.text = "App:" + Application.version;
        _brainCloudVersionText.text = "bC:" + BCManager.Instance.bc.Client.BrainCloudClientVersion;

        // Cloned so it joins the overlay's layout with the same style
        _relayText = Instantiate(_appVersionText, _appVersionText.transform.parent);
        _relayText.name = "relayVia";
        _relayText.text = string.Empty;
    }

    private void Update()
    {
        if (_relayText == null) return;
        if (_transport == null) _transport = FindObjectOfType<BCFishNetTransport>();
        string via = _transport != null ? _transport.ConnectedVia : string.Empty;
        _relayText.text = string.IsNullOrEmpty(via) ? string.Empty : "Relay:" + via;
    }
}
