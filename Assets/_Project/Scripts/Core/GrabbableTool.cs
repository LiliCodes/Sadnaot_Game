using System.Collections;
using UnityEngine;

/// <summary>
/// Something the hand can pick up with a LONG PRESS: the knife, the spoon, a sauce bottle,
/// a bowl, the ladle. While held, the step's script moves it; when put back it returns to
/// where it was lying. The steps add this automatically to their tools if it's missing.
/// </summary>
public class GrabbableTool : MonoBehaviour
{
    [Tooltip("How long you must hold the mouse on it to pick it up (seconds).")]
    public float holdTime = 0.25f;
    [Tooltip("Optional: the point where the hand holds it (a child object at the handle).")]
    public Transform grip;
    public AudioClip grabSound;
    public AudioClip putDownSound;

    /// <summary>The hand is holding it.</summary>
    public bool IsHeld { get; private set; }
    /// <summary>Held AND the button was released after picking it up (so the next click is a "use").</summary>
    public bool ReadyToUse => IsHeld && releasedSinceGrab;
    /// <summary>Can it be picked up right now?</summary>
    public bool CanGrab { get; set; } = true;
    /// <summary>The player is pressing on it (before it's picked up).</summary>
    public bool IsBeingPressed => pressTime >= 0f;
    public bool IsReturning { get; private set; }

    public Vector3 RestPosition { get; private set; }
    public Quaternion RestRotation { get; private set; }
    public Vector3 GripPosition => grip ? grip.position : transform.position;

    Camera cam;
    float pressTime = -1f;
    bool releasedSinceGrab;

    /// <summary>Only one tool can be in the hand.</summary>
    public static GrabbableTool InHand { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => InHand = null;

    void Awake()
    {
        RestPosition = transform.position;
        RestRotation = transform.rotation;
        GameInput.EnsureClickable(transform);
    }

    void Update()
    {
        if (cam == null) cam = Camera.main;

        if (IsHeld)
        {
            if (!GameInput.Held) releasedSinceGrab = true;
            return;
        }
        if (IsReturning || !CanGrab || InHand != null) { pressTime = -1f; return; }

        if (GameInput.Pressed && IsMouseOverSelf())
            pressTime = Time.time;

        if (pressTime >= 0f)
        {
            if (!GameInput.Held) { pressTime = -1f; transform.position = RestPosition; return; }
            float k = Mathf.Clamp01((Time.time - pressTime) / Mathf.Max(0.01f, holdTime));
            // lifts a little while you hold, so you can feel it being picked up
            transform.position = RestPosition + Vector3.up * 0.01f * k;
            if (k >= 1f) Grab();
        }
    }

    bool IsMouseOverSelf()
    {
        if (cam == null) return false;
        if (GameInput.RaycastMouse(cam, out RaycastHit hit) && GameInput.IsPartOf(hit.transform, transform))
            return true;

        // Fallback: directly test this tool's own colliders so overlapping props can't block grabbing it.
        Ray ray = cam.ScreenPointToRay(GameInput.MousePos);
        foreach (var c in GetComponentsInChildren<Collider>())
        {
            if (c && c.enabled && c.Raycast(ray, out _, 50f))
                return true;
        }
        return false;
    }

    void Grab()
    {
        pressTime = -1f;
        IsHeld = true;
        releasedSinceGrab = false;
        InHand = this;
        GameAudio.Play(grabSound);
        HandCursor.SetGrabbing(true);
    }

    void LateUpdate()
    {
        if (IsHeld) HandCursor.PlaceAt(GripPosition);
    }

    /// <summary>Put it back where it was lying (smoothly).</summary>
    public void PutBack()
    {
        if (!IsHeld && !IsBeingPressed) return;
        Release();
        if (gameObject.activeInHierarchy) StartCoroutine(Return());
        else { transform.position = RestPosition; transform.rotation = RestRotation; }
    }

    /// <summary>Let go of it without moving it back (e.g. it stays in the pot).</summary>
    public void Release()
    {
        IsHeld = false;
        pressTime = -1f;
        if (InHand == this) InHand = null;
        HandCursor.SetGrabbing(false);
    }

    IEnumerator Return()
    {
        IsReturning = true;
        Vector3 p0 = transform.position; Quaternion r0 = transform.rotation;
        for (float t = 0; t < 1f; t += Time.deltaTime / 0.35f)
        {
            float e = t * t * (3f - 2f * t);
            transform.position = Vector3.Lerp(p0, RestPosition, e) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.03f;
            transform.rotation = Quaternion.Slerp(r0, RestRotation, e);
            yield return null;
        }
        transform.position = RestPosition; transform.rotation = RestRotation;
        IsReturning = false;
        GameAudio.Play(putDownSound);
    }

    void OnDisable()
    {
        if (IsHeld) Release();
        IsReturning = false;
    }

    /// <summary>Get the tool component (adds one if missing).</summary>
    public static GrabbableTool On(Transform t)
    {
        if (t == null) return null;
        var g = t.GetComponent<GrabbableTool>();
        return g ? g : t.gameObject.AddComponent<GrabbableTool>();
    }
}
