using UnityEngine.InputSystem;

/// <summary>
/// Input System replacements for the old UnityEngine.Input calls used in Bombers.
/// Keyboard and pointer checks return false when that device isn't present.
/// </summary>
public static class GameInput
{
    #region Keyboard
    public static bool GetKey(Key key)
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && keyboard[key].isPressed;
    }

    public static bool GetKeyDown(Key key)
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && keyboard[key].wasPressedThisFrame;
    }

    public static bool GetKeyUp(Key key)
    {
        Keyboard keyboard = Keyboard.current;
        return keyboard != null && keyboard[key].wasReleasedThisFrame;
    }
    #endregion

    #region Pointer
    // Mouse, pen or primary touch; the old GetMouseButton*(0) also reacted to touches on mobile.
    public static bool GetPointerDown()
    {
        Pointer pointer = Pointer.current;
        return pointer != null && pointer.press.wasPressedThisFrame;
    }

    public static bool GetPointerUp()
    {
        Pointer pointer = Pointer.current;
        return pointer != null && pointer.press.wasReleasedThisFrame;
    }
    #endregion

    #region Gameplay
    // Replace the Input Manager axes Horizontal, Vertical, Fire1, Fire1-XB1 and Fire2.
    private static readonly InputAction s_turn = CreateTurnAction();
    private static readonly InputAction s_accelerate = CreateButtonAction("Accelerate",
        "<Keyboard>/w", "<Keyboard>/upArrow", "<Gamepad>/leftTrigger", "<Gamepad>/buttonSouth");
    private static readonly InputAction s_fire = CreateButtonAction("Fire",
        "<Keyboard>/leftCtrl", "<Mouse>/leftButton", "<Gamepad>/rightTrigger", "<Gamepad>/buttonWest");
    private static readonly InputAction s_dropBomb = CreateButtonAction("DropBomb",
        "<Keyboard>/leftAlt", "<Mouse>/rightButton", "<Gamepad>/rightShoulder", "<Gamepad>/buttonEast");

    /// <summary>-1 is turn left, 1 is turn right.</summary>
    public static float Turn => Enabled(s_turn).ReadValue<float>();

    public static bool IsAccelerating => Enabled(s_accelerate).IsPressed();

    public static bool IsFiring => Enabled(s_fire).IsPressed();

    public static bool DropBombPressed => Enabled(s_dropBomb).WasPressedThisFrame();

    private static InputAction CreateTurnAction()
    {
        var action = new InputAction("Turn", InputActionType.Value, expectedControlType: "Axis");
        action.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
        action.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
        action.AddBinding("<Gamepad>/leftStick/x").WithProcessor("axisDeadzone(min=0.19)");
        action.AddBinding("<Gamepad>/dpad/x");
        return action;
    }

    private static InputAction CreateButtonAction(string name, params string[] bindings)
    {
        var action = new InputAction(name, InputActionType.Button);
        foreach (string binding in bindings)
        {
            action.AddBinding(binding);
        }
        return action;
    }

    // Enabled on first use (and again if the Input System disabled it, e.g. after leaving Play Mode).
    private static InputAction Enabled(InputAction action)
    {
        if (!action.enabled)
        {
            action.Enable();
        }
        return action;
    }
    #endregion
}
