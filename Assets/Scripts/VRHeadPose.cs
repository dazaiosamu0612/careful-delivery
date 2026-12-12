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
        if (gotRotation)
        {
            transform.localRotation = rotation;
        }

        if (applyPosition)
        {
            Vector3 position;
            bool gotPosition = device.TryGetFeatureValue(CommonUsages.centerEyePosition, out position)
                               || device.TryGetFeatureValue(CommonUsages.devicePosition, out position);
            if (gotPosition)
            {
                transform.localPosition = position;
            }
        }

        HasPose = gotRotation;
    }
}
