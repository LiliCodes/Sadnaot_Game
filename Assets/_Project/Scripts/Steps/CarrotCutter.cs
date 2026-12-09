using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Carrot cutting. The player picks up the knife with the hand (HandActions / Pickable),
/// and every click over the carrot chops it (CuttingKnife calls CutAt).
/// The carrot is really cut where the knife comes down and the slices slide apart.
/// When every piece is small enough, On Finished is called.
/// Put it on the carrot (the object with the MeshFilter).
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class CarrotCutter : MonoBehaviour
{
    /// <summary>Carrots that can be cut right now (their station is on).</summary>
    public static readonly List<CarrotCutter> Active = new List<CarrotCutter>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Active.Clear();

    [Header("Cutting")]
    [Tooltip("The step is done when every piece is shorter than this (fraction of the carrot length).")]
    [Range(0.05f, 0.5f)] public float maxPieceLength = 0.16f;
    [Tooltip("Thinnest slice allowed (fraction of the carrot length).")]
    [Range(0.01f, 0.1f)] public float minSliceThickness = 0.035f;
    [Tooltip("Space between the slices after cutting (fraction of the carrot length).")]
    [Range(0f, 0.1f)] public float sliceGap = 0.02f;
    [Tooltip("How far beside the carrot the knife still counts as 'over it' (in carrot radiuses).")]
    public float reach = 2.5f;
    [Tooltip("Optional material for the inside of the cut (a lighter orange). Empty = same as the carrot.")]
    public Material insideMaterial;

    [Header("Sound (optional)")]
    [Tooltip("Sound of each chop.")]
    public AudioClip cutSound;
    [Tooltip("Sound when the knife comes down but doesn't cut (optional).")]
    public AudioClip missSound;
    [Tooltip("Sound when the whole carrot is cut (the task is done).")]
    public AudioClip finishSound;

    [Header("Finish")]
    public float finishDelay = 0.8f;
    [Tooltip("Called once when the carrot is all cut. Connect to CookingSteps → CompleteCurrentStep.")]
    public UnityEvent onFinished;

    public bool IsDone { get; private set; }

    class Piece
    {
        public GameObject go;
        public Mesh mesh;
        public float sMin, sMax;
        public float offset, targetOffset;
    }

    readonly List<Piece> pieces = new List<Piece>();
    Vector3 axisL, c0L;
    int capSubmesh = -1;
    float length, radiusWorld;
    Material[] materials;
    bool ready;

    // ------------------------------------------------------------------ setup

    void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }
    void OnDisable() { Active.Remove(this); }

    void Start()
    {
        var mf = GetComponent<MeshFilter>();
        var mr = GetComponent<MeshRenderer>();
        Mesh src = mf.sharedMesh;
        if (src == null) { enabled = false; return; }
        if (!src.isReadable)
        {
            Debug.LogError($"[CarrotCutter] Can't read the mesh of '{name}'. Select the carrot FBX → Model tab → turn ON 'Read/Write' and press Apply.", this);
            enabled = false;
            return;
        }

        // axis = longest side of the carrot
        Bounds b = src.bounds;
        Vector3 e = b.size;
        axisL = e.x >= e.y && e.x >= e.z ? Vector3.right : (e.y >= e.z ? Vector3.up : Vector3.forward);
        length = Vector3.Dot(e, axisL);
        c0L = b.center - axisL * Vector3.Dot(b.center, axisL);
        Vector3 perp = Vector3.Scale(e, Vector3.one - axisL);
        radiusWorld = transform.TransformVector(perp * 0.5f).magnitude / Mathf.Sqrt(2f);

        var mats = new List<Material>(mr.sharedMaterials);
        while (mats.Count < src.subMeshCount) mats.Add(mats.Count > 0 ? mats[0] : null);
        if (insideMaterial) mats.Add(insideMaterial);
        materials = mats.ToArray();

        Mesh copy = Instantiate(src);
        if (insideMaterial)
        {
            capSubmesh = src.subMeshCount;
            copy.subMeshCount = src.subMeshCount + 1;
            copy.SetTriangles(new int[0], capSubmesh);
        }
        pieces.Add(MakePiece(copy, Vector3.Dot(b.min, axisL), Vector3.Dot(b.max, axisL), 0f));
        mr.enabled = false;
        ready = true;
    }

    Piece MakePiece(Mesh mesh, float sMin, float sMax, float offset)
    {
        var go = new GameObject("Carrot Piece");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = axisL * offset;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = materials;
        return new Piece { go = go, mesh = mesh, sMin = sMin, sMax = sMax, offset = offset, targetOffset = offset };
    }

    // ------------------------------------------------------------------ update

    void Update()
    {
        // slices slide apart smoothly
        float k = 1f - Mathf.Exp(-10f * Time.deltaTime);
        foreach (var p in pieces)
        {
            p.offset = Mathf.Lerp(p.offset, p.targetOffset, k);
            p.go.transform.localPosition = axisL * p.offset;
        }
    }

    // ------------------------------------------------------------------ used by CuttingKnife

    /// <summary>
    /// Does the knife blade (a line from bladeA to bladeB, projected from the camera onto the carrot's plane)
    /// cross the carrot? 'cutPoint' is where it crosses; 'distance' is how far the blade is from the carrot.
    /// </summary>
    public bool FindCut(Vector3 bladeA, Vector3 bladeB, out Vector3 cutPoint, out float distance)
    {
        cutPoint = default; distance = float.MaxValue;
        if (!ready || IsDone || pieces.Count == 0) return false;

        float min = pieces[0].sMin + pieces[0].offset, max = pieces[pieces.Count - 1].sMax + pieces[pieces.Count - 1].offset;
        Vector3 c0 = transform.TransformPoint(c0L + axisL * min), c1 = transform.TransformPoint(c0L + axisL * max);

        // Project the floating knife blade through the camera onto the carrot's horizontal plane
        // so perspective angle between the camera, hand height, and table matches what the player sees.
        float carrotY = (c0.y + c1.y) * 0.5f;
        Camera cam = Camera.main;
        Vector3 projA = ProjectToPlane(cam, bladeA, carrotY);
        Vector3 projB = ProjectToPlane(cam, bladeB, carrotY);

        // closest points between the projected blade and the carrot axis on the table (XZ)
        ClosestOnSegments(Flat(projA), Flat(projB), Flat(c0), Flat(c1), out float tBlade, out float tCarrot);
        Vector2 pb = Vector2.Lerp(Flat(projA), Flat(projB), tBlade), pc = Vector2.Lerp(Flat(c0), Flat(c1), tCarrot);
        distance = Vector2.Distance(pb, pc);
        cutPoint = Vector3.Lerp(c0, c1, tCarrot);
        return distance <= radiusWorld * reach;
    }

    static Vector3 ProjectToPlane(Camera cam, Vector3 worldPt, float planeY)
    {
        if (cam == null) return worldPt;
        Vector3 sp = cam.WorldToScreenPoint(worldPt);
        if (sp.z <= 0f) return worldPt;
        Ray ray = cam.ScreenPointToRay(sp);
        Plane plane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));
        return plane.Raycast(ray, out float enter) ? ray.GetPoint(enter) : worldPt;
    }

    public float Radius => radiusWorld;

    static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);

    static void ClosestOnSegments(Vector2 p1, Vector2 q1, Vector2 p2, Vector2 q2, out float s, out float t)
    {
        Vector2 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector2.Dot(d1, d1), e = Vector2.Dot(d2, d2), f = Vector2.Dot(d2, r);
        if (a < 1e-8f && e < 1e-8f) { s = t = 0f; return; }
        if (a < 1e-8f) { s = 0f; t = Mathf.Clamp01(f / e); return; }
        float c = Vector2.Dot(d1, r);
        if (e < 1e-8f) { t = 0f; s = Mathf.Clamp01(-c / a); return; }
        float b = Vector2.Dot(d1, d2), denom = a * e - b * b;
        s = denom > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
        t = (b * s + f) / e;
        if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
        else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
    }

    /// <summary>The knife came down here: cut the carrot if possible (plays the miss sound if not).</summary>
    public bool CutAt(Vector3 worldPoint)
    {
        bool cut = ready && !IsDone && TryCutAt(worldPoint);
        if (!cut) GameAudio.Play(missSound);
        return cut;
    }

    // (the knife's cut point is already on the carrot axis, so CutAt's side check always passes)
    float AlongAxis(Vector3 worldPoint) => Vector3.Dot(transform.InverseTransformPoint(worldPoint) - c0L, axisL);

    float SideDistance(Vector3 worldPoint, float v)
    {
        Vector3 onAxis = transform.TransformPoint(c0L + axisL * v);
        return Vector3.ProjectOnPlane(worldPoint - onAxis, Vector3.up).magnitude;
    }

    // ------------------------------------------------------------------ cut

    bool TryCutAt(Vector3 knifeWorld)
    {
        // where along the carrot is the knife? (in the carrot's own coordinates)
        float v = AlongAxis(knifeWorld);
        if (SideDistance(knifeWorld, v) > radiusWorld * reach) return false; // beside the carrot

        Piece piece = null; float s = 0f;
        foreach (var p in pieces)
            if (v >= p.sMin + p.offset && v <= p.sMax + p.offset) { piece = p; s = v - p.offset; break; }
        if (piece == null) return false; // knife came down in a gap

        float minT = minSliceThickness * length;
        if (s - piece.sMin < minT || piece.sMax - s < minT) return false; // too thin

        if (!MeshSlicer.Slice(piece.mesh, c0L + axisL * s, axisL, capSubmesh, out Mesh posMesh, out Mesh negMesh))
            return false;

        int idx = pieces.IndexOf(piece);
        var low = MakePiece(negMesh, piece.sMin, s, piece.offset);
        var high = MakePiece(posMesh, s, piece.sMax, piece.offset);
        low.targetOffset = high.targetOffset = piece.targetOffset;
        pieces[idx] = low;
        pieces.Insert(idx + 1, high);
        Destroy(piece.go);
        Destroy(piece.mesh);

        float gap = sliceGap * length;
        for (int i = idx + 1; i < pieces.Count; i++) pieces[i].targetOffset += gap;

        GameAudio.Play(cutSound);

        // done when every piece is small
        float maxLen = maxPieceLength * length;
        bool allSmall = true;
        foreach (var p in pieces) if (p.sMax - p.sMin > maxLen) allSmall = false;
        if (allSmall) StartCoroutine(FinishLater());
        return true;
    }

    IEnumerator FinishLater()
    {
        IsDone = true;
        yield return new WaitForSeconds(0.25f); // let the last chop sound finish first
        GameAudio.Play(finishSound);
        yield return new WaitForSeconds(finishDelay);
        onFinished?.Invoke();
    }
}
