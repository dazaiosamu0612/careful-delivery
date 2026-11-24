using UnityEngine;

public class CarInputManager : MonoBehaviour
{
    public float Steering { get; private set; }
    public float Throttle { get; private set; }
    public float Brake { get; private set; }
    public float Reverse { get; private set; }

    public string SelectedDeviceName { get; private set; } = "Не подключено";

    private void Update()
    {
        // Проверяем, подключен ли MOZA
        if (MOZA.MozaWheelInput.IsConnected)
        {
            SelectedDeviceName = "MOZA";

            // Считываем данные с MOZA
            Steering = Mathf.Clamp(MOZA.MozaWheelInput.Steering, -1f, 1f);
            Throttle = Mathf.Clamp01(MOZA.MozaWheelInput.Throttle);
            Brake = Mathf.Clamp01(MOZA.MozaWheelInput.Brake);

            // Если у тебя сцепление используется как задний ход, оставляем так.
            // Если задний ход включается кнопкой на руле, нужно будет поменять на неё.
            Reverse = Mathf.Clamp01(MOZA.MozaWheelInput.Clutch);
        }
        else
        {
            SelectedDeviceName = "Клавиатура";
            ReadKeyboard();
        }
    }

    private void ReadKeyboard()
    {
        Steering = 0f;
        if (Input.GetKey(KeyCode.A)) Steering -= 1f;
        if (Input.GetKey(KeyCode.D)) Steering += 1f;

        Throttle = Input.GetKey(KeyCode.W) ? 1f : 0f;

        // S работает и как тормоз, и как задний ход
        bool sPressed = Input.GetKey(KeyCode.S);
        Brake = sPressed ? 1f : 0f;
        Reverse = sPressed ? 1f : 0f;
    }

    public string GetDebugText()
    {
        return $"УСТРОЙСТВО: {SelectedDeviceName}\n" +
               $"Руль: {Steering:F2}\nГаз: {Throttle:F2}\nТормоз: {Brake:F2}";
    }
}