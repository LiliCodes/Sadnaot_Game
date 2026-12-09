using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Pick the hot peppers from the plant. The mouse is the hand (HandCursor):
/// press on a pepper, pull it away from the plant until it snaps off,
/// and it flies into the bowl. When all peppers are picked, On Finished is called.
/// Each pepper must be its own object.
/// </summary>
public class PepperPicking : MonoBehaviour
{
    [Header("References")]
    public Camera cam;
    [Tooltip("All the peppers that can be picked (each its own object).")]
    public Transform[] peppers;
    [Tooltip("The bowl the peppers fly into.")]
    public Transform bowl;
    [Tooltip("How far from the bowl's centre the peppers can land (metres).")]
    public float bowlRadius = 0.05f;
    [Tooltip("How high above the bowl's pivot the peppers land.")]
    public float bowlLandingHeight = 0.02f;

    [Header("Feel")]
    [Tooltip("How far you must pull before the pepper snaps off (metres).")]
    public float pullDistance = 0.08f;
    [Tooltip("How much the pepper follows the pull before snapping (0..1).")]
    [Range(0f, 1f)] public float stretch = 0.3f;
    public float flyTime = 0.6f;

    [Header("Sound (optional)")]
    public AudioClip grabSound;
    [Tooltip("The 'snap' when a pepper comes off.")]
    public AudioClip pickSound;
    [Tooltip("When a pepper lands in the bowl.")]
    public AudioClip landSound;

    [Header("Finish")]
    public float finishDelay = 0.6f;
    [Tooltip("Connect to CookingSteps → CompleteCurrentStep.")]
    public UnityEvent onFinished;

    class PepperState { public Transform t; public Vector3 restPos; public Quaternion restRot; public bool picked; }
    readonly List<PepperState> state = new List<PepperState>();
    PepperState grabbed;
    Vector3 grabStart;
    Plane dragPlane;
    int landed;
    bool done;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        foreach (var p in peppers)
        {
            if (!p) continue;
            GameInput.EnsureClickable(p);
            state.Add(new PepperState { t = p, restPos = p.position, restRot = p.rotation });
        }
    }

    void Update()
    {
        if (cam == null || done) return;

        // the plane the hand moves on: facing the camera, through the plant
        Vector3 center = state.Count > 0 ? state[0].restPos : transform.position;
        if (grabbed != null) center = grabbed.restPos;
        dragPlane = new Plane(-cam.transform.forward, center);
        Vector3 mouse = GameInput.MouseOnPlane(cam, dragPlane, center);

        // the hand: on the pepper while pulling, otherwise under the mouse (at the plant)
        HandCursor.PlaceAt(grabbed != null ? grabbed.t.position : mouse);

        if (GameInput.Pressed && grabbed == null && GameInput.RaycastMouse(cam, out RaycastHit hit))
        {
            foreach (var p in state)
            {
                if (p.picked || !GameInput.IsPartOf(hit.transform, p.t)) continue;
                grabbed = p;
                grabStart = mouse;
                GameAudio.Play(grabSound);
                HandCursor.SetGrabbing(true);
                break;
            }
        }

        if (grabbed != null)
        {
            Vector3 pull = mouse - grabStart;
            float amount = pull.magnitude / Mathf.Max(0.001f, pullDistance);
            // the pepper stretches towards the hand and shakes a little
            Vector3 shake = Random.insideUnitSphere * 0.002f * Mathf.Clamp01(amount);
            grabbed.t.position = grabbed.restPos + Vector3.ClampMagnitude(pull * stretch, pullDistance * stretch) + shake;
            Vector3 axis = Vector3.Cross(cam.transform.forward, pull.normalized);
            grabbed.t.rotation = Quaternion.AngleAxis(Mathf.Clamp01(amount) * 25f, axis) * grabbed.restRot;

            if (amount >= 1f)
            {
                var p = grabbed;
                grabbed = null;
                p.picked = true;
                HandCursor.SetGrabbing(false);
                GameAudio.Play(pickSound);
                StartCoroutine(FlyToBowl(p));
            }
            else if (!GameInput.Held)
            {
                StartCoroutine(SpringBack(grabbed));
                grabbed = null;
                HandCursor.SetGrabbing(false);
            }
        }
    }

    IEnumerator SpringBack(PepperState p)
    {
        Vector3 from = p.t.position; Quaternion fromR = p.t.rotation;
        for (float t = 0; t < 1f; t += Time.deltaTime / 0.2f)
        {
            if (p.picked || grabbed == p) yield break;
            float e = 1f - Mathf.Pow(1f - t, 3f);
            p.t.position = Vector3.LerpUnclamped(from, p.restPos, e);
            p.t.rotation = Quaternion.Slerp(fromR, p.restRot, e);
            yield return null;
        }
        if (!p.picked && grabbed != p) { p.t.position = p.restPos; p.t.rotation = p.restRot; }
    }

    IEnumerator FlyToBowl(PepperState p)
    {
        p.t.SetParent(null, true);
        Vector3 from = p.t.position;
        Quaternion fromR = p.t.rotation;
        Vector2 r = Random.insideUnitCircle * bowlRadius;
        Vector3 to = (bowl ? bowl.position : from) + new Vector3(r.x, bowlLandingHeight, r.y);
        Quaternion toR = Quaternion.Euler(Random.Range(0f, 30f), Random.Range(0f, 360f), Random.Range(70f, 110f));
        float height = Mathf.Max(0.1f, Vector3.Distance(from, to) * 0.5f);
        for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, flyTime))
        {
            Vector3 pos = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * height;
            p.t.position = pos;
            p.t.rotation = Quaternion.Slerp(fromR, toR, t);
            yield return null;
        }
        p.t.position = to; p.t.rotation = toR;
        if (bowl) p.t.SetParent(bowl, true);
        GameAudio.Play(landSound);

        landed++;
        if (!done && landed >= state.Count)
        {
            done = true;
            yield return new WaitForSeconds(finishDelay);
            onFinished?.Invoke();
        }
    }
}
