using _Project.Scripts;
using _Project.Scripts.Player;
using _Project.Scripts.Player.handStates;
using UnityEngine;
using UnityEngine.InputSystem;

public class HandActions : MonoBehaviour
{
    [Header("Detection")]
    [SerializeField] private LayerMask pickables;
    [SerializeField] private Transform rayOrigin;
    [SerializeField] private float rayCastDistance = 10f;
    [SerializeField] private float hoverRadius = 0.25f;
    [SerializeField] private float unhoverDelay = 0.1f;

    [Header("Grabbing")]
    [SerializeField] private Transform grabSocket;

    [Header("Input")]
    [SerializeField] private InputActionReference interact;

    public static readonly int HoverHash = Animator.StringToHash("IsHover");
    public static readonly int HoverSpeedHash = Animator.StringToHash("HoverSpeed");
    public static readonly int HoverStateHash = Animator.StringToHash("Hand_Hover");
    public static readonly int GrabHash = Animator.StringToHash("IsGrabbing");

    public Animator Animator { get; private set; }
    public InputActionReference Interact => interact;
    public Transform GrabSocket => grabSocket;
    public float UnhoverDelay => unhoverDelay;
    public bool IsReversingHover { get; set; }
    public IPickable CurrentPickable { get; set; }

    public IdleState Idle { get; private set; }
    public HoverState Hover { get; private set; }
    public GrabbingState Grabbing { get; private set; }

    private IHandState _currentState;
    private bool _didHit;

    private void Awake()
    {
        Animator = GetComponentInChildren<Animator>();

        Idle = new IdleState(this);
        Hover = new HoverState(this);
        Grabbing = new GrabbingState(this);
    }

    private void Start()
    {
        SwitchState(Idle);
    }

    private void OnEnable()
    {
        interact?.action.Enable();
    }

    private void OnDisable()
    {
        if (_currentState == Grabbing)
        {
            SwitchState(Idle);
        }

        interact?.action.Disable();
    }

    private void Update()
    {
        _currentState?.OnUpdate();
    }

    public void SwitchState(IHandState nextState)
    {
        if (_currentState == nextState || nextState == null) return;

        _currentState?.OnExit();
        _currentState = nextState;
        _currentState.OnEnter();
    }

    /// <summary>
    /// If the hand is currently holding a Pickable (e.g. the knife from an earlier step),
    /// cleanly releases it and returns it to its resting spot on the table.
    /// </summary>
    public void ReleaseHeldToHome()
    {
        if (_currentState != Grabbing) return;
        var held = CurrentPickable as Pickable;
        SwitchState(Idle);
        if (held != null) held.ReturnHome();
    }

    public bool TryDetectPickable(out RaycastHit hit)
    {
        Vector3 origin = rayOrigin != null ? rayOrigin.position : transform.position;

        _didHit = Physics.SphereCast(
            origin,
            hoverRadius,
            Vector3.down,
            out hit,
            rayCastDistance,
            pickables
        );

        Debug.DrawRay(origin, Vector3.down * rayCastDistance, _didHit ? Color.red : Color.green);
        return _didHit;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 origin = rayOrigin != null ? rayOrigin.position : transform.position;
        Vector3 end = origin + Vector3.down * rayCastDistance;

        Gizmos.color = _didHit ? Color.red : Color.green;
        Gizmos.DrawWireSphere(origin, hoverRadius);
        Gizmos.DrawWireSphere(end, hoverRadius);
    }
}
