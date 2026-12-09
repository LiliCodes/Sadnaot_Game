using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The soup inside the pot. Put it on the soup SURFACE object (a flat disc inside the pot),
/// placed where the soup is when the pot is FULL.
/// It rises as ingredients are poured in, changes colour, bubbles while cooking and swirls when stirred.
/// Used by PourIngredients, SauceAndStir and ServeSoup.
/// </summary>
public class SoupPot : MonoBehaviour
{
    [Header("Level")]
    [Tooltip("How far below its placed position the soup is when the pot is almost empty (metres).")]
    public float emptyDepth = 0.1f;
    [Tooltip("Size of the soup disc at the bottom compared to the top (pots are often narrower at the bottom).")]
    [Range(0.3f, 1f)] public float bottomScale = 0.85f;
    [Range(0f, 1f)] public float startLevel = 0f;
    [Tooltip("How quickly the level and colour change.")]
    public float changeSpeed = 2.5f;

    [Header("Colour")]
    public Color startColor = new Color(0.85f, 0.6f, 0.35f);

    [Header("Cooking")]
    [Tooltip("Optional: steam effect object, switched on while cooking.")]
    public GameObject steam;
    [Tooltip("Bubbles per second while cooking.")]
    public float bubbleRate = 6f;
    public float bubbleSize = 0.012f;
    [Tooltip("Looping bubbling sound while cooking.")]
    public AudioClip bubblingLoopSound;
    [Range(0f, 1f)] public float bubblingVolume = 0.6f;

    public float Level { get; private set; }
    public Color CurrentColor => shownColor;
    public bool IsCooking { get; private set; }
    /// <summary>Radius of the soup surface in world units.</summary>
    public float Radius => (rend ? Mathf.Max(rend.bounds.extents.x, rend.bounds.extents.z) : 0.1f);
    public Vector3 SurfaceCenter => transform.position;

    Renderer rend;
    Material mat, bubbleMat;
    Vector3 fullPos, fullScale;
    float shownLevel;
    Color targetColor, shownColor;
    float bubbleTimer;
    AudioSource bubbling;
    bool hasColor;

    class Bubble { public Transform t; public float age, life, size; }
    readonly List<Bubble> bubbles = new List<Bubble>();

    void Awake()
    {
        rend = GetComponentInChildren<Renderer>();
        if (rend) mat = rend.material;
        fullPos = transform.position;
        fullScale = transform.localScale;
        Level = shownLevel = startLevel;
        targetColor = shownColor = startColor;
        hasColor = startLevel > 0f;
        if (steam) steam.SetActive(false);
        Apply();
    }

    // ------------------------------------------------------------------ API

    /// <summary>Pour something in: raises the level and blends its colour in.</summary>
    public void AddIngredient(Color color, float amount)
    {
        if (amount <= 0f) return;
        float before = Level;
        Level = Mathf.Clamp01(Level + amount);
        if (!hasColor) { targetColor = shownColor = color; hasColor = true; }
        else targetColor = Color.Lerp(targetColor, color, amount / Mathf.Max(0.0001f, Level));
        if (before <= 0f) shownColor = targetColor;
    }

    /// <summary>Take some soup out (ladle).</summary>
    public void Remove(float amount) { Level = Mathf.Clamp01(Level - amount); }

    /// <summary>Mix a colour in (sauce).</summary>
    public void Tint(Color color, float strength) { targetColor = Color.Lerp(targetColor, color, Mathf.Clamp01(strength)); }

    /// <summary>Set the colour the soup should turn into.</summary>
    public void SetColor(Color color) { targetColor = color; }

    /// <summary>Turn the swirl when stirring (degrees).</summary>
    public void Swirl(float degrees) { transform.Rotate(Vector3.up, degrees, Space.World); }

    public void SetCooking(bool on)
    {
        IsCooking = on;
        if (steam) steam.SetActive(on);
        if (on && bubbling == null && bubblingLoopSound) bubbling = GameAudio.MakeLoop(gameObject, bubblingLoopSound);
    }

    // ------------------------------------------------------------------ update

    void Update()
    {
        float k = 1f - Mathf.Exp(-changeSpeed * Time.deltaTime);
        shownLevel = Mathf.Lerp(shownLevel, Level, k);
        shownColor = Color.Lerp(shownColor, targetColor, k);
        Apply();

        GameAudio.FadeLoop(bubbling, IsCooking && enabled, bubblingVolume, 1.5f);

        if (IsCooking && shownLevel > 0.02f)
        {
            bubbleTimer += Time.deltaTime * bubbleRate;
            while (bubbleTimer >= 1f) { bubbleTimer -= 1f; SpawnBubble(); }
        }
        UpdateBubbles();
    }

    void Apply()
    {
        bool visible = shownLevel > 0.005f;
        if (rend) rend.enabled = visible;
        float bob = IsCooking ? Mathf.Sin(Time.time * 7f) * 0.0015f : 0f;
        transform.position = fullPos - Vector3.up * (emptyDepth * (1f - shownLevel)) + Vector3.up * bob;
        transform.localScale = fullScale * Mathf.Lerp(bottomScale, 1f, shownLevel);
        if (mat) mat.color = shownColor;
    }

    void SpawnBubble()
    {
        if (mat == null) return;
        if (bubbleMat == null) bubbleMat = new Material(mat);
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(go.GetComponent<Collider>());
        go.name = "Bubble";
        go.GetComponent<Renderer>().sharedMaterial = bubbleMat;
        go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Vector2 r = Random.insideUnitCircle * Radius * 0.85f;
        go.transform.position = transform.position + new Vector3(r.x, 0f, r.y);
        go.transform.localScale = Vector3.zero;
        bubbles.Add(new Bubble { t = go.transform, life = Random.Range(0.4f, 0.9f), size = bubbleSize * Random.Range(0.5f, 1.3f) });
    }

    void UpdateBubbles()
    {
        if (bubbleMat) bubbleMat.color = Color.Lerp(shownColor, Color.white, 0.25f);
        for (int i = bubbles.Count - 1; i >= 0; i--)
        {
            var b = bubbles[i];
            b.age += Time.deltaTime;
            float t = b.age / b.life;
            if (t >= 1f || b.t == null) { if (b.t) Destroy(b.t.gameObject); bubbles.RemoveAt(i); continue; }
            float s = b.size * Mathf.Sin(t * Mathf.PI) * (t < 0.85f ? 1f : 1.4f);
            b.t.localScale = new Vector3(s, s * 0.6f, s);
            Vector3 p = b.t.position; p.y = transform.position.y; b.t.position = p;
        }
    }

    void OnDisable()
    {
        foreach (var b in bubbles) if (b.t) Destroy(b.t.gameObject);
        bubbles.Clear();
    }
}
