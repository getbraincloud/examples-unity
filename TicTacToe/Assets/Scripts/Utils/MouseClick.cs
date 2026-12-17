using UnityEngine;
using UnityEngine.InputSystem;

public class MouseClick : MonoBehaviour
{
    public App App;
    public int GridIndex;

    public void Start()
    {
        App = gameObject.transform.parent.GetComponent<GameScene>().App;
    }


    // OnMouseOver/OnMouseDown aren't sent when the Input System is the only active input handler,
    // so check for a pointer press and raycast to this square instead.
    private void Update()
    {
        Pointer pointer = Pointer.current; // mouse, pen or touch
        if (pointer == null || !pointer.press.wasPressedThisFrame) return;
        if (!IsUnderPointer(pointer.position.ReadValue())) return;

        var board = gameObject.transform.parent;
        var boardScript = board.GetComponent<TicTacToe>();

        if (boardScript.AvailableSlot(GridIndex)) boardScript.PlayTurn(GridIndex, App.WhosTurn);
    }

    private bool IsUnderPointer(Vector2 screenPos)
    {
        foreach (Camera cam in Camera.allCameras)
        {
            // Two-player mode splits the screen, so only raycast from the camera whose viewport was clicked
            if (!cam.pixelRect.Contains(screenPos)) continue;

            if (Physics.Raycast(cam.ScreenPointToRay(screenPos), out RaycastHit hit, cam.farClipPlane, cam.cullingMask)
                && hit.collider.gameObject == gameObject)
                return true;
        }

        return false;
    }
}
