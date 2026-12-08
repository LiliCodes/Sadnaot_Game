using UnityEngine;
using UnityEngine.InputSystem;

public class HandMovement : MonoBehaviour
{
    [Header("Input")]
    [SerializeField] private InputActionReference MousePositionAction;
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 10f;
    
    [Header ("Camera")]
    [SerializeField] private Camera cam;
    [SerializeField] private float handHeight = 1.5f;
    private void Awake()
    {
        Cursor.lockState = CursorLockMode.Confined;
        Cursor.visible = true;
    }
    
    private void OnEnable()
    {
        MousePositionAction?.action.Enable();
    }

    private void OnDisable()
    {
        MousePositionAction?.action.Disable();
    }

    private void Update()
    {
        if (MousePositionAction == null || cam ==null) return;

        Vector2 moveInput = MousePositionAction.action.ReadValue<Vector2>();
        Move(moveInput);
    }

    private void Move(Vector2 moveInput)
    {
        Plane plane = new Plane(Vector3.up, new Vector3(0f, handHeight, 0f));
        Ray ray = cam.ScreenPointToRay(moveInput);
        if (plane.Raycast(ray, out float hitDistance))
        {
            Vector3 targetPosition = ray.GetPoint(hitDistance);
            transform.position = Vector3.MoveTowards(transform.position, targetPosition, moveSpeed * Time.deltaTime);

        }
    }
}
