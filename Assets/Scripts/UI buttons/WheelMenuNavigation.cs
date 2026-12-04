using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class WheelMenuNavigation : MonoBehaviour
{
    private const string SdlLib = "SDL3";

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_PumpEvents();

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SDL_GetJoysticks(out int count);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SDL_OpenJoystick(uint instanceId);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_CloseJoystick(IntPtr joystick);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SDL_JoystickConnected(IntPtr joystick);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int SDL_GetNumJoystickButtons(IntPtr joystick);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SDL_GetJoystickButton(IntPtr joystick, int button);

    [DllImport(SdlLib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_free(IntPtr mem);

    [Header("Главное меню (сверху вниз)")]
    [SerializeField] private List<Button> mainMenuButtons = new List<Button>();

    [Header("Настройки")]
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private Button backToMenuButton;

    [Header("Кнопки на руле (SDL3)")]
    [SerializeField] private int upButton = 3;      // Y -> joystickbutton3
    [SerializeField] private int downButton = 0;    // A -> joystickbutton0
    [SerializeField] private int leftButton = 2;    // X -> joystickbutton2
    [SerializeField] private int rightButton = 1;   // B -> joystickbutton1
    [SerializeField] private int confirmButton = 4; // Вверх -> joystickbutton4

    [Header("Настройки отклика и слайдера")]
    [SerializeField] private float repeatDelay = 0.35f;
    [SerializeField] private float repeatRate = 0.14f;
    [SerializeField] private float sliderStep = 0.08f;

    private IntPtr currentJoystick = IntPtr.Zero;
    private float rescanTimer;
    private bool prevConfirm;
    private int lastDir; // -1: влево/вверх, 0: нет, 1: вправо/вниз
    private float holdTimer;

    private int mode; // 0 = ничего не задано, 1 = главное меню, 2 = настройки
    private int menuIndex;
    private bool settingsOnSlider = true;

    void OnEnable()
    {
        DetectModeAndInit();
        TryOpenJoystick();
    }

    void OnDisable()
    {
        CloseJoystick();
    }

    void OnDestroy()
    {
        CloseJoystick();
    }

    void DetectModeAndInit()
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

    void SyncMainMenuSelection()
    {
        if (EventSystem.current == null || mainMenuButtons == null || mainMenuButtons.Count == 0)
            return;

        menuIndex = Mathf.Clamp(menuIndex, 0, mainMenuButtons.Count - 1);
        Button btn = mainMenuButtons[menuIndex];
        if (btn != null)
            EventSystem.current.SetSelectedGameObject(btn.gameObject);
    }

    void SyncSettingsSelection()
    {
        if (EventSystem.current == null)
            return;

        if (settingsOnSlider && volumeSlider != null)
            EventSystem.current.SetSelectedGameObject(volumeSlider.gameObject);
        else if (backToMenuButton != null)
            EventSystem.current.SetSelectedGameObject(backToMenuButton.gameObject);
    }

    void TryOpenJoystick()
    {
        if (currentJoystick != IntPtr.Zero)
        {
            if (SDL_JoystickConnected(currentJoystick))
                return;

            CloseJoystick();
        }

        IntPtr listPtr = IntPtr.Zero;
        try
        {
            listPtr = SDL_GetJoysticks(out int count);
            if (listPtr == IntPtr.Zero || count <= 0)
                return;

            int[] ids = new int[count];
            Marshal.Copy(listPtr, ids, 0, count);

            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] <= 0) continue;

                IntPtr opened = SDL_OpenJoystick((uint)ids[i]);
                if (opened != IntPtr.Zero && SDL_JoystickConnected(opened))
                {
                    currentJoystick = opened;
                    return;
                }

                if (opened != IntPtr.Zero)
                    SDL_CloseJoystick(opened);
            }
        }
        catch
        {
        }
        finally
        {
            if (listPtr != IntPtr.Zero)
                SDL_free(listPtr);
        }
    }

    void CloseJoystick()
    {
        if (currentJoystick != IntPtr.Zero)
        {
            try
            {
                SDL_CloseJoystick(currentJoystick);
            }
            catch
            {
            }
            currentJoystick = IntPtr.Zero;
        }
    }

    bool IsButtonPressed(IntPtr joy, int buttonIndex)
    {
        if (joy == IntPtr.Zero || buttonIndex < 0)
            return false;

        try
        {
            if (!SDL_JoystickConnected(joy))
                return false;

            int count = SDL_GetNumJoystickButtons(joy);
            return buttonIndex < count && SDL_GetJoystickButton(joy, buttonIndex);
        }
        catch
        {
            return false;
        }
    }

    void Update()
    {
        if (mode == 0)
            return;

        try
        {
            SDL_PumpEvents();
        }
        catch
        {
            return;
        }

        if (currentJoystick == IntPtr.Zero || !SDL_JoystickConnected(currentJoystick))
        {
            rescanTimer += Time.deltaTime;
            if (rescanTimer >= 1f)
            {
                rescanTimer = 0f;
                TryOpenJoystick();
            }
            return;
        }

        bool up = IsButtonPressed(currentJoystick, upButton);
        bool down = IsButtonPressed(currentJoystick, downButton);
        bool left = IsButtonPressed(currentJoystick, leftButton);
        bool right = IsButtonPressed(currentJoystick, rightButton);
        bool confirm = IsButtonPressed(currentJoystick, confirmButton);

        if (confirm && !prevConfirm)
            TriggerConfirm();

        prevConfirm = confirm;

        HandleDirectionalInput(up, down, left, right);
    }

    void HandleDirectionalInput(bool up, bool down, bool left, bool right)
    {
        int dir = 0;
        bool horizontal = false;

        if (mode == 1)
        {
            if (up) dir = -1;
            else if (down) dir = 1;
        }
        else if (mode == 2)
        {
            if (left) { dir = -1; horizontal = true; }
            else if (right) { dir = 1; horizontal = true; }
            else if (up) { dir = -1; horizontal = false; }
            else if (down) { dir = 1; horizontal = false; }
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
            holdTimer -= Time.deltaTime;
            if (holdTimer <= 0f)
            {
                holdTimer = repeatRate;
                ApplyDirection(dir, horizontal);
            }
        }
    }

    void ApplyDirection(int dir, bool horizontal)
    {
        if (mode == 1)
        {
            if (mainMenuButtons == null || mainMenuButtons.Count == 0) return;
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
                    volumeSlider.value = Mathf.Clamp(volumeSlider.value + delta, volumeSlider.minValue, volumeSlider.maxValue);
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

    void TriggerConfirm()
    {
        if (mode == 1)
        {
            if (mainMenuButtons == null || mainMenuButtons.Count == 0) return;
            int idx = Mathf.Clamp(menuIndex, 0, mainMenuButtons.Count - 1);
            Button btn = mainMenuButtons[idx];
            if (btn != null && btn.interactable)
                btn.onClick.Invoke();
            return;
        }

        if (mode == 2 && !settingsOnSlider && backToMenuButton != null && backToMenuButton.interactable)
        {
            backToMenuButton.onClick.Invoke();
        }
    }
}