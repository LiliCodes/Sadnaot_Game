using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 1) Sauces: long press on a bottle → the hand picks it up; move it over the pot and click → it pours.
/// 2) When all sauces are in, the soup starts cooking (bubbles, steam, sound).
/// 3) Long press on the spoon → the hand picks it up; hold the mouse and stir in circles.
///    While stirring the soup turns into a brown stew. When stirred enough, On Finished is called.
/// </summary>
public class SauceAndStir : MonoBehaviour
{
    [System.Serializable]
    public class Sauce
    {
        public string name = "Sauce";
        public Transform bottle;
        [Tooltip("Colour this sauce adds to the soup.")]
        public Color tint = new Color(0.45f, 0.15f, 0.08f);
        [Range(0f, 1f)] public float strength = 0.3f;
        [Tooltip("Optional: own sound (empty = the general sauce sound).")]
        public AudioClip sound;
        [HideInInspector] public bool used;
        [HideInInspector] public GrabbableTool tool;
    }

    [Header("References")]
    public Camera cam;
    public SoupPot soup;
    public Sauce[] sauces;

    [Header("Sauces")]
    [Tooltip("How high above the soup the bottle is carried (metres).")]
    public float carryHeight = 0.2f;
    public float bottleTilt = 135f;
    public float pourDuration = 1.0f;
    [Tooltip("Optional effect shown at the bottle's mouth while pouring.")]
    public GameObject pourEffect;
    [Tooltip("Sound of pouring sauce (used when a bottle has no own sound).")]
    public AudioClip sauceSound;

    [Header("Stirring")]
    [Tooltip("The spoon lying next to the pot. Can be picked up after the sauces.")]
    public Transform spoon;
    [Tooltip("Rotate until the spoon stands in the soup the right way.")]
    public Vector3 spoonRotationOffset = Vector3.zero;
    [Tooltip("How high the spoon's pivot is above the soup surface.")]
    public float spoonHeight = 0.05f;
    [Tooltip("Full circles needed.")]
    public float requiredTurns = 4f;
    [Tooltip("The colour of the finished stew.")]
    public Color stewColor = new Color(0.36f, 0.19f, 0.09f);
    [Tooltip("Looping stirring sound (plays while the spoon moves).")]
    public AudioClip stirLoopSound;

    [Header("Finish")]
    public float finishDelay = 1.0f;
    [Tooltip("Connect to CookingSteps → CompleteCurrentStep.")]
    public UnityEvent onFinished;

    public float StirProgress { get; private set; }

    GrabbableTool spoonTool;
    bool pouringSauce, cooking, finished;
    float lastAngle, turned;
    bool hasLast;
    Color mixColor;
    AudioSource stirLoop;
    GameObject effect;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        foreach (var s in sauces) if (s.bottle) s.tool = GrabbableTool.On(s.bottle);
        if (spoon) { spoonTool = GrabbableTool.On(spoon); spoonTool.CanGrab = false; }
        if (pourEffect) { effect = Instantiate(pourEffect); effect.SetActive(false); }
        stirLoop = GameAudio.MakeLoop(gameObject, stirLoopSound);
        if (AllSaucesUsed()) StartCooking();
    }

    void Update()
    {
        if (cam == null || finished) return;
        if (!cooking) UpdateSauces();
        else UpdateStirring();
    }

    bool AllSaucesUsed()
    {
        foreach (var s in sauces) if (s.bottle && !s.used) return false;
        return true;
    }

    Vector3 Center => soup ? soup.SurfaceCenter : transform.position;
    float Radius => soup ? soup.Radius : 0.1f;

    // ------------------------------------------------------------------ sauces

    void UpdateSauces()
    {
        foreach (var s in sauces) if (s.tool) s.tool.CanGrab = !s.used && !pouringSauce;
        if (pouringSauce) return;

        Sauce held = null;
        foreach (var s in sauces) if (s.tool && s.tool.IsHeld) held = s;
        if (held == null) return;

        Vector3 mouse = GameInput.MouseOnHeight(cam, Center.y + carryHeight);
        held.bottle.position = Vector3.Lerp(held.bottle.position, mouse, 1f - Mathf.Exp(-14f * Time.deltaTime));
        held.bottle.rotation = Quaternion.Slerp(held.bottle.rotation, held.tool.RestRotation, 1f - Mathf.Exp(-10f * Time.deltaTime));

        Vector3 toPot = Center - held.bottle.position; toPot.y = 0f;
        if (held.tool.ReadyToUse && GameInput.Pressed && toPot.magnitude < Radius * 1.2f)
            StartCoroutine(PourSauce(held));
    }

    IEnumerator PourSauce(Sauce s)
    {
        pouringSauce = true;
        Transform b = s.bottle;
        Vector3 pos = b.position;
        Vector3 toPot = Center - pos; toPot.y = 0f;
        Vector3 dir = toPot.sqrMagnitude > 1e-6f ? toPot.normalized : cam.transform.forward;
        Vector3 axis = Vector3.Cross(Vector3.up, dir);
        Quaternion r0 = b.rotation;
        Quaternion tilted = Quaternion.AngleAxis(bottleTilt, axis) * s.tool.RestRotation;

        for (float k = 0; k < 1f; k += Time.deltaTime / 0.3f)
        {
            b.rotation = Quaternion.Slerp(r0, tilted, k * k * (3f - 2f * k));
            yield return null;
        }

        GameAudio.Play(s.sound ? s.sound : sauceSound);
        if (effect) { effect.SetActive(true); effect.transform.position = pos; }
        for (float t = 0; t < pourDuration; t += Time.deltaTime)
        {
            if (soup) soup.Tint(s.tint, s.strength * Time.deltaTime / Mathf.Max(0.1f, pourDuration) * 3f);
            b.position = pos + Random.insideUnitSphere * 0.001f;
            HandCursor.PlaceAt(s.tool.GripPosition);
            yield return null;
        }
        if (effect) effect.SetActive(false);

        s.used = true;
        s.tool.PutBack();
        pouringSauce = false;

        if (AllSaucesUsed()) StartCooking();
    }

    // ------------------------------------------------------------------ cooking + stirring

    void StartCooking()
    {
        cooking = true;
        if (soup) { soup.SetCooking(true); mixColor = soup.CurrentColor; }
        if (spoonTool) spoonTool.CanGrab = true;
    }

    void UpdateStirring()
    {
        // the spoon must be in the hand first (long press on it)
        if (spoonTool != null && !spoonTool.IsHeld) { GameAudio.FadeLoop(stirLoop, false); hasLast = false; return; }

        Vector3 center = Center;
        float radius = Radius;
        Vector3 p = GameInput.MouseOnHeight(cam, center.y);
        Vector3 off = p - center; off.y = 0f;
        off = Vector3.ClampMagnitude(off, radius * 0.8f);
        Vector3 spoonTarget = center + off + Vector3.up * spoonHeight;

        if (spoon)
        {
            float k = 1f - Mathf.Exp(-20f * Time.deltaTime);
            Vector3 before = spoon.position;
            spoon.position = Vector3.Lerp(spoon.position, spoonTarget, k);
            Vector3 vel = (spoon.position - before) / Mathf.Max(1e-4f, Time.deltaTime);
            Vector3 leanAxis = Vector3.Cross(Vector3.up, vel);
            Quaternion lean = leanAxis.sqrMagnitude > 1e-8f
                ? Quaternion.AngleAxis(Mathf.Clamp(vel.magnitude * 60f, 0f, 15f), leanAxis.normalized)
                : Quaternion.identity;
            spoon.rotation = Quaternion.Slerp(spoon.rotation, lean * Quaternion.Euler(spoonRotationOffset), k);
        }

        bool moving = false;
        bool canStir = spoonTool == null || spoonTool.ReadyToUse;
        if (canStir && GameInput.Held && off.magnitude > radius * 0.2f)
        {
            float angle = Mathf.Atan2(off.z, off.x) * Mathf.Rad2Deg;
            if (hasLast)
            {
                float d = Mathf.DeltaAngle(lastAngle, angle);
                if (Mathf.Abs(d) > 0.3f && Mathf.Abs(d) < 60f)
                {
                    turned += Mathf.Abs(d);
                    moving = true;
                    if (soup) soup.Swirl(-d * 0.4f);
                }
            }
            lastAngle = angle; hasLast = true;
        }
        else hasLast = false;

        GameAudio.FadeLoop(stirLoop, moving, 1f, 5f);

        StirProgress = Mathf.Clamp01(turned / (360f * Mathf.Max(0.1f, requiredTurns)));
        if (soup) soup.SetColor(Color.Lerp(mixColor, stewColor, StirProgress));

        if (StirProgress >= 1f) StartCoroutine(Finish());
    }

    IEnumerator Finish()
    {
        finished = true;
        if (stirLoop) stirLoop.Stop();
        if (spoonTool) spoonTool.PutBack();
        yield return new WaitForSeconds(finishDelay);
        onFinished?.Invoke();
    }
}
