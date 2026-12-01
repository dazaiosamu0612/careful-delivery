using UnityEngine;

public class CockpitControls : MonoBehaviour
{
    [Header("Transforms в салоне")]
    public Transform steeringWheel;
    public Transform throttlePedal;
    public Transform brakeAndReversePedal; // одна педаль и дл€ тормоза, и дл€ заднего хода

    [Header("”глы поворота (в градусах)")]
    public float maxSteerAngle = 45f;
    public float maxPedalAngle = 20f;
    public float pedalResponseSpeed = 12f;

    [Header("ќси вращени€ (локальные)")]
    public Vector3 steeringAxis = Vector3.forward;
    public Vector3 throttleAxis = Vector3.right;
    public Vector3 brakePedalAxis = Vector3.right;

    private Quaternion _wheelBaseRot;
    private Quaternion _throttleBaseRot;
    private Quaternion _brakeBaseRot;
    private float _currentThrottle;
    private float _currentBrakeOrReverse;

    private void Awake()
    {
        if (steeringWheel != null) _wheelBaseRot = steeringWheel.localRotation;
        if (throttlePedal != null) _throttleBaseRot = throttlePedal.localRotation;
        if (brakeAndReversePedal != null) _brakeBaseRot = brakeAndReversePedal.localRotation;
    }

    // steer: [-1..1], throttle: [0..1], brakeOrReverse: [0..1] (и тормоз, и задний ход)
    public void UpdateControls(float steer, float throttle, float brakeOrReverse)
    {
        if (steeringWheel != null)
        {
            float angle = -steer * maxSteerAngle;
            steeringWheel.localRotation = _wheelBaseRot * Quaternion.AngleAxis(angle, steeringAxis);
        }

        float targetThrottle = Mathf.Clamp01(throttle);
        float targetBrakeOrReverse = Mathf.Clamp01(brakeOrReverse);

        _currentThrottle = Mathf.MoveTowards(_currentThrottle, targetThrottle, pedalResponseSpeed * Time.deltaTime);
        _currentBrakeOrReverse = Mathf.MoveTowards(_currentBrakeOrReverse, targetBrakeOrReverse, pedalResponseSpeed * Time.deltaTime);

        if (throttlePedal != null)
        {
            throttlePedal.localRotation = _throttleBaseRot * Quaternion.AngleAxis(_currentThrottle * maxPedalAngle, throttleAxis);
        }

        if (brakeAndReversePedal != null)
        {
            brakeAndReversePedal.localRotation = _brakeBaseRot * Quaternion.AngleAxis(_currentBrakeOrReverse * maxPedalAngle, brakePedalAxis);
        }
    }

    // ”добный перегруженный метод, если у теб€ один общий ввод [-1..1] (вперЄд / тормоз-назад)
    public void UpdateFromCombinedThrottleBrake(float steer, float combinedInput)
    {
        float throttle = combinedInput > 0f ? combinedInput : 0f;
        float brakeOrReverse = combinedInput < 0f ? -combinedInput : 0f;
        UpdateControls(steer, throttle, brakeOrReverse);
    }

    private void Update()
    {
        float steer = Input.GetAxis("Horizontal");
        float combined = Input.GetAxis("Vertical");
        UpdateFromCombinedThrottleBrake(steer, combined);
    }
}