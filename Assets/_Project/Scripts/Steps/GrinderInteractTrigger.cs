using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Starts the grinding animation when the player clicks (or presses E) while aiming at
/// the raw meat. Accepts either HandActions' downward pickable detection OR a direct
/// mouse raycast from the camera onto the target collider (so camera perspective parallax
/// or holding another pickable never prevents triggering the grinder).
/// </summary>
public class GrinderInteractTrigger : MonoBehaviour
{
    [SerializeField] private HandActions hand;
    [SerializeField] private MeatGrinderSequence sequence;
    [Tooltip("The collider the player clicks or hovers over (the raw meat's collider).")]
    [SerializeField] private Collider target;
    [SerializeField] private bool alsoLeftMouseClick = true;
    [Tooltip("Only allow it once. The meat's collider is switched off when grinding starts.")]
    [SerializeField] private bool onlyOnce = true;

    private bool used;

    private void OnEnable()
    {
        if (!used && target != null) target.enabled = true;
    }

    private void Update()
    {
        if (sequence == null || target == null) return;
        if ((onlyOnce && used) || sequence.IsPlaying) return;

        bool interactPressed = hand != null && hand.Interact != null && hand.Interact.action != null &&
                               hand.Interact.action.WasPressedThisFrame();
        bool mousePressed = alsoLeftMouseClick && Mouse.current != null &&
                            Mouse.current.leftButton.wasPressedThisFrame;
        if (!interactPressed && !mousePressed) return;

        bool overTarget =
            (hand != null && hand.TryDetectPickable(out RaycastHit hit) && hit.collider == target) ||
            IsMouseOverTarget();
        if (!overTarget) return;

        used = true;
        if (onlyOnce) target.enabled = false; // the meat goes into the grinder; stop hovering it
        sequence.PlayGrindingAnimation();
    }

    private bool IsMouseOverTarget()
    {
        Camera cam = Camera.main;
        if (cam == null || target == null || !target.enabled) return false;
        Ray ray = cam.ScreenPointToRay(GameInput.MousePos);
        return target.Raycast(ray, out _, 100f);
    }
}
