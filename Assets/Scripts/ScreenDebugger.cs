using UnityEngine;

public class ScreenDebugger : MonoBehaviour
{
    public CarDriveController carController;

    void OnGUI()
    {
        if (carController == null) return;

        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.fontSize = 22;
        style.normal.textColor = Color.green;

        string text = $"<b>ДИАГНОСТИКА</b>\n" +
                      $"Газ (итог): {carController.debugThrottle:F2}\n" +
                      $"Тормоз (итог): {carController.debugBrake:F2}\n" +
                      $"Сырой Газ: {carController.debugRawThrottle:F2}\n" +
                      $"Сырой Тормоз: {carController.debugRawBrake:F2}\n" +
                      $"Руль: {carController.debugSteer:F2}\n" +
                      $"Скорость: {carController.GetComponent<Rigidbody>().linearVelocity.magnitude:F1} м/с";

        GUI.Label(new Rect(20, 20, 500, 250), text, style);
    }
}