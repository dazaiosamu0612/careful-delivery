using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Переносит положение и поворот шлема на камеру. Без этого в VR картинка «приклеена» к голове:
/// шлем поворачивается, а камера в игре остаётся на месте.
/// Добавляется на камеру автоматически (VRSupport), если на ней нет TrackedPoseDriver.
/// </summary>
[DefaultExecutionOrder(-100)]
public class VRHeadPose : MonoBehaviour
{
    [Tooltip("Применять и положение головы (а не только поворот)")]
    [SerializeField] private bool applyPosition = true;

    private InputDevice device;
    private bool cockpitTracking;
    private bool hasCockpitReference;
    private Vector3 seatPosition;
    private Quaternion seatRotation;
    private Vector3 referencePosition;
    private Quaternion inverseReferenceHeading;

    public void UseCockpitPose()
    {
        if (cockpitTracking)
            return;

        cockpitTracking = true;
        seatPosition = transform.localPosition;
        seatRotation = transform.localRotation;
        RecenterCockpit();
    }

    public void RecenterCockpit()
    {
        hasCockpitReference = false;
        HasPose = false;
    }

    /// <summary>true, когда шлем найден и от него получена поза.</summary>
    public bool HasPose { get; private set; }

    private void OnEnable()
    {
        // Повторное применение прямо перед отрисовкой — меньше задержка и «плавание» картинки.
        Application.onBeforeRender += Apply;
    }

    private void OnDisable()
    {
        Application.onBeforeRender -= Apply;
        HasPose = false;
    }

    private void Update()
    {
        Apply();
    }

    private void Apply()
    {
        if (!device.isValid)
        {
            hasCockpitReference = false;
            device = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (!device.isValid)
            {
                device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            }

            if (!device.isValid)
            {
                HasPose = false;
                return;
            }
        }

        Quaternion rotation;
        bool gotRotation = device.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rotation)
                           || device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
        Vector3 position = default;
        bool gotPosition = applyPosition &&
            (device.TryGetFeatureValue(CommonUsages.centerEyePosition, out position)
             || device.TryGetFeatureValue(CommonUsages.devicePosition, out position));

        if (cockpitTracking)
        {
            if (gotRotation)
                ApplyCockpitPose(rotation, position, gotPosition);
            return;
        }

        if (gotRotation)
            transform.localRotation = rotation;

        if (gotPosition)
            transform.localPosition = position;

        HasPose = gotRotation;
    }

    private void ApplyCockpitPose(Quaternion rotation, Vector3 position, bool gotPosition)
    {
        if (!hasCockpitReference)
        {
            if (applyPosition && !gotPosition)
                return;

            Vector3 forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                return;

            // Keep pitch and roll live; only the initial heading and position define the seat reference.
            inverseReferenceHeading = Quaternion.Inverse(Quaternion.LookRotation(forward, Vector3.up));
            referencePosition = position;
            hasCockpitReference = true;
        }

        Quaternion trackingToSeat = seatRotation * inverseReferenceHeading;
        transform.localRotation = trackingToSeat * rotation;
        if (gotPosition)
            transform.localPosition = seatPosition + trackingToSeat * (position - referencePosition);

        HasPose = true;
    }
}
