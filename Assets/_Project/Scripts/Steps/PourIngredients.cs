using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Pour every ingredient bowl into the soup pot. The mouse is the hand:
///   • Long press on a bowl → the hand picks it up
///   • Move it over the pot and click → it tips over and pours, then goes back empty
/// When all bowls are empty, On Finished is called.
/// </summary>
public class PourIngredients : MonoBehaviour
{
    [System.Serializable]
    public class IngredientBowl
    {
        public string name = "Ingredient";
        [Tooltip("The bowl object.")]
        public Transform bowl;
        [Tooltip("What's inside the bowl (carrot slices, minced meat...). It shrinks away while pouring.")]
        public Transform contents;
        [Tooltip("Colour this ingredient gives the soup.")]
        public Color soupColor = new Color(0.8f, 0.5f, 0.3f);
        [Tooltip("Optional: own pouring sound (empty = the general one).")]
        public AudioClip pourSound;

        [HideInInspector] public GrabbableTool tool;
        [HideInInspector] public Vector3 contentsScale;
        [HideInInspector] public bool done;
    }

    [Header("References")]
    public Camera cam;
    public SoupPot soup;
    [Tooltip("Centre of the pot (empty = the soup surface).")]
    public Transform potCenter;
    [Tooltip("How close (sideways, metres) the bowl must be to the pot's centre to pour.")]
    public float potRadius = 0.12f;
    public IngredientBowl[] bowls;

    [Header("Feel")]
    [Tooltip("How high the bowl is carried above the table (metres).")]
    public float liftHeight = 0.15f;
    [Tooltip("How far the bowl tips when pouring (degrees).")]
    public float pourAngle = 115f;
    [Tooltip("Seconds to empty one bowl.")]
    public float pourTime = 1.3f;
    [Tooltip("Optional effect (particles) shown at the bowl's edge while pouring.")]
    public GameObject pourEffect;

    [Header("Sound (optional)")]
    [Tooltip("Pouring sound (used when a bowl has no own sound).")]
    public AudioClip pourSound;
    [Tooltip("Splash when an ingredient lands in the soup.")]
    public AudioClip splashSound;

    [Header("Finish")]
    public float finishDelay = 0.6f;
    [Tooltip("Connect to CookingSteps → CompleteCurrentStep.")]
    public UnityEvent onFinished;

    bool pouring, finished;
    GameObject effect;

    Vector3 PotPos => potCenter ? potCenter.position : (soup ? soup.SurfaceCenter : transform.position);

    void Start()
    {
        if (cam == null) cam = Camera.main;
        foreach (var b in bowls)
        {
            if (!b.bowl) continue;
            b.tool = GrabbableTool.On(b.bowl);
            if (b.contents) b.contentsScale = b.contents.localScale;
        }
        if (pourEffect) { effect = Instantiate(pourEffect); effect.SetActive(false); }
    }

    void Update()
    {
        if (cam == null || finished) return;

        foreach (var b in bowls) if (b.tool) b.tool.CanGrab = !b.done && !pouring;
        if (pouring) return;

        IngredientBowl held = null;
        foreach (var b in bowls) if (b.tool && b.tool.IsHeld) held = b;
        if (held == null) return;

        // carry the bowl with the hand
        float table = held.tool.RestPosition.y;
        Vector3 mouse = GameInput.MouseOnHeight(cam, table + liftHeight);
        held.bowl.position = Vector3.Lerp(held.bowl.position, mouse, 1f - Mathf.Exp(-14f * Time.deltaTime));
        held.bowl.rotation = Quaternion.Slerp(held.bowl.rotation, held.tool.RestRotation, 1f - Mathf.Exp(-10f * Time.deltaTime));

        Vector3 toPot = PotPos - held.bowl.position; toPot.y = 0f;
        if (held.tool.ReadyToUse && GameInput.Pressed && toPot.magnitude < potRadius)
            StartCoroutine(Pour(held));
    }

    IEnumerator Pour(IngredientBowl b)
    {
        pouring = true;
        Transform t = b.bowl;
        Vector3 pos = t.position;
        Vector3 toPot = PotPos - pos; toPot.y = 0f;
        Vector3 dir = toPot.sqrMagnitude > 1e-6f ? toPot.normalized : cam.transform.right;
        Vector3 axis = Vector3.Cross(Vector3.up, dir);
        Quaternion r0 = t.rotation;
        Quaternion tipped = Quaternion.AngleAxis(pourAngle, axis) * b.tool.RestRotation;

        // tip over
        for (float k = 0; k < 1f; k += Time.deltaTime / 0.35f)
        {
            t.rotation = Quaternion.Slerp(r0, tipped, k * k * (3f - 2f * k));
            yield return null;
        }

        // pour
        GameAudio.Play(b.pourSound ? b.pourSound : pourSound);
        if (effect) { effect.SetActive(true); effect.transform.position = pos + dir * 0.05f; }
        bool splashed = false;
        for (float k = 0; k < 1f; k += Time.deltaTime / Mathf.Max(0.1f, pourTime))
        {
            float add = Time.deltaTime / Mathf.Max(0.1f, pourTime);
            if (soup) soup.AddIngredient(b.soupColor, add / Mathf.Max(1, bowls.Length));
            if (b.contents) b.contents.localScale = b.contentsScale * (1f - k);
            if (!splashed && k > 0.15f) { splashed = true; GameAudio.Play(splashSound); }
            t.position = pos + Random.insideUnitSphere * 0.0015f; // little shake
            HandCursor.PlaceAt(b.tool.GripPosition);
            yield return null;
        }
        if (effect) effect.SetActive(false);
        if (b.contents) b.contents.gameObject.SetActive(false);
        b.done = true;

        // back to its place, empty
        b.tool.PutBack();
        pouring = false;

        foreach (var x in bowls) if (x.bowl && !x.done) yield break;
        finished = true;
        yield return new WaitForSeconds(finishDelay);
        onFinished?.Invoke();
    }
}
