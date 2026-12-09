using System.Collections.Generic;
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
    [Tooltip("How many points along the held knife length are tested against the potato.")]
    public int bladeSamples = 7;
    [Tooltip("Portion of the knife length that can peel (0.1 = small spot, 1 = full length).")]
    [Range(0.1f, 1f)] public float bladeRange = 0.7f;

    [Header("Controls")]
    public float rotateSpeed = 0.35f;
    [Tooltip("Lifts the potato up off the table when no Hold Point is assigned.")]
    public float liftHeight = 1.5f;
    [Tooltip("Slowly tumbles the potato so every side (including the underside) becomes reachable.")]
    public bool autoRotate = true;
    [Tooltip("Auto-rotation speed in degrees/sec around camera right (X) and camera up (Y).")]
    public Vector2 autoRotateSpeed = new Vector2(22f, 9f);
    [Tooltip("Pause the auto-rotation while actively holding left-click to peel.")]
    public bool pauseAutoRotateWhilePeeling = false;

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
    HandActions handActions;
    AudioSource peelLoop;
    bool stroking, finished;
    Vector2 lastMouse;
    Vector3 lastHitPoint;
    Vector3 strokeDir = Vector3.forward;
    float finishTimer = -1f;
    Collider[] potatoColliders;
    Vector3 potatoStartPos;
    readonly List<RaycastHit> bladeHits = new List<RaycastHit>(16);

    void Start()
    {
        if (cam == null) cam = Camera.main;
        handActions = FindFirstObjectByType<HandActions>();
        if (knife) knifeTool = GrabbableTool.On(knife);
        if (potato)
        {
            potatoStartPos = potato.transform.position;
            var rb = potato.GetComponent<Rigidbody>();
            if (rb) rb.isKinematic = true;
            potatoColliders = potato.GetComponentsInChildren<Collider>();
        }
        lastMouse = GameInput.MousePos;
    }

    void OnDisable()
    {
        EndStroke();
        if (peelLoop && peelLoop.isPlaying) peelLoop.Stop();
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
        if (handActions == null) handActions = FindFirstObjectByType<HandActions>();

        // the potato stays in the other hand
        Vector3 targetPos = holdPoint ? holdPoint.position : potatoStartPos + Vector3.up * liftHeight;
        if (holdPoint || liftHeight != 0f)
            potato.transform.position = Vector3.Lerp(potato.transform.position, targetPos, 1f - Mathf.Exp(-8f * Time.deltaTime));

        // turn the potato (manual right-drag or gentle auto-tumble)
        if (GameInput.RightHeld)
        {
            EndStroke();
            Transform t = potato.transform;
            Vector3 pivot = t.GetComponent<Renderer>() ? t.GetComponent<Renderer>().bounds.center : t.position;
            t.RotateAround(pivot, cam.transform.up, -delta.x * rotateSpeed);
            t.RotateAround(pivot, cam.transform.right, delta.y * rotateSpeed);
        }
        else if (autoRotate && !(pauseAutoRotateWhilePeeling && stroking))
        {
            Transform t = potato.transform;
            Vector3 pivot = t.GetComponent<Renderer>() ? t.GetComponent<Renderer>().bounds.center : t.position;
            if (autoRotateSpeed.x != 0f) t.RotateAround(pivot, cam.transform.right, autoRotateSpeed.x * Time.deltaTime);
            if (autoRotateSpeed.y != 0f) t.RotateAround(pivot, cam.transform.up, autoRotateSpeed.y * Time.deltaTime);
        }

        bool hasKnife = knifeTool == null || knifeTool.IsHeld;
        bool canUse = knifeTool == null || knifeTool.ReadyToUse;
        bool removedSomething = false;
        bool onPotato = false;

        if (hasKnife && canUse && GameInput.Held && !GameInput.RightHeld && CollectPeelHits(mouse, bladeHits))
        {
            onPotato = true;
            RaycastHit hit = bladeHits[bladeHits.Count / 2];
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

    bool CollectPeelHits(Vector2 mouse, List<RaycastHit> hits)
    {
        hits.Clear();

        Transform toolRoot = (handActions != null && handActions.CurrentPickable is MonoBehaviour held)
            ? held.transform
            : knife;

        if (toolRoot != null)
        {
            int count = Mathf.Max(2, bladeSamples);
            var renderers = toolRoot.GetComponentsInChildren<Renderer>();
            for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
            {
                Renderer r = renderers[rIdx];
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;

                Bounds b;
                Transform space = null;
                if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null)
                {
                    b = mf.sharedMesh.bounds;
                    space = mf.transform;
                }
                else if (r is SkinnedMeshRenderer smr)
                {
                    b = smr.localBounds;
                    space = smr.rootBone ? smr.rootBone : smr.transform;
                }
                else
                {
                    b = r.bounds;
                }

                Vector3 ext = b.extents;
                Vector3 mainAxis;
                float mainHalf;
                if (ext.x >= ext.y && ext.x >= ext.z) { mainAxis = Vector3.right; mainHalf = ext.x; }
                else if (ext.y >= ext.z) { mainAxis = Vector3.up; mainHalf = ext.y; }
                else { mainAxis = Vector3.forward; mainHalf = ext.z; }

                float scaledHalf = mainHalf * bladeRange;
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / (count - 1) * 2f - 1f;
                    Vector3 localPt = b.center + mainAxis * (t * scaledHalf);
                    TryAddProjectedHit(space ? space.TransformPoint(localPt) : localPt, hits);
                }
            }
        }

        if (hits.Count == 0 && RayOnPotato(cam.ScreenPointToRay(mouse), out RaycastHit mouseHit))
            hits.Add(mouseHit);

        return hits.Count > 0;
    }

    void TryAddProjectedHit(Vector3 worldPoint, List<RaycastHit> hits)
    {
        Vector3 sp = cam.WorldToScreenPoint(worldPoint);
        if (sp.z <= 0f) return;
        if (!RayOnPotato(cam.ScreenPointToRay(sp), out RaycastHit hit)) return;
        hits.Add(hit);
    }

    bool RayOnPotato(Ray ray, out RaycastHit best)
    {
        best = default;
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
