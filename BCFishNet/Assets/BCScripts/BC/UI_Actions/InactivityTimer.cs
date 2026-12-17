using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;

public class InactivityTimer : MonoBehaviour
{
    [SerializeField] private TMP_Text countdownString;
    [SerializeField] private TMP_Text countdownStringParent;
    [SerializeField] private float inactivityDuration = 3f;
    private float timer = 0f;
    private float visibleCountdown = 57f;
    private Vector2 lastMousePosition;
    private bool isInactive = false;

    private void Start()
    {
        lastMousePosition = GetPointerPosition();
        timer = inactivityDuration;
        countdownStringParent = countdownString.transform.parent.GetComponent<TMP_Text>();
    }

    private static Vector2 GetPointerPosition()
    {
        // Mouse, pen or touch; stays put if there's no pointer device
        return Pointer.current != null ? Pointer.current.position.ReadValue() : Vector2.zero;
    }

    private void Update()
    {
        Vector2 pointerPosition = GetPointerPosition();
        if (pointerPosition != lastMousePosition)
        {
            timer = inactivityDuration;
            lastMousePosition = pointerPosition;
            if (isInactive)
            {
                isInactive = false;
                visibleCountdown = 57f;
            }
        }
        else
        {
            timer -= Time.deltaTime;
            if (timer <= 0f && !isInactive)
            {
                isInactive = true;
                visibleCountdown = 57f;
            }
        }

        if (!isInactive)
        {
            if (countdownString != null)
                countdownString.text = "";
            if (countdownStringParent != null)
                countdownStringParent.text = "";
        }
        else
        {
            if (visibleCountdown > 0f)
            {
                visibleCountdown -= Time.deltaTime;
                if (visibleCountdown < 0f) visibleCountdown = 0f;
            }
            if (countdownString != null)
                countdownString.text = TimerUtils.FormatTime(visibleCountdown);
            if (countdownStringParent != null)
                countdownStringParent.text = "Disconnecting in";
        }
    }
}
