using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Potato Please–style peeling. Put it on an object inside the potato station.
///   • Long press on the knife            → the hand picks it up
///   • Hold the mouse and drag on the potato → peel
///   • Right mouse (hold + drag)           → turn the potato
/// When the potato is peeled the knife goes back and On Finished is called.
/// </summary>
public class PeelingController : MonoBehaviour
{
    [Header("References")]
    public Camera cam;
    public PotatoPeeler potato;
    [Tooltip("Empty object in front of the camera where the potato is held.")]
    public Transform holdPoint;

    [Header("Knife")]
    [Tooltip("The knife lying on the table. Long press to pick it up. (Empty = peel straight with the mouse.)")]
    public Transform knife;
    [Tooltip("Rotate until the knife points the right way on the potato.")]
    public Vector3 knifeRotationOffset = Vector3.zero;
    public float knifeFollowSpeed = 25f;

    [Header("Controls")]
    public float rotateSpeed = 0.35f;

    [Header("When the potato is done")]
    [Tooltip("ON: press Space to throw the peeled potato into the pot. OFF: the step ends by itself.")]
    public bool requireThrow = false;
    public float throwForce = 4f;
    public float finishDelay = 1.0f;
    [Tooltip("Connect to CookingSteps → CompleteCurrentStep.")]
    public UnityEvent onFinished;

    [Header("Sound (optional)")]
    [Tooltip("Looping peeling sound while the knife removes skin.")]
    public AudioClip peelLoopSound;
    public AudioClip throwSound;

    GrabbableTool knifeTool;
    AudioSource peelLoop;
    bool stroking, finished;
    Vector2 lastMouse;
    Vector3 lastHitPoint;
    Vector3 strokeDir = Vector3.forward;
    float finishTimer = -1f;
    Collider[] potatoColliders;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (knife) knifeTool = GrabbableTool.On(knife);
        if (potato)
        {
            var rb = potato.GetComponent<Rigidbody>();
            if (rb) rb.isKinematic = true;
            potatoColliders = potato.GetComponentsInChildren<Collider>();
        }
        lastMouse = GameInput.MousePos;
    }

    void Update()
    {
        Vector2 mouse = GameInput.MousePos;
        Vector2 delta = mouse - lastMouse;
        lastMouse = mouse;

        if (finishTimer >= 0f)
        {
            finishTimer -= Time.deltaTime;
            if (finishTimer < 0f) Finish();
        }
        if (potato == null || finished) { FadeSound(false); return; }
        if (potatoColliders == null || potatoColliders.Length == 0) potatoColliders = potato.GetComponentsInChildren<Collider>();

        // the potato stays in the other hand
        if (holdPoint)
            potato.transform.position = Vector3.Lerp(potato.transform.position, holdPoint.position, 1f - Mathf.Exp(-12f * Time.deltaTime));

        // turn the potato
        if (GameInput.RightHeld)
        {
            EndStroke();
            Transform t = potato.transform;
            Vector3 pivot = t.GetComponent<Renderer>() ? t.GetComponent<Renderer>().bounds.center : t.position;
            t.RotateAround(pivot, cam.transform.up, -delta.x * rotateSpeed);
            t.RotateAround(pivot, cam.transform.right, delta.y * rotateSpeed);
        }

        bool hasKnife = knifeTool == null || knifeTool.IsHeld;
        bool canUse = knifeTool == null || knifeTool.ReadyToUse;
        bool removedSomething = false;
        bool onPotato = false;

        if (hasKnife && canUse && GameInput.Held && !GameInput.RightHeld && RayOnPotato(mouse, out RaycastHit hit))
        {
            onPotato = true;
            if (!stroking) { potato.BeginStroke(); stroking = true; lastHitPoint = hit.point; }
            Vector3 move = hit.point - lastHitPoint;
            if (move.sqrMagnitude > 1e-8f) strokeDir = Vector3.Lerp(strokeDir, move.normalized, 0.5f);
            lastHitPoint = hit.point;
            removedSomething = potato.PeelAt(hit.point, hit.normal) > 0f;
            MoveKnifeTo(hit.point, hit.normal);
        }
        else EndStroke();

        // knife in the hand but not on the potato: it follows the mouse
        if (knifeTool != null && knifeTool.IsHeld && !onPotato)
        {
            Vector3 c = potato.transform.position;
            Plane plane = new Plane(-cam.transform.forward, c - cam.transform.forward * 0.05f);
            Vector3 p = GameInput.MouseOnPlane(cam, plane, c);
            MoveKnifeTo(p, -cam.transform.forward);
        }

        FadeSound(removedSomething);

        if (potato.IsFullyPeeled)
        {
            if (!requireThrow) { EndPeeling(); finishTimer = finishDelay; }
            else if (GameInput.SpacePressed) ThrowPotato();
        }
    }

    bool RayOnPotato(Vector2 mouse, out RaycastHit best)
    {
        best = default;
        Ray ray = cam.ScreenPointToRay(mouse);
        float bestD = float.MaxValue; bool found = false;
        foreach (var c in potatoColliders)
        {
            if (c && c.Raycast(ray, out RaycastHit h, 50f) && h.distance < bestD) { best = h; bestD = h.distance; found = true; }
        }
        return found;
    }

    void EndPeeling()
    {
        EndStroke();
        if (knifeTool) knifeTool.PutBack();
        potato = null;
    }

    void ThrowPotato()
    {
        GameAudio.Play(throwSound);
        var p = potato;
        EndPeeling();
        p.transform.SetParent(null, true);
        var rb = p.GetComponent<Rigidbody>();
        if (rb == null) rb = p.gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        Vector3 dir = (cam.transform.forward + cam.transform.up * 0.35f).normalized;
        rb.AddForce(dir * throwForce, ForceMode.VelocityChange);
        rb.AddTorque(Random.insideUnitSphere * 5f, ForceMode.VelocityChange);
        finishTimer = finishDelay;
    }

    void Finish()
    {
        if (finished) return;
        finished = true;
        FadeSound(false);
        onFinished?.Invoke();
    }

    void EndStroke()
    {
        if (!stroking) return;
        stroking = false;
        if (potato) potato.EndStroke();
    }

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

    void FadeSound(bool on)
    {
        if (peelLoop == null && peelLoopSound) peelLoop = GameAudio.MakeLoop(gameObject, peelLoopSound);
        GameAudio.FadeLoop(peelLoop, on, 1f, on ? 12f : 4f);
    }
}
