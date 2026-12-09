using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Starts the grinding animation when the player's hand is over the raw meat
/// and presses the hand's Interact action (E) or, optionally, the left mouse button.
/// Uses HandActions' own pickable detection, so the target collider must be on a
/// layer included in HandActions' "Pickables" mask.
/// </summary>
public class GrinderInteractTrigger : MonoBehaviour
{
    [SerializeField] private HandActions hand;
    [SerializeField] private MeatGrinderSequence sequence;
    [Tooltip("The collider the hand must be over (the raw meat's collider).")]
    [SerializeField] private Collider target;
    [SerializeField] private bool alsoLeftMouseClick = true;
    [Tooltip("Only allow it once. The meat's collider is switched off when grinding starts.")]
    [SerializeField] private bool onlyOnce = true;

    private bool used;

    private void Update()
    {
        if (hand == null || sequence == null || target == null) return;
        if ((onlyOnce && used) || sequence.IsPlaying) return;

        bool pressed =
            (hand.Interact != null && hand.Interact.action != null && hand.Interact.action.WasPressedThisFrame()) ||
            (alsoLeftMouseClick && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
        if (!pressed) return;

        if (!hand.TryDetectPickable(out RaycastHit hit) || hit.collider != target) return;

        used = true;
        if (onlyOnce) target.enabled = false; // the meat goes into the grinder; stop hovering it
        sequence.PlayGrindingAnimation();
    }
}
