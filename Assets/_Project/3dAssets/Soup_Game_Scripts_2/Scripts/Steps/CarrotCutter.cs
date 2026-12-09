using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Carrot cutting, same feel as the potato peeling. The mouse is the hand:
/// long press on the knife to pick it up, move it over the carrot, click to chop.
/// The carrot is really cut where the knife comes down and the slices slide apart.
/// When every piece is small enough, On Finished is called.
/// Put it on the carrot (the object with the MeshFilter).
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class CarrotCutter : MonoBehaviour
{
    [Header("References")]
    public Camera cam;
    [Tooltip("The knife lying on the table/board. Long press to pick it up.")]
    public Transform knife;
    [Tooltip("Rotate until the blade lies across the carrot.")]
    public Vector3 knifeRotationOffset = Vector3.zero;
    [Tooltip("How high the knife floats above the carrot (relative to carrot thickness).")]
    public float knifeHover = 1.2f;

    [Header("Cutting")]
    [Tooltip("The step is done when every piece is shorter than this (fraction of the carrot length).")]
    [Range(0.05f, 0.5f)] public float maxPieceLength = 0.16f;
    [Tooltip("Thinnest slice allowed (fraction of the carrot length).")]
    [Range(0.01f, 0.1f)] public float minSliceThickness = 0.035f;
    [Tooltip("Space between the slices after cutting (fraction of the carrot length).")]
    [Range(0f, 0.1f)] public float sliceGap = 0.02f;
    [Tooltip("Optional material for the inside of the cut (a lighter orange). Empty = same as the carrot.")]
    public Material insideMaterial;

    [Header("Sound (optional)")]
    [Tooltip("Sound of each chop.")]
    public AudioClip cutSound;
    [Tooltip("Sound when the knife comes down but doesn't cut (optional).")]
    public AudioClip missSound;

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
    bool chopping;
    GrabbableTool knifeTool;

    // ------------------------------------------------------------------ setup

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (knife) knifeTool = GrabbableTool.On(knife);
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

        if (cam == null || IsDone) return;

        // the knife must be in the hand first (long press on it)
        if (knifeTool != null && !knifeTool.IsHeld) return;

        // knife follows the mouse, floating above the carrot
        Vector3 knifePoint = MouseOnKnifePlane();
        if (knife && !chopping)
        {
            float kk = 1f - Mathf.Exp(-25f * Time.deltaTime);
            knife.position = Vector3.Lerp(knife.position, knifePoint, kk);
            knife.rotation = Quaternion.Slerp(knife.rotation, KnifeRot(), kk);
        }

        // every click = one chop
        bool ready = knifeTool == null || knifeTool.ReadyToUse;
        if (ready && GameInput.Pressed && !chopping) StartCoroutine(Chop(knife ? knife.position : knifePoint));
    }

    Vector3 MouseOnKnifePlane()
    {
        Vector3 top = transform.TransformPoint(c0L) + Vector3.up * radiusWorld * (1f + knifeHover);
        Plane plane = new Plane(Vector3.up, top);
        Ray ray = cam.ScreenPointToRay(MousePos());
        return plane.Raycast(ray, out float d) ? ray.GetPoint(d) : top;
    }

    Vector3 AxisWorld => transform.TransformDirection(axisL).normalized;

    Vector3 Across
    {
        get
        {
            Vector3 a = Vector3.Cross(Vector3.up, AxisWorld);
            if (a.sqrMagnitude < 1e-4f) a = Vector3.Cross(Vector3.forward, AxisWorld);
            return a.normalized;
        }
    }

    Quaternion KnifeRot() => Quaternion.LookRotation(Across, Vector3.up) * Quaternion.Euler(knifeRotationOffset);

    // ------------------------------------------------------------------ chop

    IEnumerator Chop(Vector3 from)
    {
        chopping = true;
        Vector3 down = from - Vector3.up * radiusWorld * (2f + knifeHover);
        Quaternion rot = KnifeRot();

        // knife goes down...
        for (float t = 0; t < 1f; t += Time.deltaTime / 0.07f)
        {
            if (knife) { knife.position = Vector3.Lerp(from, down, t * t); knife.rotation = rot; }
            yield return null;
        }
        // ...cuts where it landed...
        if (!TryCutAt(from)) GameAudio.Play(missSound);
        // ...and comes back up
        for (float t = 0; t < 1f; t += Time.deltaTime / 0.12f)
        {
            if (knife) knife.position = Vector3.Lerp(down, from, t);
            yield return null;
        }
        chopping = false;
    }

    bool TryCutAt(Vector3 knifeWorld)
    {
        // where along the carrot is the knife? (in the carrot's own coordinates)
        Vector3 local = transform.InverseTransformPoint(knifeWorld);
        float v = Vector3.Dot(local - c0L, axisL);

        // is the knife actually over the carrot (not beside it)?
        Vector3 onAxis = transform.TransformPoint(c0L + axisL * v);
        Vector3 flat = Vector3.ProjectOnPlane(knifeWorld - onAxis, Vector3.up);
        if (flat.magnitude > radiusWorld * 2.5f) return false;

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
        yield return new WaitForSeconds(finishDelay);
        if (knifeTool) knifeTool.PutBack();
        onFinished?.Invoke();
    }

    // ------------------------------------------------------------------ input

    static Vector2 MousePos() => GameInput.MousePos;
    static bool LeftHeld() => GameInput.Held;
}
