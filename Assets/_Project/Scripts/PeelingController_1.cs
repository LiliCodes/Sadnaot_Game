#if false // Temporarily disabled until PotatoPeeler.cs is added to the project
using UnityEngine;
using UnityEngine.Events;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Potato Please–style peeling station. Put it on the Camera (or any object).
///   • Left mouse (hold + drag) on the potato  → peel
///   • Right mouse (hold + drag)                → turn the potato in your hand
///   • Space when the potato is peeled          → throw it into the pot → next step
/// Works with both the old Input Manager and the new Input System.
/// </summary>
public class PeelingController : MonoBehaviour
{
    [Header("References")]
    public Camera cam;
    [Tooltip("The potato currently in your hand (can be left empty if a prefab is set).")]
    public PotatoPeeler potato;
    [Tooltip("Empty object in front of the camera where the potato is held.")]
    public Transform holdPoint;

    [Header("Knife (optional)")]
    public Transform knife;
    [Tooltip("Where the knife rests when it isn't touching the potato.")]
    public Transform knifeRestPoint;
    [Tooltip("Rotate this until your knife model points the right way on the potato.")]
    public Vector3 knifeRotationOffset = Vector3.zero;
    public float knifeFollowSpeed = 25f;

    [Header("Controls")]
    public float rotateSpeed = 0.35f;
    public float maxRayDistance = 10f;
    public LayerMask potatoLayers = ~0;

    [Header("When the potato is done")]
    [Tooltip("ON: the player presses Space to throw the peeled potato into the pot. OFF: the step ends as soon as it's peeled.")]
    public bool requireThrow = true;
    public float throwForce = 4f;
    [Tooltip("Seconds to wait (to watch the potato fall) before moving to the next step.")]
    public float finishDelay = 1.2f;
    [Tooltip("Called once when this step is finished. Connect it to CookingSteps → CompleteCurrentStep.")]
    public UnityEvent onFinished;

    [Header("Sound (optional)")]
    public AudioSource peelSound; // a looping scraping sound

    [Header("Debug")]
    public bool showProgressOnScreen = true;

    bool stroking;
    Vector2 lastMouse;
    Vector3 lastHitPoint;
    Vector3 strokeDir = Vector3.forward;
    float finishTimer = -1f;
    bool finished;
    float soundLevel;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (potato != null) Hold(potato);
        lastMouse = MousePos();
    }

    void Update()
    {
        Vector2 mouse = MousePos();
        Vector2 delta = mouse - lastMouse;
        lastMouse = mouse;

        // waiting to finish the step
        if (finishTimer >= 0f)
        {
            finishTimer -= Time.deltaTime;
            if (finishTimer < 0f) Finish();
        }
        if (potato == null) { MoveKnifeToRest(); FadeSound(false); return; }

        // keep the potato in the hand
        if (holdPoint != null)
            potato.transform.position = Vector3.Lerp(potato.transform.position, holdPoint.position, 1f - Mathf.Exp(-12f * Time.deltaTime));

        // turn the potato
        if (RightHeld())
        {
            EndStroke();
            Transform t = potato.transform;
            Vector3 pivot = t.GetComponent<Renderer>() ? t.GetComponent<Renderer>().bounds.center : t.position;
            t.RotateAround(pivot, cam.transform.up, -delta.x * rotateSpeed);
            t.RotateAround(pivot, cam.transform.right, delta.y * rotateSpeed);
        }

        // peel
        bool removedSomething = false;
        if (LeftHeld() && !RightHeld())
        {
            Ray ray = cam.ScreenPointToRay(mouse);
            if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, potatoLayers, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<PotatoPeeler>() == potato)
            {
                if (!stroking) { potato.BeginStroke(); stroking = true; lastHitPoint = hit.point; }

                Vector3 move = hit.point - lastHitPoint;
                if (move.sqrMagnitude > 1e-8f) strokeDir = Vector3.Lerp(strokeDir, move.normalized, 0.5f);
                lastHitPoint = hit.point;

                removedSomething = potato.PeelAt(hit.point, hit.normal) > 0f;
                MoveKnifeTo(hit.point, hit.normal);
            }
            else
            {
                EndStroke();
                MoveKnifeToRest();
            }
        }
        else
        {
            EndStroke();
            MoveKnifeToRest();
        }
        FadeSound(removedSomething);

        // done?
        if (potato.IsFullyPeeled)
        {
            if (!requireThrow) { EndStroke(); potato = null; finishTimer = finishDelay; }
            else if (ThrowPressed()) ThrowPotato();
        }
    }

    // ------------------------------------------------------------------ potato

    void Hold(PotatoPeeler p)
    {
        var rb = p.GetComponent<Rigidbody>();
        if (rb) rb.isKinematic = true;
    }

    void ThrowPotato()
    {
        EndStroke();
        potato.transform.SetParent(null, true); // keep it in the pot even when this station is turned off
        var rb = potato.GetComponent<Rigidbody>();
        if (rb == null) rb = potato.gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        Vector3 dir = (cam.transform.forward + cam.transform.up * 0.35f).normalized;
        rb.AddForce(dir * throwForce, ForceMode.VelocityChange);
        rb.AddTorque(Random.insideUnitSphere * 5f, ForceMode.VelocityChange);
        potato = null;
        finishTimer = finishDelay;
    }

    void Finish()
    {
        if (finished) return;
        finished = true;
        MoveKnifeToRest();
        FadeSound(false);
        onFinished?.Invoke();
    }

    void EndStroke()
    {
        if (!stroking) return;
        stroking = false;
        if (potato) potato.EndStroke();
    }

    // ------------------------------------------------------------------ knife

    void MoveKnifeTo(Vector3 point, Vector3 normal)
    {
        if (!knife) return;
        Vector3 fwd = Vector3.ProjectOnPlane(strokeDir, normal);
        if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.ProjectOnPlane(cam.transform.up, normal);
        Quaternion rot = Quaternion.LookRotation(fwd.normalized, normal) * Quaternion.Euler(knifeRotationOffset);
        float k = 1f - Mathf.Exp(-knifeFollowSpeed * Time.deltaTime);
        knife.position = Vector3.Lerp(knife.position, point, k);
        knife.rotation = Quaternion.Slerp(knife.rotation, rot, k);
    }

    void MoveKnifeToRest()
    {
        if (!knife || !knifeRestPoint) return;
        float k = 1f - Mathf.Exp(-10f * Time.deltaTime);
        knife.position = Vector3.Lerp(knife.position, knifeRestPoint.position, k);
        knife.rotation = Quaternion.Slerp(knife.rotation, knifeRestPoint.rotation, k);
    }

    // ------------------------------------------------------------------ sound

    void FadeSound(bool on)
    {
        if (!peelSound) return;
        soundLevel = Mathf.MoveTowards(soundLevel, on ? 1f : 0f, Time.deltaTime * (on ? 12f : 4f));
        peelSound.volume = soundLevel;
        if (soundLevel > 0f && !peelSound.isPlaying) { peelSound.loop = true; peelSound.Play(); }
        if (soundLevel <= 0f && peelSound.isPlaying) peelSound.Stop();
    }

    // ------------------------------------------------------------------ UI

    void OnGUI()
    {
        if (!showProgressOnScreen || potato == null) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = 22 };
        string text = $"Peeled: {Mathf.RoundToInt(potato.Progress * 100f)}%";
        if (potato.IsFullyPeeled && requireThrow) text += "   —   Space: throw it in the pot!";
        GUI.Label(new Rect(20, 20, 600, 40), text, style);
    }

    // ------------------------------------------------------------------ input (old + new)

    static Vector2 MousePos()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
        return Input.mousePosition;
#endif
    }

    static bool LeftHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.leftButton.isPressed;
#else
        return Input.GetMouseButton(0);
#endif
    }

    static bool RightHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.rightButton.isPressed;
#else
        return Input.GetMouseButton(1);
#endif
    }

    static bool ThrowPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#else
        return Input.GetKeyDown(KeyCode.Space);
#endif
    }
}
#endif
