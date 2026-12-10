using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class FinishMenuWheelNav : MonoBehaviour
{
    [Header("Кнопки итогового меню (по порядку)")]
    [SerializeField] private List<Button> menuButtons = new List<Button>();

    [Header("Кнопки на руле (KeyCode)")]
    [SerializeField] private KeyCode upKey = KeyCode.JoystickButton3;
    [SerializeField] private KeyCode downKey = KeyCode.JoystickButton0;
    [SerializeField] private KeyCode confirmKey = KeyCode.JoystickButton4;

    [Header("Доп. кнопки Input Manager (опционально)")]
    [SerializeField] private string upButtonName = "";
    [SerializeField] private string downButtonName = "";
    [SerializeField] private string confirmButtonName = "";

    [Header("Задержка повтора")]
    [SerializeField] private float repeatDelay = 0.35f;
    [SerializeField] private float repeatRate = 0.15f;

    private int currentIndex;
    private int lastDir;
    private float holdTimer;
    private bool prevConfirm;

    private void OnEnable()
    {
        currentIndex = 0;
        lastDir = 0;
        holdTimer = 0f;
        prevConfirm = false;
        SyncSelection();
    }

    private void Update()
    {
        if (menuButtons == null || menuButtons.Count == 0)
            return;

        bool up = IsPressed(upKey, upButtonName);
        bool down = IsPressed(downKey, downButtonName);
        bool confirm = IsPressed(confirmKey, confirmButtonName);

        if (confirm && !prevConfirm)
            ConfirmCurrent();
        prevConfirm = confirm;

        int dir = 0;
        if (up && !down) dir = -1;
        else if (down && !up) dir = 1;

        if (dir == 0)
        {
            lastDir = 0;
            holdTimer = 0f;
            return;
        }

        if (dir != lastDir)
        {
            lastDir = dir;
            holdTimer = repeatDelay;
            StepIndex(dir);
        }
        else
        {
            holdTimer -= Time.unscaledDeltaTime;
            if (holdTimer <= 0f)
            {
                holdTimer = repeatRate;
                StepIndex(dir);
            }
        }
    }

    private static bool IsPressed(KeyCode key, string inputButtonName)
    {
        if (key != KeyCode.None && Input.GetKey(key))
            return true;

        if (!string.IsNullOrWhiteSpace(inputButtonName))
        {
            try
            {
                return Input.GetButton(inputButtonName);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    private void StepIndex(int dir)
    {
        if (menuButtons.Count == 0)
            return;

        currentIndex = (currentIndex + dir + menuButtons.Count) % menuButtons.Count;
        SyncSelection();
    }

    private void SyncSelection()
    {
        if (EventSystem.current == null || menuButtons == null || menuButtons.Count == 0)
            return;

        currentIndex = Mathf.Clamp(currentIndex, 0, menuButtons.Count - 1);
        Button btn = menuButtons[currentIndex];
        if (btn != null && btn.gameObject.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(btn.gameObject);
    }

    private void ConfirmCurrent()
    {
        if (menuButtons == null || menuButtons.Count == 0)
            return;

        currentIndex = Mathf.Clamp(currentIndex, 0, menuButtons.Count - 1);
        Button btn = menuButtons[currentIndex];
        if (btn != null && btn.interactable && btn.gameObject.activeInHierarchy)
            btn.onClick.Invoke();
    }
}