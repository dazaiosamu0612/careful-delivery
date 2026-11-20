using UnityEngine;
using G29Device = LogitechG29.Runtime.LogitechG29;

public class CarInputManager : MonoBehaviour
{
    private enum ControlDevice { Keyboard, LogitechG29, MOZA }

    private ControlDevice selectedDevice = ControlDevice.Keyboard;
    private G29Device logitechDevice;

    public float Steering { get; private set; }
    public float Throttle { get; private set; }
    public float Brake { get; private set; }
    public float Reverse { get; private set; }

    public bool MozaConnected { get; private set; }
    public bool LogitechConnected { get; private set; }

    public string SelectedDeviceName
    {
        get
        {
            switch (selectedDevice)
            {
                case ControlDevice.MOZA: return "MOZA";
                case ControlDevice.LogitechG29: return "Logitech G29";
                default: return "Клавиатура";
            }
        }
    }

    private void Update()
    {
        DetectDevices();
        ReadSelectedDevice();
    }

    private void DetectDevices()
    {
        MozaConnected = MOZA.MozaWheelInput.IsConnected;

        logitechDevice = null;
        LogitechConnected = false;

        var devices = G29Device.All;
        for (int i = 0; i < devices.Count; i++)
        {
            if (devices[i] != null && devices[i].IsConnected)
            {
                logitechDevice = devices[i];
                LogitechConnected = true;
                break;
            }
        }

        ControlDevice previousDevice = selectedDevice;

        if (MozaConnected) selectedDevice = ControlDevice.MOZA;
        else if (LogitechConnected) selectedDevice = ControlDevice.LogitechG29;
        else selectedDevice = ControlDevice.Keyboard;

        if (previousDevice != selectedDevice)
            Debug.Log("Выбрано устройство: " + SelectedDeviceName);
    }

    private void ReadSelectedDevice()
    {
        switch (selectedDevice)
        {
            case ControlDevice.MOZA: ReadMoza(); break;
            case ControlDevice.LogitechG29: ReadLogitech(); break;
            default: ReadKeyboard(); break;
        }
    }

    private void ReadMoza()
    {
        Steering = Mathf.Clamp(MOZA.MozaWheelInput.Steering, -1f, 1f);
        Throttle = Mathf.Clamp01(MOZA.MozaWheelInput.Throttle);
        Brake = Mathf.Clamp01(MOZA.MozaWheelInput.Brake);
        Reverse = Mathf.Clamp01(MOZA.MozaWheelInput.Clutch);
    }

    private void ReadLogitech()
    {
        if (logitechDevice == null) { ReadKeyboard(); return; }
        Steering = Mathf.Clamp(logitechDevice.Steering.ReadValue(), -1f, 1f);
        Throttle = Mathf.Clamp01(logitechDevice.Throttle.ReadValue());
        Brake = Mathf.Clamp01(logitechDevice.Brake.ReadValue());
        Reverse = Mathf.Clamp01(logitechDevice.Clutch.ReadValue());
    }

    private void ReadKeyboard()
    {
        Steering = 0f;
        if (Input.GetKey(KeyCode.A)) Steering -= 1f;
        if (Input.GetKey(KeyCode.D)) Steering += 1f;
        Throttle = Input.GetKey(KeyCode.W) ? 1f : 0f;
        Brake = Input.GetKey(KeyCode.S) ? 1f : 0f;
        Reverse = Input.GetKey(KeyCode.Q) ? 1f : 0f;
    }

    public string GetDebugText()
    {
        string moza = MozaConnected ? "Подключена" : "Нет";
        string logi = LogitechConnected ? "Подключён" : "Нет";

        return $"УПРАВЛЕНИЕ\nMOZA: {moza}\nG29: {logi}\nАктивное: {SelectedDeviceName}\n\n" +
               $"Руль: {Steering:F2}\nГаз: {Throttle:F2}\nТормоз: {Brake:F2}";
    }
}