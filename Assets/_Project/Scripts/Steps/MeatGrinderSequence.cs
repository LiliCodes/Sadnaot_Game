using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Plays a playful "raw meat -> grinder -> ground meat -> bowl spot" sequence
/// using only transform animation and renderer visibility on your existing models.
///
/// Attach this to its own empty GameObject (for example "GrindingSequence"),
/// NOT to one of the models it animates. Assign every field in the Inspector,
/// then call PlayGrindingAnimation() from gameplay (or use the component's
/// context menu while in Play mode to test).
///
/// Nothing here assumes object names, hierarchy, scale or model axes:
/// - Every target position comes from a Transform you place yourself.
/// - Arcs and bounces use Unity's world up (Vector3.up), never a model's local axis.
/// - The handle turns around an axis you choose in the Inspector, in the handle's own local space.
/// </summary>
[DisallowMultipleComponent]
public class MeatGrinderSequence : MonoBehaviour
{
    public enum LocalAxis { X, Y, Z }

    // ------------------------------------------------------------------ Models
    [Header("Models (drag in from the Hierarchy)")]
    [Tooltip("The raw meat object. It is moved into the grinder and hidden.")]
    [SerializeField] private Transform rawMeat;

    [Tooltip("The ground meat object. It is hidden at start, then appears at the outlet and falls to the landing point.")]
    [SerializeField] private Transform groundMeat;

    [Tooltip("The grinder object that should vibrate while grinding (usually the grinder's root).")]
    [SerializeField] private Transform grinderBody;

    [Tooltip("OPTIONAL. The separate crank handle (or a pivot object you created that holds the handle parts). " +
             "Leave empty if the handle is not a separate object. It must NOT be the grinder body itself or one of its parents.")]
    [SerializeField] private Transform grinderHandle;

    // ------------------------------------------------------------------ Targets
    [Header("Target points (empty GameObjects you place in the scene)")]
    [Tooltip("Centre of the grinder's top opening (hopper mouth). The raw meat arcs to here first.")]
    [SerializeField] private Transform hopperOpeningPoint;

    [Tooltip("A point a little inside/below the hopper opening. The raw meat slides down to here and is hidden on arrival.")]
    [SerializeField] private Transform hopperInsidePoint;

    [Tooltip("Where the ground meat appears: at the grinder's outlet (the front plate the meat comes out of).")]
    [SerializeField] private Transform outletPoint;

    [Tooltip("Where the ground meat lands. Placeholder for the future bowl; later, move this point inside the bowl.")]
    [SerializeField] private Transform landingPoint;

    // ------------------------------------------------------------------ Raw meat timing
    [Header("1. Raw meat into the grinder")]
    [Min(0f)] [SerializeField] private float anticipationDuration = 0.15f;
    [Tooltip("Seconds for the hop from the raw meat's start position to the hopper opening.")]
    [Min(0.01f)] [SerializeField] private float moveToOpeningDuration = 0.6f;
    [Tooltip("How high (world units) above the higher of the two points the hop peaks.")]
    [Min(0f)] [SerializeField] private float moveArcHeight = 0.3f;
    [Tooltip("Seconds for the slide from the opening down to the inside point.")]
    [Min(0.01f)] [SerializeField] private float dropIntoHopperDuration = 0.25f;
    [Tooltip("Uniform scale the raw meat shrinks to (relative to its own scale) as it disappears inside.")]
    [Range(0.1f, 1f)] [SerializeField] private float rawMeatScaleInside = 0.75f;

    // ------------------------------------------------------------------ Grinding
    [Header("2. Grinding (vibration + handle)")]
    [Min(0.01f)] [SerializeField] private float grindDuration = 1.6f;

    [Tooltip("Vibration size in world units. Tune to your grinder's size in the scene.")]
    [Min(0f)] [SerializeField] private float vibrationAmplitude = 0.01f;
    [Tooltip("Vibration speed (shakes per second, roughly).")]
    [Min(0f)] [SerializeField] private float vibrationFrequency = 28f;

    [Tooltip("Which of the HANDLE's local axes is the crank axle. Check it in the Scene view (see setup notes).")]
    [SerializeField] private LocalAxis handleRotationAxis = LocalAxis.Z;
    [Tooltip("Turn the other way.")]
    [SerializeField] private bool reverseHandleDirection = false;
    [Tooltip("Full turns of the crank during grinding. Fractions are fine; the handle always returns to its start rotation.")]
    [Min(0f)] [SerializeField] private float handleTurns = 2f;
    [Tooltip("Seconds to ease the handle back to its exact starting rotation after grinding.")]
    [Min(0f)] [SerializeField] private float handleReturnDuration = 0.2f;

    // ------------------------------------------------------------------ Ground meat
    [Header("3. Ground meat out and into the bowl spot")]
    [Tooltip("When the ground meat pops out, as a fraction of the grind duration (0 = at grind start, 1 = at grind end).")]
    [Range(0f, 1f)] [SerializeField] private float groundMeatAppearAt = 0.55f;
    [Tooltip("Seconds for the ground meat to pop from tiny to full size at the outlet.")]
    [Min(0.01f)] [SerializeField] private float popOutDuration = 0.3f;
    [Tooltip("Pause at the outlet after grinding, before the fall.")]
    [Min(0f)] [SerializeField] private float pauseBeforeFall = 0.1f;
    [Tooltip("Seconds for the arc from the outlet to the landing point.")]
    [Min(0.01f)] [SerializeField] private float fallDuration = 0.55f;
    [Tooltip("Extra upward lift (world units) of the fall arc. Small values give a short, slightly bouncy arc.")]
    [Min(0f)] [SerializeField] private float fallArcHeight = 0.15f;
    [Tooltip("Number of small hops after landing (0 = none).")]
    [Range(0, 4)] [SerializeField] private int landingBounces = 2;
    [Tooltip("Height (world units) of the first landing hop. Each later hop is smaller.")]
    [Min(0f)] [SerializeField] private float landingBounceHeight = 0.05f;
    [Tooltip("Seconds for the first landing hop. Later hops are quicker.")]
    [Min(0.01f)] [SerializeField] private float landingBounceDuration = 0.18f;

    // ------------------------------------------------------------------ Misc
    [Header("Behaviour")]
    [Tooltip("Hide the ground meat as soon as the scene starts.")]
    [SerializeField] private bool hideGroundMeatOnStart = true;

    [Header("Sound (optional)")]
    [Tooltip("Played while the grinder is running.")]
    public AudioClip grindSound;
    [Range(0f, 1f)] public float grindSoundVolume = 0.8f;

    [Header("Events (optional hooks for sound, particles, next step...)")]
    public UnityEvent onGrindingStarted;
    public UnityEvent onRawMeatEntered;
    public UnityEvent onGroundMeatAppeared;
    public UnityEvent onGroundMeatLanded;
    public UnityEvent onGrindingFinished;

    // ------------------------------------------------------------------ State
    public bool IsPlaying { get; private set; }

    private AudioSource grindAudioSource;
    private Vector3 rawStartPos;
    private Quaternion rawStartRot;
    private Vector3 rawStartScale;
    private Vector3 groundStartScale;
    private Vector3 grinderStartLocalPos;
    private Quaternion handleStartLocalRot;
    private bool handleUsable;
    private float handleCurrentAngle;

    private void Awake()
    {
        CaptureStartState();
        if (hideGroundMeatOnStart && groundMeat != null) SetVisible(groundMeat, false);
    }

    private void CaptureStartState()
    {
        if (rawMeat != null)
        {
            rawStartPos = rawMeat.position;
            rawStartRot = rawMeat.rotation;
            rawStartScale = rawMeat.localScale;
        }
        if (groundMeat != null) groundStartScale = groundMeat.localScale;
        if (grinderBody != null) grinderStartLocalPos = grinderBody.localPosition;
        handleUsable = CheckHandle();
        if (handleUsable) handleStartLocalRot = grinderHandle.localRotation;
    }

    // ================================================================== Public API

    /// <summary>Starts the sequence. Ignored while it is already playing.</summary>
    [ContextMenu("Play Grinding Animation")]
    public void PlayGrindingAnimation()
    {
        if (IsPlaying) return;
        if (!Application.isPlaying)
        {
            Debug.LogWarning($"{nameof(MeatGrinderSequence)}: enter Play mode to test the animation.", this);
            return;
        }
        if (!isActiveAndEnabled)
        {
            Debug.LogWarning($"{nameof(MeatGrinderSequence)}: the component or its GameObject is disabled, so it cannot play.", this);
            return;
        }
        if (!ValidateSetup()) return;

        StartCoroutine(Sequence());
    }

    /// <summary>Stops the sequence (if playing) and puts everything back to its starting state.</summary>
    [ContextMenu("Reset To Start")]
    public void ResetToStart()
    {
        StopAllCoroutines(); // stops the sequence and the ground-meat pop-out
        StopGrindSound();
        IsPlaying = false;
        RestoreStartState();
    }

    // ================================================================== Sequence

    private IEnumerator Sequence()
    {
        IsPlaying = true;
        RestoreStartState(); // makes the sequence replayable after it has finished
        onGrindingStarted?.Invoke();

        // --- 1. Raw meat: small squash (anticipation), hop to the opening, slide inside, hide.
        if (anticipationDuration > 0f)
        {
            yield return Tween(anticipationDuration, t =>
            {
                float s = 1f - 0.12f * Mathf.Sin(t * Mathf.PI); // quick dip and back
                rawMeat.localScale = rawStartScale * s;
            });
        }

        Vector3 openPos = hopperOpeningPoint.position;
        float peakY = Mathf.Max(rawStartPos.y, openPos.y) + moveArcHeight;
        yield return Tween(moveToOpeningDuration, t =>
        {
            float e = EaseInOutSine(t);
            Vector3 p = Vector3.Lerp(rawStartPos, openPos, e);
            p.y = ArcY(rawStartPos.y, peakY, openPos.y, e);
            rawMeat.position = p;
            rawMeat.localScale = rawStartScale * (1f + 0.1f * Mathf.Sin(t * Mathf.PI)); // light stretch mid-air
        });

        Vector3 insidePos = hopperInsidePoint.position;
        yield return Tween(dropIntoHopperDuration, t =>
        {
            float e = t * t; // ease in: gets sucked in
            rawMeat.position = Vector3.LerpUnclamped(openPos, insidePos, e);
            rawMeat.localScale = rawStartScale * Mathf.Lerp(1f, rawMeatScaleInside, e);
        });
        rawMeat.position = insidePos;
        SetVisible(rawMeat, false);
        onRawMeatEntered?.Invoke();

        // --- 2. Grinding: vibration + handle, with the ground meat popping out partway through.
        StartGrindSound();
        StartCoroutine(PopOutAfter(grindDuration * groundMeatAppearAt));

        float spinDegrees = handleTurns * 360f * (reverseHandleDirection ? -1f : 1f);
        float seed = Random.value * 100f;
        yield return Tween(grindDuration, t =>
        {
            // Vibration, faded in and out so it never snaps.
            // Max() guards against Sin(PI) returning a tiny negative number (Sqrt of it is NaN).
            float envelope = Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)));
            float time = t * grindDuration * vibrationFrequency;
            Vector3 jitter = new Vector3(
                Mathf.PerlinNoise(seed, time) - 0.5f,
                Mathf.PerlinNoise(seed + 17.3f, time) - 0.5f,
                Mathf.PerlinNoise(seed + 41.7f, time) - 0.5f) * (2f * vibrationAmplitude * envelope);
            SetGrinderWorldOffset(jitter);

            if (handleUsable) SetHandleAngle(spinDegrees * EaseInOutSine(t));
        });
        StopGrindSound();
        grinderBody.localPosition = grinderStartLocalPos;

        // Ease the handle back to its exact starting rotation.
        if (handleUsable)
        {
            float from = Mathf.Repeat(handleCurrentAngle + 180f, 360f) - 180f; // shortest way back
            if (handleReturnDuration > 0f && Mathf.Abs(from) > 0.01f)
                yield return Tween(handleReturnDuration, t => SetHandleAngle(Mathf.Lerp(from, 0f, EaseInOutSine(t))));
            grinderHandle.localRotation = handleStartLocalRot;
        }

        // Make sure the pop has finished (e.g. if appearAt = 1).
        while (groundMeatPopping) yield return null;

        if (pauseBeforeFall > 0f) yield return new WaitForSeconds(pauseBeforeFall);

        // --- 3. Ground meat: short arc from outlet to landing point.
        Vector3 fallStart = groundMeat.position;
        Vector3 land = landingPoint.position; // read now, so moving the point (or bowl) later just works
        float fallPeakY = Mathf.Max(fallStart.y, land.y) + fallArcHeight;
        yield return Tween(fallDuration, t =>
        {
            // Linear horizontal + parabola-like vertical feels like a toss under gravity.
            Vector3 p = Vector3.Lerp(fallStart, land, t);
            p.y = ArcY(fallStart.y, fallPeakY, land.y, t);
            groundMeat.position = p;
        });
        groundMeat.position = land;

        // Landing squish + small decaying hops (uniform scale only; no local axes assumed).
        float hopH = landingBounceHeight;
        float hopT = landingBounceDuration;
        yield return Squish(0.12f, 0.8f);
        for (int i = 0; i < landingBounces; i++)
        {
            float h = hopH, d = hopT;
            yield return Tween(d, t => groundMeat.position = land + Vector3.up * (h * 4f * t * (1f - t)));
            groundMeat.position = land;
            yield return Squish(d * 0.5f, 0.9f + 0.05f * i);
            hopH *= 0.45f;
            hopT *= 0.75f;
        }

        // --- 4. Final state: raw meat hidden, ground meat visible at the landing point.
        groundMeat.position = land;
        groundMeat.localScale = groundStartScale;
        SetVisible(groundMeat, true);
        SetVisible(rawMeat, false);
        onGroundMeatLanded?.Invoke();

        IsPlaying = false;
        onGrindingFinished?.Invoke();
    }

    private bool groundMeatPopping;

    private IEnumerator PopOutAfter(float delay)
    {
        groundMeatPopping = true;
        if (delay > 0f) yield return new WaitForSeconds(delay);

        groundMeat.position = outletPoint.position;
        groundMeat.localScale = Vector3.zero;
        SetVisible(groundMeat, true);
        onGroundMeatAppeared?.Invoke();

        yield return Tween(popOutDuration, t => groundMeat.localScale = groundStartScale * EaseOutBack(t));
        groundMeat.localScale = groundStartScale;
        groundMeatPopping = false;
    }

    private IEnumerator Squish(float duration, float minScale)
    {
        if (duration <= 0f) yield break;
        yield return Tween(duration, t =>
        {
            float s = Mathf.Lerp(1f, minScale, Mathf.Sin(t * Mathf.PI));
            groundMeat.localScale = groundStartScale * s;
        });
        groundMeat.localScale = groundStartScale;
    }

    // ================================================================== Helpers

    private void StartGrindSound()
    {
        if (grindSound == null) return;
        if (grindAudioSource == null) grindAudioSource = GameAudio.MakeLoop(gameObject, grindSound);
        if (grindAudioSource == null) return;
        grindAudioSource.volume = grindSoundVolume * (GameAudio.Instance ? GameAudio.Instance.effectsVolume : 1f);
        grindAudioSource.time = 0f;
        grindAudioSource.Play();
    }

    private void StopGrindSound()
    {
        if (grindAudioSource != null && grindAudioSource.isPlaying)
            grindAudioSource.Stop();
    }

    private void RestoreStartState()
    {
        if (rawMeat != null)
        {
            rawMeat.SetPositionAndRotation(rawStartPos, rawStartRot);
            rawMeat.localScale = rawStartScale;
            SetVisible(rawMeat, true);
        }
        if (groundMeat != null)
        {
            groundMeat.localScale = groundStartScale;
            SetVisible(groundMeat, false);
        }
        groundMeatPopping = false;
        if (grinderBody != null) grinderBody.localPosition = grinderStartLocalPos;
        if (handleUsable) grinderHandle.localRotation = handleStartLocalRot;
        handleCurrentAngle = 0f;
    }

    private void SetHandleAngle(float degrees)
    {
        handleCurrentAngle = degrees;
        grinderHandle.localRotation = handleStartLocalRot * Quaternion.AngleAxis(degrees, AxisVector(handleRotationAxis));
    }

    // Applies a WORLD-space jitter to the grinder while only touching its localPosition.
    private void SetGrinderWorldOffset(Vector3 worldOffset)
    {
        Vector3 localOffset = grinderBody.parent != null
            ? grinderBody.parent.InverseTransformVector(worldOffset)
            : worldOffset;
        grinderBody.localPosition = grinderStartLocalPos + localOffset;
    }

    private static Vector3 AxisVector(LocalAxis a)
    {
        switch (a)
        {
            case LocalAxis.X: return Vector3.right;
            case LocalAxis.Y: return Vector3.up;
            default: return Vector3.forward;
        }
    }

    // Hides/shows every Renderer under the object. Using renderers (not SetActive)
    // keeps this safe wherever the script lives and keeps any colliders/scripts on the models alive.
    private static void SetVisible(Transform root, bool visible)
    {
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
    }

    private static IEnumerator Tween(float duration, System.Action<float> step)
    {
        if (duration <= 0f) { step(1f); yield break; }
        float elapsed = 0f;
        while (elapsed < duration)
        {
            step(Mathf.Clamp01(elapsed / duration));
            yield return null;
            elapsed += Time.deltaTime;
        }
        step(1f);
    }

    // Smooth arc through (0,start) -> (peak) -> (1,end), with the peak placed so the curve stays smooth.
    private static float ArcY(float startY, float peakY, float endY, float t)
    {
        // Quadratic Bezier whose highest point equals peakY (when peakY is above both ends).
        float a = Mathf.Sqrt(Mathf.Max(peakY - startY, 0f));
        float b = Mathf.Sqrt(Mathf.Max(peakY - endY, 0f));
        float controlY = (a + b) > 1e-5f ? peakY + a * b : peakY; // gives exact peak height
        float u = 1f - t;
        return u * u * startY + 2f * u * t * controlY + t * t * endY;
    }

    private static float EaseInOutSine(float t) => -(Mathf.Cos(Mathf.PI * t) - 1f) * 0.5f;

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float x = t - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }

    // ================================================================== Validation

    private bool CheckHandle()
    {
        if (grinderHandle == null) return false;
        if (grinderBody != null && (grinderHandle == grinderBody || grinderBody.IsChildOf(grinderHandle)))
        {
            Debug.LogError($"{nameof(MeatGrinderSequence)}: 'Grinder Handle' is the grinder body or one of its parents. " +
                           "Rotating it would spin the whole grinder, so the handle animation is skipped. " +
                           "Assign only the separate handle part (or its pivot object), or leave the field empty.", this);
            return false;
        }
        return true;
    }

    private bool Need(Object o, string label)
    {
        if (o != null) return true;
        Debug.LogError($"{nameof(MeatGrinderSequence)}: '{label}' is not assigned.", this);
        return false;
    }

    private bool ValidateSetup()
    {
        bool ok = true;
        ok &= Need(rawMeat, "Raw Meat");
        ok &= Need(groundMeat, "Ground Meat");
        ok &= Need(grinderBody, "Grinder Body");
        ok &= Need(hopperOpeningPoint, "Hopper Opening Point");
        ok &= Need(hopperInsidePoint, "Hopper Inside Point");
        ok &= Need(outletPoint, "Outlet Point");
        ok &= Need(landingPoint, "Landing Point");
        if (!ok) return false;

        if (transform.IsChildOf(rawMeat) || transform.IsChildOf(groundMeat))
            Debug.LogWarning($"{nameof(MeatGrinderSequence)}: put this component on its own GameObject, not on a meat model.", this);
        if (rawMeat.GetComponentInChildren<Renderer>(true) == null)
            Debug.LogWarning($"{nameof(MeatGrinderSequence)}: 'Raw Meat' has no Renderer, so it cannot be hidden.", this);
        if (groundMeat.GetComponentInChildren<Renderer>(true) == null)
            Debug.LogWarning($"{nameof(MeatGrinderSequence)}: 'Ground Meat' has no Renderer, so it cannot be shown or hidden.", this);
        if (rawMeat.IsChildOf(grinderBody) || groundMeat.IsChildOf(grinderBody))
            Debug.LogWarning($"{nameof(MeatGrinderSequence)}: a meat model is a child of the grinder body, so it will shake with the grinder.", this);

        // Re-read handle state in case fields were changed at runtime.
        bool wasUsable = handleUsable;
        handleUsable = CheckHandle();
        if (handleUsable && !wasUsable) handleStartLocalRot = grinderHandle.localRotation;
        return true;
    }

    private void OnDisable()
    {
        StopGrindSound();
        // If the object is disabled mid-sequence, don't leave things half-animated.
        if (IsPlaying) ResetToStart();
    }

#if UNITY_EDITOR
    // Draws the target points and the fall path in the Scene view so they are easy to place.
    private void OnDrawGizmos()
    {
        DrawPoint(hopperOpeningPoint, new Color(1f, 0.8f, 0.2f));
        DrawPoint(hopperInsidePoint, new Color(1f, 0.5f, 0.1f));
        DrawPoint(outletPoint, new Color(0.9f, 0.3f, 0.3f));
        DrawPoint(landingPoint, new Color(0.3f, 0.8f, 1f));

        if (outletPoint != null && landingPoint != null)
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.8f);
            Vector3 a = outletPoint.position, b = landingPoint.position;
            float peak = Mathf.Max(a.y, b.y) + fallArcHeight;
            Vector3 prev = a;
            for (int i = 1; i <= 20; i++)
            {
                float t = i / 20f;
                Vector3 p = Vector3.Lerp(a, b, t);
                p.y = ArcY(a.y, peak, b.y, t);
                Gizmos.DrawLine(prev, p);
                prev = p;
            }
        }
    }

    private static void DrawPoint(Transform t, Color c)
    {
        if (t == null) return;
        Gizmos.color = c;
        float size = UnityEditor.HandleUtility.GetHandleSize(t.position) * 0.12f;
        Gizmos.DrawWireSphere(t.position, size);
    }
#endif
}
