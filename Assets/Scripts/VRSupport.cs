using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>
/// Делает игру пригодной для VR. Включается сама во всех сценах, но работает, только если запущен шлем.
///
///  1) Головное слежение. На камере нет TrackedPoseDriver, поэтому шлем не двигал камеру и картинка
///     поворачивалась вместе с головой. Добавляем VRHeadPose.
///  2) Интерфейс. Canvas в режиме Screen Space - Overlay в шлеме не виден (рисуется только в окне на мониторе).
///     Переводим такие канвасы в World Space:
///       - меню (начальное, настройки): висят перед игроком;
///       - в игровой сцене: закреплены перед лицом (итоговый экран, карта доставки).
///  3) Сидячий режим. Шлем отсчитывает позу от точки перецентровки, смещение камеры по высоте обнуляется,
///     в начале сцены выполняется перецентровка, клавиша R — перецентровать вручную.
/// </summary>
public class VRSupport : MonoBehaviour
{
    private static VRSupport instance;

    [Header("Сидячий режим")]
    [Tooltip("Считать позу шлема от точки перецентровки и убрать смещение камеры по высоте")]
    [SerializeField] private bool seatedTracking = true;
    [Tooltip("Перецентровать шлем в начале каждой сцены")]
    [SerializeField] private bool recenterOnSceneStart = true;

    [Header("Меню (начальное, настройки)")]
    [SerializeField] private float menuDistance = 1.8f;
    [SerializeField] private float menuWidth = 2.6f;

    [Header("Итоговый экран в игровой сцене (закреплён перед лицом)")]
    [SerializeField] private float gameMenuDistance = 1.2f;
    [SerializeField] private float gameMenuWidth = 1.6f;

    [Header("Карта доставки (закреплена перед лицом, видна в углу)")]
    [SerializeField] private float hudDistance = 1.0f;
    [SerializeField] private float hudWidth = 0.9f;

    private Camera xrCamera;
    private VRHeadPose headPose;
    private bool cockpitTracking;
    private bool recentered;
    private float readyAt = -1f;
    private float cameraSetAt;
    private float nextScan;
    private readonly HashSet<Canvas> handled = new HashSet<Canvas>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (instance != null)
        {
            return;
        }

        GameObject go = new GameObject("VRSupport");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<VRSupport>();
    }

    private void Update()
    {
        if (!XRSettings.isDeviceActive)
        {
            return;   // обычный экран, не VR
        }

        Camera cam = FindXRCamera();
        if (cam == null)
        {
            return;
        }

        if (cam != xrCamera)
        {
            SetCamera(cam);
        }

        if (RecenterPressed())
        {
            Recenter();
        }

        // Ждём, пока шлем начнёт отдавать позу (но не дольше 3 секунд — интерфейс нужен в любом случае).
        if (headPose != null && !headPose.HasPose && Time.unscaledTime - cameraSetAt < 3f)
        {
            return;
        }

        if (!recentered)
        {
            recentered = true;
            if (recenterOnSceneStart && !cockpitTracking)
            {
                Recenter();
            }
            readyAt = Time.unscaledTime + 0.6f;   // пусть поза обновится после перецентровки
            return;
        }

        if (Time.unscaledTime < readyAt || Time.unscaledTime < nextScan)
        {
            return;
        }

        nextScan = Time.unscaledTime + 0.5f;
        ConvertCanvases(cam);
    }

    // ---------- Камера и слежение ----------

    private static Camera FindXRCamera()
    {
        Camera main = Camera.main;
        if (main != null && main.isActiveAndEnabled)
        {
            return main;
        }

        Camera[] all = Camera.allCameras;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].isActiveAndEnabled && all[i].stereoTargetEye == StereoTargetEyeMask.Both)
            {
                return all[i];
            }
        }

        return null;
    }

    private void SetCamera(Camera cam)
    {
        xrCamera = cam;
        cameraSetAt = Time.unscaledTime;
        handled.Clear();
        recentered = false;
        readyAt = -1f;
        nextScan = 0f;

        headPose = EnsureHeadPose(cam);
        cockpitTracking = seatedTracking && headPose != null &&
            cam.GetComponentInParent<CarController>() != null;

        if (cockpitTracking)
        {
            headPose.UseCockpitPose();
        }
        else if (seatedTracking)
        {
            ApplySeatedTracking(cam);
        }
    }

    private static VRHeadPose EnsureHeadPose(Camera cam)
    {
        // Если на камере уже есть рабочий TrackedPoseDriver — не вмешиваемся.
        MonoBehaviour[] behaviours = cam.GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour b = behaviours[i];
            if (b != null && b.enabled && b.GetType().Name == "TrackedPoseDriver")
            {
                return null;
            }
        }

        VRHeadPose pose = cam.GetComponent<VRHeadPose>();
        if (pose == null)
        {
            pose = cam.gameObject.AddComponent<VRHeadPose>();
        }
        return pose;
    }

    /// <summary>XR Origin: режим Device (поза от точки перецентровки) и нулевое смещение по высоте.</summary>
    private static void ApplySeatedTracking(Camera cam)
    {
        // Через рефлексию, чтобы не зависеть от версии пакета XR Core Utils.
        for (Transform t = cam.transform; t != null; t = t.parent)
        {
            MonoBehaviour[] behaviours = t.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour b = behaviours[i];
                if (b == null || b.GetType().Name != "XROrigin")
                {
                    continue;
                }

                try
                {
                    Type type = b.GetType();

                    PropertyInfo offset = type.GetProperty("CameraYOffset");
                    if (offset != null && offset.CanWrite)
                    {
                        offset.SetValue(b, 0f, null);
                    }

                    PropertyInfo mode = type.GetProperty("RequestedTrackingOriginMode");
                    if (mode != null && mode.CanWrite && mode.PropertyType.IsEnum)
                    {
                        mode.SetValue(b, Enum.Parse(mode.PropertyType, "Device"), null);
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("VRSupport: не удалось настроить XR Origin: " + e.Message);
                }
                return;
            }
        }
    }

    private static bool RecenterPressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.R);
#else
        return false;
#endif
    }

    /// <summary>Перецентровка шлема: текущее положение и направление головы становятся «центром».</summary>
    public static void Recenter()
    {
        if (instance != null && instance.cockpitTracking && instance.headPose != null)
        {
            instance.headPose.RecenterCockpit();
            return;
        }

        List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();
        SubsystemManager.GetSubsystems(subsystems);
        for (int i = 0; i < subsystems.Count; i++)
        {
            subsystems[i].TryRecenter();
        }
    }

    // ---------- Интерфейс ----------

    private void ConvertCanvases(Camera cam)
    {
        bool gameScene = FindFirstObjectByType<CarController>() != null;
        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int i = 0; i < canvases.Length; i++)
        {
            Canvas canvas = canvases[i];
            if (canvas == null || !canvas.isRootCanvas || handled.Contains(canvas))
            {
                continue;
            }

            handled.Add(canvas);

            if (canvas.renderMode == RenderMode.WorldSpace)
            {
                continue;   // уже настроен автором сцены
            }

            ConvertCanvas(canvas, cam, gameScene);
        }
    }

    private static bool IsHud(Canvas canvas)
    {
        return canvas.name == "DeliveryCanvas" || canvas.name == "Karta";
    }

    private void ConvertCanvas(Canvas canvas, Camera cam, bool gameScene)
    {
        RectTransform rect = canvas.GetComponent<RectTransform>();
        if (rect == null)
        {
            return;
        }

        Vector2 reference = ReferenceSize(canvas);
        bool hud = IsHud(canvas);

        float width = hud ? hudWidth : (gameScene ? gameMenuWidth : menuWidth);
        float distance = hud ? hudDistance : (gameScene ? gameMenuDistance : menuDistance);

        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;

        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = reference;
        rect.localScale = Vector3.one * (width / reference.x);

        if (hud || gameScene)
        {
            // Закреплён перед лицом.
            rect.SetParent(cam.transform, false);
            rect.localPosition = new Vector3(0f, 0f, distance);
            rect.localRotation = Quaternion.identity;
        }
        else
        {
            // Меню висит перед игроком в направлении «вперёд» XR Origin.
            Transform origin = cam.transform.root;
            float eyeHeight = cam.transform.position.y - origin.position.y;

            Vector3 forward = Vector3.ProjectOnPlane(origin.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = Vector3.forward;
            }
            forward.Normalize();

            rect.position = origin.position + forward * distance + Vector3.up * eyeHeight;
            rect.rotation = Quaternion.LookRotation(forward, Vector3.up);
        }
    }

    private static Vector2 ReferenceSize(Canvas canvas)
    {
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null && scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize)
        {
            return scaler.referenceResolution;
        }

        return new Vector2(Mathf.Max(640, Screen.width), Mathf.Max(360, Screen.height));
    }
}
