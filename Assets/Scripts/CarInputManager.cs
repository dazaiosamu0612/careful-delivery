
using UnityEngine;

public class CarInputManager : MonoBehaviour
{
    public enum PedalSource
    {
        MozaSDK,
        UnityInputManager
    }

    public float Steering { get; private set; }
    public float Throttle { get; private set; }
    public float Brake { get; private set; }
    public float Reverse { get; private set; }

    public bool MozaConnected { get; private set; }
    public bool IsCalibrated { get; private set; }
    public string ActiveDevice { get; private set; }

    public bool SDKConnected =>
        MOZA.MozaWheelInput.IsConnected;

    public float RawSteering => rawSteering;
    public float RawThrottle => rawThrottle;
    public float RawBrake => rawBrake;

    [Header("Input Axes")]
    [SerializeField] private string steerAxisName = "Horizontal";
    [SerializeField] private string throttleAxisName = "Throttle4DOF";
    [SerializeField] private string brakeAxisName = "Brake4DOF";

    [Header("Pedal Source")]
    [SerializeField]
    private PedalSource pedalSource =
        PedalSource.MozaSDK;

    [Header("Steering Calibration")]
    [SerializeField] private float calibrationDuration = 1f;
    [SerializeField] private float steeringLeft = -1f;
    [SerializeField] private float steeringRight = 1f;
    [SerializeField] private bool invertSteering = false;

    [Header("Steering Settings")]
    [SerializeField] private float steeringDeadZone = 0.025f;
    [SerializeField] private float steeringSmooth = 15f;
    [SerializeField] private float steeringSensitivity = 1f;

    [Header("Pedals")]
    [SerializeField] private float pedalDeadZone = 0.05f;

    [Header("MOZA SDK Pedals")]
    [SerializeField] private bool invertSDKThrottle = false;
    [SerializeField] private bool invertSDKBrake = false;

    [Header("Unity Input Manager Pedals")]
    [SerializeField] private bool invertThrottle = true;
    [SerializeField] private bool invertBrake = true;

    private float rawSteering;
    private float rawThrottle;
    private float rawBrake;

    private float steeringCenter;
    private float filteredSteering;

    private float throttleRest;
    private float brakeRest;

    private float throttleEnd;
    private float brakeEnd;

    private float calibrationTimer;
    private float calibrationSum;
    private float throttleSum;
    private float brakeSum;

    private int calibrationSamples;

    private bool wasConnected;
    private bool steeringAxisAvailable;
    private bool unityPedalsAvailable;
    private bool previousSDKConnection;

    private PedalSource previousPedalSource;

    private const string LeftKey = "MozaSteeringLeft";
    private const string RightKey = "MozaSteeringRight";

    private string ThrottleKey =>
        "MozaThrottleEnd_" + pedalSource;

    private string BrakeKey =>
        "MozaBrakeEnd_" + pedalSource;

    private void Start()
    {
        steeringLeft = PlayerPrefs.GetFloat(
            LeftKey, steeringLeft
        );

        steeringRight = PlayerPrefs.GetFloat(
            RightKey, steeringRight
        );

        steeringAxisAvailable = CheckAxis(steerAxisName);

        previousPedalSource = pedalSource;

        LoadPedalSettings();
    }

    private void Update()
    {
        MozaConnected = DetectMoza();

        ActiveDevice = MozaConnected
            ? "MOZA"
            : "MOZA not connected";

        if (!MozaConnected || !steeringAxisAvailable)
        {
            ResetInput();
            return;
        }

        bool sourceChanged =
            previousPedalSource != pedalSource;

        if (sourceChanged)
        {
            previousPedalSource = pedalSource;
            LoadPedalSettings();
        }

        bool sdkReconnected =
            pedalSource == PedalSource.MozaSDK &&
            SDKConnected &&
            !previousSDKConnection;

        previousSDKConnection = SDKConnected;

        if (!wasConnected ||
            sourceChanged ||
            sdkReconnected)
        {
            wasConnected = true;
            BeginCalibration();
        }

        rawSteering = Input.GetAxisRaw(steerAxisName);

        if (invertSteering)
            rawSteering = -rawSteering;

        bool pedalsReady = ReadPedals();

        if (!pedalsReady)
        {
            StopInput();
            IsCalibrated = false;
            wasConnected = false;
            return;
        }

        HandleCalibrationKeys();

        if (!IsCalibrated)
        {
            CalibrateCenter();
            return;
        }

        UpdateSteering();
        UpdatePedals();
    }

    private bool DetectMoza()
    {
        string[] devices = Input.GetJoystickNames();

        foreach (string device in devices)
        {
            if (string.IsNullOrEmpty(device))
                continue;

            if (device.IndexOf(
                "MOZA",
                System.StringComparison.OrdinalIgnoreCase
            ) >= 0)
            {
                return true;
            }
        }

        return SDKConnected;
    }

    private bool CheckAxis(string axisName)
    {
        try
        {
            Input.GetAxisRaw(axisName);
            return true;
        }
        catch (System.Exception exception)
        {
            Debug.LogError(
                "Input axis error: " +
                axisName + " | " +
                exception.Message
            );

            return false;
        }
    }

    private void LoadPedalSettings()
    {
        float defaultThrottleEnd;
        float defaultBrakeEnd;

        if (pedalSource == PedalSource.MozaSDK)
        {
            defaultThrottleEnd =
                invertSDKThrottle ? 0f : 1f;

            defaultBrakeEnd =
                invertSDKBrake ? 0f : 1f;
        }
        else
        {
            unityPedalsAvailable =
                CheckAxis(throttleAxisName) &&
                CheckAxis(brakeAxisName);

            defaultThrottleEnd =
                invertThrottle ? -1f : 1f;

            defaultBrakeEnd =
                invertBrake ? -1f : 1f;
        }

        throttleEnd = PlayerPrefs.GetFloat(
            ThrottleKey,
            defaultThrottleEnd
        );

        brakeEnd = PlayerPrefs.GetFloat(
            BrakeKey,
            defaultBrakeEnd
        );
    }

    private bool ReadPedals()
    {
        if (pedalSource == PedalSource.MozaSDK)
        {
            if (!SDKConnected)
            {
                rawThrottle = 0f;
                rawBrake = 0f;
                return false;
            }

            rawThrottle = Mathf.Clamp01(
                MOZA.MozaWheelInput.Throttle
            );

            rawBrake = Mathf.Clamp01(
                MOZA.MozaWheelInput.Brake
            );
        }
        else
        {
            if (!unityPedalsAvailable)
            {
                rawThrottle = 0f;
                rawBrake = 0f;
                return false;
            }

            rawThrottle = Input.GetAxisRaw(
                throttleAxisName
            );

            rawBrake = Input.GetAxisRaw(
                brakeAxisName
            );
        }

        if (float.IsNaN(rawThrottle) ||
            float.IsInfinity(rawThrottle) ||
            float.IsNaN(rawBrake) ||
            float.IsInfinity(rawBrake))
        {
            return false;
        }

        return true;
    }

    private void HandleCalibrationKeys()
    {
        if (Input.GetKeyDown(KeyCode.F2))
        {
            BeginCalibration();
            return;
        }

        if (!IsCalibrated)
            return;

        if (Input.GetKeyDown(KeyCode.F6))
        {
            if (rawSteering < steeringCenter - 0.01f)
            {
                steeringLeft = rawSteering;

                PlayerPrefs.SetFloat(
                    LeftKey, steeringLeft
                );

                PlayerPrefs.Save();
            }
        }

        if (Input.GetKeyDown(KeyCode.F7))
        {
            if (rawSteering > steeringCenter + 0.01f)
            {
                steeringRight = rawSteering;

                PlayerPrefs.SetFloat(
                    RightKey, steeringRight
                );

                PlayerPrefs.Save();
            }
        }

        if (Input.GetKeyDown(KeyCode.F8))
        {
            if (Mathf.Abs(
                rawThrottle - throttleRest
            ) > 0.05f)
            {
                throttleEnd = rawThrottle;

                PlayerPrefs.SetFloat(
                    ThrottleKey, throttleEnd
                );

                PlayerPrefs.Save();
            }
        }

        if (Input.GetKeyDown(KeyCode.F9))
        {
            if (Mathf.Abs(
                rawBrake - brakeRest
            ) > 0.05f)
            {
                brakeEnd = rawBrake;

                PlayerPrefs.SetFloat(
                    BrakeKey, brakeEnd
                );

                PlayerPrefs.Save();
            }
        }
    }

    private void BeginCalibration()
    {
        IsCalibrated = false;

        calibrationTimer = 0f;
        calibrationSum = 0f;
        throttleSum = 0f;
        brakeSum = 0f;
        calibrationSamples = 0;

        StopInput();
    }

    private void CalibrateCenter()
    {
        StopInput();

        calibrationTimer += Time.unscaledDeltaTime;

        calibrationSum += rawSteering;
        throttleSum += rawThrottle;
        brakeSum += rawBrake;

        calibrationSamples++;

        if (calibrationTimer <
            Mathf.Max(0.1f, calibrationDuration))
        {
            return;
        }

        steeringCenter =
            calibrationSum / calibrationSamples;

        throttleRest =
            throttleSum / calibrationSamples;

        brakeRest =
            brakeSum / calibrationSamples;

        IsCalibrated = true;

        Debug.Log(
            "MOZA calibration completed." +
            " Steering center: " + steeringCenter +
            " Throttle rest: " + throttleRest +
            " Brake rest: " + brakeRest
        );
    }

    private void UpdateSteering()
    {
        float leftRange =
            steeringCenter - steeringLeft;

        float rightRange =
            steeringRight - steeringCenter;

        if (leftRange <= 0.001f ||
            rightRange <= 0.001f)
        {
            Steering = 0f;
            filteredSteering = 0f;
            return;
        }

        float delta =
            rawSteering - steeringCenter;

        float normalizedSteering;

        if (delta >= 0f)
        {
            normalizedSteering =
                delta / rightRange;
        }
        else
        {
            normalizedSteering =
                delta / leftRange;
        }

        normalizedSteering *= steeringSensitivity;

        normalizedSteering = Mathf.Clamp(
            normalizedSteering,
            -1f,
            1f
        );

        float deadZone = Mathf.Clamp(
            steeringDeadZone,
            0f,
            0.95f
        );

        float magnitude =
            Mathf.Abs(normalizedSteering);

        if (magnitude <= deadZone)
        {
            normalizedSteering = 0f;
        }
        else
        {
            normalizedSteering =
                Mathf.Sign(normalizedSteering) *
                (magnitude - deadZone) /
                (1f - deadZone);
        }

        float smoothFactor = 1f - Mathf.Exp(
            -Mathf.Max(0.01f, steeringSmooth) *
            Time.deltaTime
        );

        filteredSteering = Mathf.Lerp(
            filteredSteering,
            normalizedSteering,
            smoothFactor
        );

        if (normalizedSteering == 0f &&
            Mathf.Abs(filteredSteering) < 0.001f)
        {
            filteredSteering = 0f;
        }

        Steering = Mathf.Clamp(
            filteredSteering,
            -1f,
            1f
        );
    }

    private void UpdatePedals()
    {
        Throttle = NormalizePedal(
            rawThrottle,
            throttleRest,
            throttleEnd
        );

        Brake = NormalizePedal(
            rawBrake,
            brakeRest,
            brakeEnd
        );

        if (Brake > 0f)
        {
            Throttle = 0f;
        }

        Reverse = Brake;
    }

    private float NormalizePedal(
        float value,
        float rest,
        float end
    )
    {
        float range = end - rest;

        if (Mathf.Abs(range) < 0.05f)
            return 0f;

        float normalized = Mathf.Clamp01(
            (value - rest) / range
        );

        float deadZone = Mathf.Clamp(
            pedalDeadZone,
            0f,
            0.95f
        );

        if (normalized <= deadZone)
            return 0f;

        return Mathf.Clamp01(
            (normalized - deadZone) /
            (1f - deadZone)
        );
    }

    private void StopInput()
    {
        Steering = 0f;
        Throttle = 0f;
        Brake = 0f;
        Reverse = 0f;

        filteredSteering = 0f;
    }

    private void ResetInput()
    {
        wasConnected = false;
        IsCalibrated = false;
        previousSDKConnection = false;

        rawSteering = 0f;
        rawThrottle = 0f;
        rawBrake = 0f;

        StopInput();
    }

    public void RecalibrateSteering()
    {
        if (MozaConnected)
            BeginCalibration();
    }

    public string GetDebugText()
    {
        string direction;

        if (!MozaConnected)
            direction = "N/A";
        else if (!steeringAxisAvailable)
            direction = "AXIS ERROR";
        else if (pedalSource == PedalSource.MozaSDK &&
                 !SDKConnected)
            direction = "WAITING FOR SDK";
        else if (!IsCalibrated)
            direction = "CALIBRATING";
        else if (Steering < -0.025f)
            direction = "LEFT";
        else if (Steering > 0.025f)
            direction = "RIGHT";
        else
            direction = "CENTER";

        return
            "MOZA: " +
            (MozaConnected ? "CONNECTED" : "DISCONNECTED") +
            "\nSDK: " +
            (SDKConnected ? "CONNECTED" : "DISCONNECTED") +
            "\nSteering: " + direction +
            " (" + Steering.ToString("F3") + ")" +
            "\nPedal source: " + pedalSource +
            "\nThrottle: " + Throttle.ToString("F3") +
            "\nBrake: " + Brake.ToString("F3");
    }
}
