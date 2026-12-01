using UnityEngine;

public class CarInputManager : MonoBehaviour
{
    public float Steering { get; private set; }
    public float Throttle { get; private set; }
    public float Brake { get; private set; }
    public float Reverse { get; private set; }

    public bool MozaConnected { get; private set; }
    public bool IsCalibrated { get; private set; }
    public string ActiveDevice { get; private set; }

    private WheelInput wheelInput;

    private void Start()
    {
        // Ищем скрипт WheelInput на этом же объекте
        wheelInput = GetComponent<WheelInput>();
    }

    private void Update()
    {
        if (wheelInput != null && wheelInput.IsReady)
        {
            // === РЕЖИМ MOZA (Через SDL) ===
            MozaConnected = true;
            IsCalibrated = true;
            ActiveDevice = "MOZA (SDL)";

            wheelInput.Read(out float turn, out float gas, out float brake);

            Steering = turn;
            Throttle = gas;
            Brake = brake;

            // У нас педаль тормоза отвечает за задний ход
            Reverse = brake;
        }
        else
        {
            // === РЕЖИМ КЛАВИАТУРЫ (Если руль не настроен) ===
            MozaConnected = false;
            IsCalibrated = true;
            ActiveDevice = "Клавиатура (WASD)";

            Steering = 0f;
            if (Input.GetKey(KeyCode.A)) Steering -= 1f;
            if (Input.GetKey(KeyCode.D)) Steering += 1f;

            Throttle = Input.GetKey(KeyCode.W) ? 1f : 0f;

            bool sPressed = Input.GetKey(KeyCode.S);
            Brake = sPressed ? 1f : 0f;
            Reverse = sPressed ? 1f : 0f;
        }
    }

    public string GetDebugText()
    {
        return $"Устройство: {ActiveDevice}\n" +
               $"Руль: {Steering:F2}\nГаз: {Throttle:F2}\nТормоз: {Brake:F2}";
    }
}