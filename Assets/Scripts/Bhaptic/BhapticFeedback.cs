using Bhaptics.SDK2;
using UnityEngine;

public class BhapticsFeedback : MonoBehaviour
{
    public static BhapticsFeedback Instance { get; private set; }

    [Header("Имена событий из bHaptics Portal")]
    [SerializeField] private string engineRpmEvent = "engine_rpm";
    [SerializeField] private string cornerLeftEvent = "corner_left";
    [SerializeField] private string cornerRightEvent = "corner_right";
    [SerializeField] private string roadBumpEvent = "road_bump";
    [SerializeField] private string brakePulseEvent = "brake_pulse";
    [SerializeField] private string orderDoneEvent = "order_done";
    [SerializeField] private string finishWinEvent = "finish_win";

    [Header("Интервалы и пороги (чтобы не спамило)")]
    [SerializeField] private float engineTickInterval = 0.85f;
    [SerializeField] private float cornerCooldown = 1.2f;
    [SerializeField] private float cornerSteerThreshold = 0.45f;
    [SerializeField] private float bumpCooldown = 0.25f;
    [SerializeField] private float brakeCooldown = 0.6f;

    [Header("Множители интенсивности")]
    [SerializeField, Range(0.05f, 1.5f)] private float engineMinIntensity = 0.15f;
    [SerializeField, Range(0.05f, 1.5f)] private float engineMaxIntensity = 0.55f;
    [SerializeField, Range(0.1f, 1.5f)] private float cornerIntensity = 0.45f;
    [SerializeField, Range(0.1f, 1.5f)] private float bumpIntensity = 0.9f;
    [SerializeField, Range(0.1f, 1.5f)] private float brakeIntensity = 0.65f;

    private float _engineTimer;
    private float _cornerTimer;
    private float _bumpTimer;
    private float _brakeTimer;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Update()
    {
        if (_engineTimer > 0f) _engineTimer -= Time.deltaTime;
        if (_cornerTimer > 0f) _cornerTimer -= Time.deltaTime;
        if (_bumpTimer > 0f) _bumpTimer -= Time.deltaTime;
        if (_brakeTimer > 0f) _brakeTimer -= Time.deltaTime;
    }

    public void TickEngine(float rpm01, float speedKmh)
    {
        if (_engineTimer > 0f) return;
        if (speedKmh < 1f && rpm01 < 0.15f) return;

        float t = Mathf.Clamp01(rpm01);
        float intensity = Mathf.Lerp(engineMinIntensity, engineMaxIntensity, t);
        PlayEvent(engineRpmEvent, intensity);
        _engineTimer = engineTickInterval;
    }

    public void TryCornerForce(float steerInput, float speedKmh)
    {
        if (_cornerTimer > 0f || speedKmh < 12f) return;

        if (steerInput <= -cornerSteerThreshold)
        {
            PlayEvent(cornerLeftEvent, cornerIntensity);
            _cornerTimer = cornerCooldown;
        }
        else if (steerInput >= cornerSteerThreshold)
        {
            PlayEvent(cornerRightEvent, cornerIntensity);
            _cornerTimer = cornerCooldown;
        }
    }

    public void PlayRoadBump(float impactStrength = 1f)
    {
        if (_bumpTimer > 0f) return;

        float intensity = Mathf.Clamp01(impactStrength) * bumpIntensity;
        PlayEvent(roadBumpEvent, intensity);
        _bumpTimer = bumpCooldown;
    }

    public void TryBrakePulse(float brakeInput, float speedKmh)
    {
        if (_brakeTimer > 0f || brakeInput < 0.5f || speedKmh < 15f) return;

        float intensity = Mathf.Clamp01(brakeInput) * brakeIntensity;
        PlayEvent(brakePulseEvent, intensity);
        _brakeTimer = brakeCooldown;
    }

    public void PlayOrderDone()
    {
        PlayEvent(orderDoneEvent, 1f);
    }

    public void PlayFinishWin()
    {
        PlayEvent(finishWinEvent, 1f);
    }

    private static void PlayEvent(string eventId, float intensity)
    {
        if (string.IsNullOrEmpty(eventId)) return;

        BhapticsLibrary.Play(
            eventId: eventId,
            startMillis: 0,
            intensity: Mathf.Max(0.01f, intensity),
            duration: 1f,
            angleX: 0f,
            offsetY: 0f);
    }
}