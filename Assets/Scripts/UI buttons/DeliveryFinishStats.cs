using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class DeliveryFinishStats : MonoBehaviour
{
    [Header("Итоговый экран")]
    [Tooltip("Канвас или корневая панель итогового меню, которая включается при завершении")]
    [SerializeField] private GameObject finishMenuObject;
    [SerializeField] private bool hideOnStart = true;

    [Header("Поля вывода (TMP)")]
    [SerializeField] private TMP_Text bestIntegrityText;
    [SerializeField] private TMP_Text totalTimeText;

    [Header("Кнопки")]
    [SerializeField] private Button restartButton;
    [SerializeField] private Button mainMenuButton;
    [SerializeField] private string mainMenuSceneName = "";

    [Header("Сохранность посылки")]
    [Tooltip("Если пусто — найдёт CargoSeatPhysics автоматически")]
    [SerializeField] private CargoSeatPhysics cargoPhysics;
    [SerializeField][Range(0f, 100f)] private float fallbackIntegrityPercent = 100f;
    [SerializeField] private bool trackBestIntegrity = true;

    private DeliveryOrderRoute deliveryRoute;
    private CarController carController;

    private float bestIntegrityPercent;
    private float elapsedTime;
    private bool timerRunning = true;
    private bool finished;
    private bool subscribedRoute;
    private bool subscribedCargo;

    private void Awake()
    {
        bestIntegrityPercent = Mathf.Clamp(fallbackIntegrityPercent, 0f, 100f);

        if (restartButton != null)
            restartButton.onClick.AddListener(RestartGame);

        if (mainMenuButton != null)
            mainMenuButton.onClick.AddListener(GoToMainMenu);

        if (hideOnStart && finishMenuObject != null)
            finishMenuObject.SetActive(false);

        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
    }

    private void OnDisable()
    {
        UnsubscribeAll();
    }

    private void Update()
    {
        if (deliveryRoute == null || cargoPhysics == null || carController == null)
            ResolveReferences();

        if (timerRunning)
            elapsedTime += Time.deltaTime;

        if (!finished && deliveryRoute != null && deliveryRoute.AllOrdersCompleted)
            CompleteDeliverySession();

        if (finished)
            LockCarAndSteering();
    }

    private void FixedUpdate()
    {
        if (finished)
            LockCarAndSteering();
    }

    private void ResolveReferences()
    {
        if (deliveryRoute == null)
            deliveryRoute = FindFirstObjectByType<DeliveryOrderRoute>();

        if (carController == null)
            carController = FindFirstObjectByType<CarController>();

        if (cargoPhysics == null)
            cargoPhysics = FindFirstObjectByType<CargoSeatPhysics>();

        if (deliveryRoute != null && !subscribedRoute)
        {
            deliveryRoute.AllDeliveriesCompleted += CompleteDeliverySession;
            subscribedRoute = true;
        }

        if (cargoPhysics != null && !subscribedCargo)
        {
            cargoPhysics.OnIntegrityChanged += HandleCargoIntegrityChanged;
            subscribedCargo = true;
            HandleCargoIntegrityChanged(cargoPhysics.Integrity);
        }
    }

    private void UnsubscribeAll()
    {
        if (deliveryRoute != null && subscribedRoute)
        {
            deliveryRoute.AllDeliveriesCompleted -= CompleteDeliverySession;
            subscribedRoute = false;
        }

        if (cargoPhysics != null && subscribedCargo)
        {
            cargoPhysics.OnIntegrityChanged -= HandleCargoIntegrityChanged;
            subscribedCargo = false;
        }
    }

    private void HandleCargoIntegrityChanged(float newIntegrity)
    {
        float clamped = Mathf.Clamp(newIntegrity, 0f, 100f);
        if (!trackBestIntegrity)
        {
            bestIntegrityPercent = clamped;
            return;
        }

        if (clamped > bestIntegrityPercent || !subscribedCargo)
            bestIntegrityPercent = clamped;
    }

    public void CompleteDeliverySession()
    {
        if (finished)
            return;

        finished = true;
        timerRunning = false;

        float finalIntegrity = cargoPhysics != null
            ? (trackBestIntegrity ? Mathf.Max(bestIntegrityPercent, cargoPhysics.Integrity) : cargoPhysics.Integrity)
            : bestIntegrityPercent;

        if (bestIntegrityText != null)
            bestIntegrityText.text = $"{Mathf.RoundToInt(Mathf.Clamp(finalIntegrity, 0f, 100f))}%";

        if (totalTimeText != null)
            totalTimeText.text = FormatMinutesSeconds(elapsedTime);

        LockCarAndSteering();

        if (finishMenuObject != null)
        {
            finishMenuObject.SetActive(true);
            Canvas parentCanvas = finishMenuObject.GetComponentInParent<Canvas>(true);
            if (parentCanvas != null)
            {
                parentCanvas.gameObject.SetActive(true);
                parentCanvas.enabled = true;
            }
        }

        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    private void LockCarAndSteering()
    {
        if (carController == null)
            carController = FindFirstObjectByType<CarController>();

        if (carController == null)
            return;

        Rigidbody rb = carController.GetComponent<Rigidbody>();
        if (rb != null)
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        System.Type carType = typeof(CarController);

        carType.GetField("currentSteeringAngle", flags)?.SetValue(carController, 0f);
        carType.GetField("currentThrottle", flags)?.SetValue(carController, 0f);
        carType.GetField("currentReverse", flags)?.SetValue(carController, 0f);
        carType.GetField("raceFinished", flags)?.SetValue(carController, true);

        string[] wheels = { "frontLeftWheel", "frontRightWheel", "rearLeftWheel", "rearRightWheel" };
        for (int i = 0; i < wheels.Length; i++)
        {
            if (carType.GetField(wheels[i], flags)?.GetValue(carController) is WheelCollider wc && wc != null)
            {
                wc.steerAngle = 0f;
                wc.motorTorque = 0f;
                wc.brakeTorque = 0f;
            }
        }

        carController.enabled = false;
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;
        Scene current = SceneManager.GetActiveScene();
        SceneManager.LoadScene(current.buildIndex);
    }

    public void GoToMainMenu()
    {
        Time.timeScale = 1f;
        if (!string.IsNullOrWhiteSpace(mainMenuSceneName))
            SceneManager.LoadScene(mainMenuSceneName);
        else
            SceneManager.LoadScene(0);
    }

    private static string FormatMinutesSeconds(float seconds)
    {
        int totalSec = Mathf.Max(0, Mathf.FloorToInt(seconds));
        int minutes = totalSec / 60;
        int remSeconds = totalSec % 60;
        return $"{minutes:00}:{remSeconds:00}";
    }
}