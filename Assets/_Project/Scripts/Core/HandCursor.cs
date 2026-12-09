using UnityEngine;

/// <summary>
/// The player's hand. It follows the mouse all the time (the normal mouse arrow is hidden).
/// When the hand holds a tool, it sits on the tool's grip.
/// Put it on your hand model (or on an empty object with the hand models as children).
/// </summary>
[DefaultExecutionOrder(100)]
public class HandCursor : MonoBehaviour
{
    public static HandCursor Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    public Camera cam;
    [Tooltip("Optional: hand model with open fingers (shown when the hand is empty).")]
    public GameObject openHand;
    [Tooltip("Optional: hand model that grips (shown while holding something).")]
    public GameObject grabHand;
    [Tooltip("How far in front of the camera the empty hand floats (metres).")]
    public float distanceFromCamera = 0.6f;
    public float followSpeed = 25f;
    [Tooltip("Rotate until the hand looks right.")]
    public Vector3 rotationOffset = Vector3.zero;
    [Tooltip("Show the hand already during the book (OFF = it appears when cooking starts).")]
    public bool showFromStart = false;

    public bool IsShown { get; private set; }
    public bool IsGrabbing { get; private set; }

    bool placed;
    Vector3 placePos;
    Renderer[] renderers;

    void Awake()
    {
        Instance = this;
        if (cam == null) cam = Camera.main;
        renderers = GetComponentsInChildren<Renderer>(true);
        SetShown(showFromStart);
        SetGrab(false);
    }

    // ------------------------------------------------------------------ static API (safe without a hand)

    /// <summary>Put the hand here this frame (steps call this every frame they want to control the hand).</summary>
    public static void PlaceAt(Vector3 worldPos)
    {
        if (Instance == null) return;
        Instance.placed = true;
        Instance.placePos = worldPos;
    }

    public static void SetGrabbing(bool grabbing) { if (Instance) Instance.SetGrab(grabbing); }

    public static void Show(bool on) { if (Instance) Instance.SetShown(on); }

    // ------------------------------------------------------------------

    void SetShown(bool on)
    {
        IsShown = on;
        foreach (var r in renderers) if (r) r.enabled = on;
        Cursor.visible = !on;
        if (on) SetGrab(IsGrabbing);
    }

    void SetGrab(bool g)
    {
        IsGrabbing = g;
        if (openHand && grabHand)
        {
            openHand.SetActive(!g);
            grabHand.SetActive(g);
        }
    }

    void LateUpdate()
    {
        if (!IsShown || cam == null) { placed = false; return; }
        Vector3 target = placed
            ? placePos
            : cam.ScreenPointToRay(GameInput.MousePos).GetPoint(distanceFromCamera);
        placed = false;
        float k = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, target, k);
        transform.rotation = cam.transform.rotation * Quaternion.Euler(rotationOffset);
    }

    void OnDisable() { Cursor.visible = true; }
}
