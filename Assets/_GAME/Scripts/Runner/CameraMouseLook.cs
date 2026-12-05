using UnityEngine;
using UnityEngine.InputSystem;

public class CameraMouseLook : MonoBehaviour
{
    [SerializeField] private float sensitivity = 0.1f;
    [SerializeField] private float maxAngle = 45f;

    private float yaw;
    private float pitch;

    private void Update()
    {
        if (Mouse.current == null)
            return;

        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        yaw += mouseDelta.x * sensitivity;
        pitch -= mouseDelta.y * sensitivity;

        yaw = Mathf.Clamp(yaw, -maxAngle, maxAngle);
        pitch = Mathf.Clamp(pitch, -maxAngle, maxAngle);

        transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
    }

   
}