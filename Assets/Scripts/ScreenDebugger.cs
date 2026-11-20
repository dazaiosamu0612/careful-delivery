using UnityEngine;

public class ScreenDebugger : MonoBehaviour
{
    public CarInputManager inputManager;
    public Rigidbody carRigidbody;

    void OnGUI()
    {
        if (inputManager == null || carRigidbody == null) return;

        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.fontSize = 20;
        style.normal.textColor = Color.green;

        float speedKmh = carRigidbody.linearVelocity.magnitude * 3.6f;

        string text = $"<b>—œ»ƒŒÃ≈“–: {speedKmh:F0} ÍÏ/˜</b>\n\n" + inputManager.GetDebugText();

        GUI.Label(new Rect(20, 20, 600, 300), text, style);
    }
}