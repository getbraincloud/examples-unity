using UnityEngine;
using UnityEngine.SceneManagement;

public class BackBehavior : MonoBehaviour
{
    public void OnMainMenu(bool leaveLobby)
    {
        // Gracefully disconnect using BCFishNetTransport
        var bcFishNetTransport = FindObjectOfType<BCFishNet.BCFishNetTransport>();
        if (bcFishNetTransport != null)
        {
            // A direct match keeps its seat so the main menu can resume it; decided while the transport still knows who's connected
            bool held = leaveLobby && BCManager.Instance.HoldDirectMatch();

            // Call OnDestroy or a custom shutdown if available
            // This will trigger the transport's shutdown logic
            bcFishNetTransport.Shutdown();
            Debug.Log("Closing down the scene");

            if (leaveLobby && !held) BCManager.Instance.LeaveCurrentLobby();
            else if (!leaveLobby)
                PlayerListItemManager.Instance.ClearAll();
        }

        // Give time for disconnect to process
        Invoke("ToMainMenu", TimeUtils.DELAY);
    }

    private void ToMainMenu()
    {
        SceneManager.LoadScene("Main");
    }
}
