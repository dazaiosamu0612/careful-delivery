using System.Collections;
using UnityEngine;
using _2DOF;

public class CarTelemetryHandler : MonoBehaviour
{
    [SerializeField] private Transform vehicleTransform;
    [SerializeField] private Rigidbody carRigidbody;

    private SendingData _sendingData;
    private ObjectTelemetryData _telemetryDataData;

    private const float WAIT_TIME = SendingData.WAIT_TIME / 1000f;

    private void Awake()
    {
        _sendingData = new SendingData();
        _telemetryDataData = _sendingData.ObjectTelemetryData;
    }

    private void OnEnable()
    {
        _sendingData.SendingStart();
        StartCoroutine(TelemetryHandler());
    }

    private void OnDisable()
    {
        StopCoroutine(TelemetryHandler());
        _sendingData.SendingStop();
    }

    private IEnumerator TelemetryHandler()
    {
        while (true)
        {
            if (_telemetryDataData == null)
            {
                yield return new WaitForSeconds(WAIT_TIME * 10f);
                continue;
            }

            UpdateVelocity();
            UpdateAngles();

            yield return new WaitForSeconds(WAIT_TIME);
        }
    }

    private void UpdateVelocity()
    {
        _telemetryDataData.Velocity = carRigidbody.linearVelocity;
    }

    private void UpdateAngles()
    {
        var rotation = vehicleTransform.rotation;
        var euler = rotation.eulerAngles;

        rotation.x = euler.x > 180 ? euler.x - 360 : euler.x;
        rotation.y = euler.y > 180 ? euler.y - 360 : euler.y;
        rotation.z = euler.z > 180 ? euler.z - 360 : euler.z;

        _telemetryDataData.Angles = rotation.eulerAngles;
    }
}