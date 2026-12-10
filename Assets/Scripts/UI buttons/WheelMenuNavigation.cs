using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class WheelMenuNavigation : MonoBehaviour
{
    [Header("Главное меню (сверху вниз)")]
    [SerializeField] private List<Button> mainMenuButtons = new List<Button>();

    [Header("Настройки")]
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private Button backToMenuButton;

    [Header("Кнопки на руле (KeyCode)")]
    [SerializeField] private KeyCode upKey = KeyCode.JoystickButton3;
    [SerializeField] private KeyCode downKey = KeyCode.JoystickButton0;
    [SerializeField] private KeyCode leftKey = KeyCode.JoystickButton2;
    [SerializeField] private KeyCode rightKey = KeyCode.JoystickButton1;
    [SerializeField] private KeyCode confirmKey = KeyCode.JoystickButton4;

    [Header("Проверка с клавиатуры")]
    [SerializeField] private bool enableKeyboardTest = true;
    [SerializeField] private KeyCode keyboardUpKey = KeyCode.UpArrow;
    [SerializeField] private KeyCode keyboardDownKey = KeyCode.DownArrow;
    [SerializeField] private KeyCode keyboardLeftKey = KeyCode.LeftArrow;
    [SerializeField] private KeyCode keyboardRightKey = KeyCode.RightArrow;
    [SerializeField] private KeyCode keyboardConfirmKey = KeyCode.Return;

    [Header("Настройки отклика и слайдера")]
    [SerializeField] private float repeatDelay = 0.35f;
    [SerializeField] private float repeatRate = 0.14f;
    [SerializeField] private float sliderStep = 0.08f;

    private int mode; // 0 = ничего не задано, 1 = список кнопок, 2 = настройки
    private int menuIndex;
    private bool settingsOnSlider = true;

    private int lastDir; // -1: влево/вверх, 0: нет, 1: вправо/вниз
    private float holdTimer;
    private bool prevConfirm;

    private void OnEnable()
    {
        DetectModeAndInit();
    }

    private void DetectModeAndInit()
    {
        lastDir = 0;
        holdTimer = 0f;
        prevConfirm = false;

        if (mainMenuButtons != null && mainMenuButtons.Count > 0)
        {
            mode = 1;
            menuIndex = 0;
            SyncMainMenuSelection();
            return;
        }

        if (volumeSlider != null || backToMenuButton != null)
        {
            mode = 2;
            settingsOnSlider = volumeSlider != null;
            SyncSettingsSelection();
            return;
        }

        mode = 0;
    }

    private void SyncMainMenuSelection()
    {
        if (EventSystem.current == null || mainMenuButtons == null || mainMenuButtons.Count == 0)
            return;

        menuIndex = Mathf.Clamp(menuIndex, 0, mainMenuButtons.Count - 1);
        Button btn = mainMenuButtons[menuIndex];
        if (btn != null && btn.gameObject.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(btn.gameObject);
    }

    private void SyncSettingsSelection()
    {
        if (EventSystem.current == null)
            return;

        if (settingsOnSlider && volumeSlider != null && volumeSlider.gameObject.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(volumeSlider.gameObject);
        else if (backToMenuButton != null && backToMenuButton.gameObject.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(backToMenuButton.gameObject);
    }

    private void Update()
    {
        if (mode == 0)
            return;

        bool up = IsKeyHeld(upKey) || (enableKeyboardTest && (Input.GetKey(keyboardUpKey) || Input.GetKey(KeyCode.W)));
        bool down = IsKeyHeld(downKey) || (enableKeyboardTest && (Input.GetKey(keyboardDownKey) || Input.GetKey(KeyCode.S)));
        bool left = IsKeyHeld(leftKey) || (enableKeyboardTest && (Input.GetKey(keyboardLeftKey) || Input.GetKey(KeyCode.A)));
        bool right = IsKeyHeld(rightKey) || (enableKeyboardTest && (Input.GetKey(keyboardRightKey) || Input.GetKey(KeyCode.D)));
        bool confirm = IsKeyHeld(confirmKey) || (enableKeyboardTest && (Input.GetKey(keyboardConfirmKey)
                                                                       || Input.GetKey(KeyCode.KeypadEnter)
                                                                       || Input.GetKey(KeyCode.Space)));

        if (confirm && !prevConfirm)
            TriggerConfirm();

        prevConfirm = confirm;

        HandleDirectionalInput(up, down, left, right);
    }

    private static bool IsKeyHeld(KeyCode key)
    {
        return key != KeyCode.None && Input.GetKey(key);
    }

    private void HandleDirectionalInput(bool up, bool down, bool left, bool right)
    {
        int dir = 0;
        bool horizontal = false;

        if (mode == 1)
        {
            if (up && !down) dir = -1;
            else if (down && !up) dir = 1;
        }
        else if (mode == 2)
        {
            if (left && !right) { dir = -1; horizontal = true; }
            else if (right && !left) { dir = 1; horizontal = true; }
            else if (up && !down) { dir = -1; horizontal = false; }
            else if (down && !up) { dir = 1; horizontal = false; }
        }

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
            ApplyDirection(dir, horizontal);
        }
        else
        {
            holdTimer -= Time.unscaledDeltaTime;
            if (holdTimer <= 0f)
            {
                holdTimer = repeatRate;
                ApplyDirection(dir, horizontal);
            }
        }
    }

    private void ApplyDirection(int dir, bool horizontal)
    {
        if (mode == 1)
        {
            if (mainMenuButtons == null || mainMenuButtons.Count == 0)
                return;

            menuIndex = Mathf.Clamp(menuIndex + dir, 0, mainMenuButtons.Count - 1);
            SyncMainMenuSelection();
            return;
        }

        if (mode == 2)
        {
            if (horizontal)
            {
                if (settingsOnSlider && volumeSlider != null)
                {
                    float range = volumeSlider.maxValue - volumeSlider.minValue;
                    float delta = dir * sliderStep * (volumeSlider.wholeNumbers ? 1f : range);
                    volumeSlider.value = Mathf.Clamp(
                        volumeSlider.value + delta,
                        volumeSlider.minValue,
                        volumeSlider.maxValue
                    );
                }
            }
            else
            {
                if (dir < 0 && volumeSlider != null)
                    settingsOnSlider = true;
                else if (dir > 0 && backToMenuButton != null)
                    settingsOnSlider = false;
                else
                    settingsOnSlider = !settingsOnSlider;

                SyncSettingsSelection();
            }
        }
    }

    private void TriggerConfirm()
    {
        if (mode == 1)
        {
            if (mainMenuButtons == null || mainMenuButtons.Count == 0)
                return;

            int idx = Mathf.Clamp(menuIndex, 0, mainMenuButtons.Count - 1);
            Button btn = mainMenuButtons[idx];
            if (btn != null && btn.interactable && btn.gameObject.activeInHierarchy)
                btn.onClick.Invoke();
            return;
        }

        if (mode == 2 && !settingsOnSlider && backToMenuButton != null
            && backToMenuButton.interactable && backToMenuButton.gameObject.activeInHierarchy)
        {
            backToMenuButton.onClick.Invoke();
        }
    }
}