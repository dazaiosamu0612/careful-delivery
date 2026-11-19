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
                      $"Скорость: {carController.debugSpeedKmh:F0} км/ч\n" +
                      $"-------------------\n" +
                      $"Газ: {carController.debugThrottle:F2}\n" +
                      $"Тормоз: {carController.debugBrake:F2}\n" +
                      $"Руль: {carController.debugSteer:F2}";

        GUI.Label(new Rect(20, 20, 500, 250), text, style);
    }
}