using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerLook : MonoBehaviour
{
    [Header("Input")]
    [SerializeField] private InputActionReference lookAction;

    [Header("References")]
    [SerializeField] private Transform cameraTransform;

    [Header("Look")]
    [SerializeField] private float mouseSensitivity = 0.1f;
    [SerializeField] private float minPitch = -85f;
    [SerializeField] private float maxPitch = 85f;
    [SerializeField] private float minYaw = -85f;
    [SerializeField] private float maxYaw = 85f;


    private float _pitch;
    private float _yaw;

    private void Awake()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void OnEnable()
    {
        lookAction?.action.Enable();
    }

    private void OnDisable()
    {
        lookAction?.action.Disable();
    }

    private void Update()
    {
        if (lookAction == null) return;

        Vector2 lookDelta = lookAction.action.ReadValue<Vector2>();
        Look(lookDelta);
    }

    private void Look(Vector2 lookDelta)
    {
        _yaw += lookDelta.x * mouseSensitivity;
        _yaw = Mathf.Clamp(_yaw, minYaw, maxYaw);
        
        _pitch -= lookDelta.y * mouseSensitivity;
        _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
        
        cameraTransform.localRotation = Quaternion.Euler(_pitch, _yaw, 0f);
    }
}
