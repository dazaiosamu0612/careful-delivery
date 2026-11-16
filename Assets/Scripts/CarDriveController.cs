using LogitechG29.Sample.Input;
using UnityEngine;

public class CarDriveController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Rigidbody carRigidbody;
    [SerializeField] private InputControllerReader inputReader;

    [Header("Mode Selector")]
    [SerializeField] private bool useKeyboard = true;

    [Header("Car Physics Settings")]
    [SerializeField] private float motorForce = 1500f;
    [SerializeField] private float maxSpeed = 25f;
    [SerializeField] private float steeringSpeed = 100f;

    void Start()
    {
        if (carRigidbody == null)
        {
            carRigidbody = GetComponent<Rigidbody>();
        }

        if (carRigidbody != null)
        {
            carRigidbody.centerOfMass = new Vector3(0, -0.6f, 0);
        }
    }

    void FixedUpdate()
    {
        if (carRigidbody == null) return;

        float moveInput = 0f;
        float steer = 0f;

        if (useKeyboard)
        {
            // РЕЖИМ КЛАВИАТУРЫ (WASD)
            moveInput = Input.GetAxis("Vertical");
            steer = Input.GetAxis("Horizontal");
        }
        else
        {
            // РЕЖИМ РУЛЯ И ПЕДАЛЕЙ LOGITECH G29
            if (inputReader != null)
            {
                float throttle = inputReader.Throttle;
                float brake = inputReader.Brake;

                moveInput = throttle - brake;
            }
        }

        if (Mathf.Abs(moveInput) > 0.05f)
        {
            carRigidbody.AddForce(transform.forward * moveInput * motorForce);
        }
        else
        {
            Vector3 horizontalVel = new Vector3(carRigidbody.linearVelocity.x, 0, carRigidbody.linearVelocity.z);
            horizontalVel = Vector3.Lerp(horizontalVel, Vector3.zero, Time.fixedDeltaTime * 4f);
            carRigidbody.linearVelocity = new Vector3(horizontalVel.x, carRigidbody.linearVelocity.y, horizontalVel.z);

            if (horizontalVel.magnitude < 0.1f)
            {
                carRigidbody.linearVelocity = new Vector3(0, carRigidbody.linearVelocity.y, 0);
            }
        }

        if (Mathf.Abs(steer) > 0.01f)
        {
            transform.Rotate(Vector3.up * steer * steeringSpeed * Time.fixedDeltaTime);
        }

        Vector3 currentHorizontalVel = new Vector3(carRigidbody.linearVelocity.x, 0, carRigidbody.linearVelocity.z);
        if (currentHorizontalVel.magnitude > maxSpeed)
        {
            currentHorizontalVel = currentHorizontalVel.normalized * maxSpeed;
            carRigidbody.linearVelocity = new Vector3(currentHorizontalVel.x, carRigidbody.linearVelocity.y, currentHorizontalVel.z);
        }
    }
}