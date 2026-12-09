using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Opening cutscene for the "aged alchemical book" model:
/// the camera flies to the closed book, the book opens in the middle,
/// the camera settles over the recipe, and a click starts the game.
///
/// Put this on the root of the book model (the object that holds
/// "Book", "Pages", "Book.001", "OpenPages" and "Page").
/// The closed cover and the open cover share the same mesh layout, so the
/// script morphs one into the other: the front cover (and the front half
/// of the pages) swings around the spine.
/// </summary>
public class BookCutscene : MonoBehaviour
{
    [Header("Book parts (found automatically by name)")]
    public MeshFilter openCover;    // "Book.001"
    public MeshFilter openPages;    // "OpenPages"
    public MeshFilter closedCover;  // "Book"
    public GameObject closedPages;  // "Pages"  (hidden)
    public GameObject loosePage;    // "Page"   (hidden)

    [Header("Camera")]
    public Camera cam;
    [Tooltip("Optional: where the camera starts. Empty = automatic.")]
    public Transform cameraStart;
    [Tooltip("Optional: where the camera ends, looking at the recipe. Empty = automatic.")]
    public Transform cameraEnd;

    [Header("Timing (seconds)")]
    public float approachTime = 2.5f;
    public float openTime = 2.6f;
    public float settleTime = 1.6f;

    [Header("Sound (optional)")]
    [Tooltip("Played when the book starts to open.")]
    public AudioClip openSound;
    [Tooltip("Played when the player clicks to start cooking.")]
    public AudioClip startSound;

    [Header("Start")]
    public bool playOnStart = true;
    [Tooltip("Text shown when the recipe is visible. Hebrew is reversed automatically for the on-screen label.")]
    public string startPrompt = "\u05DC\u05D7\u05E6\u05D5 \u05DB\u05D3\u05D9 \u05DC\u05D4\u05EA\u05D7\u05D9\u05DC"; // "click to start" in Hebrew
    public bool showPrompt = false;
    [Tooltip("Hidden while the book plays, shown again when the game starts (e.g. the hand). " +
             "Empty = the hand (the object with HandMovement) is found automatically.")]
    public GameObject[] hideDuringCutscene;
    [Tooltip("After the click, the camera glides back to where it is in the scene (the game's view).")]
    public bool returnCameraWhenDone = true;
    public float returnTime = 1.2f;
    [Tooltip("Hide the book after the game starts.")]
    public bool hideBookWhenDone = false;
    [Tooltip("Called when the player clicks to start. Connect to CookingSteps -> StartCooking.")]
    public UnityEvent onFinished;

    [Header("If the book opens to the wrong side")]
    public bool flipOpeningSide = false;
    [Tooltip("How thick each half of the pages is when the book is closed (fraction of the closed book thickness).")]
    [Range(0.2f, 0.5f)] public float closedPageThickness = 0.42f;

    // ---- state
    public bool IsPlaying { get; private set; }
    public bool WaitingForClick { get; private set; }

    Mesh coverMesh, pagesMesh;
    bool morphOk;

    // frame in the open cover's local space
    Vector3 C, W, U, S;   // centre, width axis, up axis, spine axis
    Vector2 H;            // hinge in (w,u)
    float alpha;          // closed->open rotation of the front cover (radians)

    // cover morph data
    float[] cR0, cR1, cTh1, cDTh, cS0, cS1;
    Vector3[] cN1; Vector4[] cT1; Vector3[] cOut, cNOut; Vector4[] cTOut;

    // pages data (in cover-local space)
    Vector3[] pOpen, pNrm; float[] pSquashU, pWClosed; bool[] pFront;
    Vector3[] pOut, pNOut;
    Matrix4x4 pagesToCover, coverToPages;

    // camera poses
    Vector3 camStartPos, camMidPos, camEndPos;
    Quaternion camStartRot, camMidRot, camEndRot;
    // for orthographic cameras the zoom is the camera size
    float orthoStart, orthoMid, orthoEnd, orthoOriginal;
    Vector3 camOriginalPos; Quaternion camOriginalRot;

    float time;
    bool openSoundPlayed;

    // ------------------------------------------------------------------ setup

    void Awake()
    {
        if (!openCover) openCover = FindPart("Book.001")?.GetComponent<MeshFilter>();
        if (!openPages) openPages = FindPart("OpenPages")?.GetComponent<MeshFilter>();
        if (!closedCover) closedCover = FindPart("Book")?.GetComponent<MeshFilter>();
        if (!closedPages) closedPages = FindPart("Pages")?.gameObject;
        if (!loosePage) loosePage = FindPart("Page")?.gameObject;
        if (cam == null) cam = Camera.main;

        if (!openCover || !openPages)
        {
            Debug.LogError("[BookCutscene] Couldn't find 'Book.001' and 'OpenPages' under this object. Drag them into the fields.", this);
            enabled = false;
            return;
        }

        coverMesh = openCover.mesh;
        pagesMesh = openPages.mesh;
        coverMesh.MarkDynamic();
        pagesMesh.MarkDynamic();

        morphOk = BuildMorph();

        if (closedCover) closedCover.gameObject.SetActive(false);
        if (closedPages) closedPages.SetActive(false);
        if (loosePage) loosePage.SetActive(false);

        BuildCameraPoses();
    }

    Transform FindPart(string n)
    {
        // the FBX root itself is also called "Book", so skip it and only take objects with a mesh
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t != transform && t.name == n && t.GetComponent<MeshFilter>()) return t;
        return null;
    }

    bool BuildMorph()
    {
        Vector3[] O = coverMesh.vertices;
        Bounds b = coverMesh.bounds;
        C = b.center;

        // axes: widest = width, thinnest = up, the other = spine
        Vector3 e = b.size;
        Vector3[] ax = { Vector3.right, Vector3.up, Vector3.forward };
        float[] ex = { e.x, e.y, e.z };
        int iw = 0, iu = 0;
        for (int i = 1; i < 3; i++) { if (ex[i] > ex[iw]) iw = i; if (ex[i] < ex[iu]) iu = i; }
        int isp = 3 - iw - iu;
        W = ax[iw]; U = ax[iu]; S = ax[isp];

        pagesToCover = openCover.transform.worldToLocalMatrix * openPages.transform.localToWorldMatrix;
        coverToPages = pagesToCover.inverse;

        // up points towards the pages
        Vector3 pc = pagesToCover.MultiplyPoint3x4(pagesMesh.bounds.center);
        if (Vector3.Dot(pc - C, U) < 0f) U = -U;
        S = Vector3.Cross(W, U).normalized; // keep a consistent right-handed-ish frame
        float halfW = ex[iw] * 0.5f;

        // front side = the half with the title (higher V in this texture)
        float frontSign = 1f;
        Vector2[] uv = coverMesh.uv;
        if (uv != null && uv.Length == O.Length)
        {
            double sum = 0; int n = 0;
            for (int i = 0; i < O.Length; i++)
                if (uv[i].y > 0.38f) { sum += Vector3.Dot(O[i] - C, W); n++; }
            if (n > 0 && sum < 0) frontSign = -1f;
        }
        if (flipOpeningSide) frontSign = -frontSign;

        PreparePages(frontSign);

        if (!closedCover)
        {
            Debug.LogWarning("[BookCutscene] No closed cover ('Book') found - the book will just appear open.", this);
            return false;
        }
        Mesh cm = closedCover.sharedMesh;
        if (cm == null || cm.vertexCount != O.Length)
        {
            Debug.LogWarning("[BookCutscene] Closed and open covers don't have the same vertices. " +
                             "Select the FBX -> Model tab -> turn OFF 'Weld Vertices' and press Apply.", this);
            return false;
        }

        // closed cover vertices in the open cover's space
        Matrix4x4 closedToCover = openCover.transform.worldToLocalMatrix * closedCover.transform.localToWorldMatrix;
        Vector3[] raw = cm.vertices;
        Vector3[] Cl = new Vector3[raw.Length];
        for (int i = 0; i < raw.Length; i++) Cl[i] = closedToCover.MultiplyPoint3x4(raw[i]);

        // 1) align the closed book so its BACK cover sits exactly on the open back cover
        int a = -1, bi = -1, ci = -1;
        float best = float.MinValue, bestS = float.MinValue, worstS = float.MaxValue;
        for (int i = 0; i < O.Length; i++)
        {
            float w = Vector3.Dot(O[i] - C, W) * frontSign;
            if (w > -0.5f * halfW) continue; // back half only
            float s = Vector3.Dot(O[i] - C, S);
            if (-w > best) { best = -w; a = i; }
            if (s > bestS) { bestS = s; bi = i; }
            if (s < worstS) { worstS = s; ci = i; }
        }
        if (a < 0 || bi < 0 || ci < 0) { Debug.LogWarning("[BookCutscene] Couldn't find the back cover - the book won't animate. Try ticking Flip Opening Side.", this); return false; }
        if (!RigidFrom3(Cl[a], Cl[bi], Cl[ci], O[a], O[bi], O[ci], out Quaternion R, out Vector3 t)) { Debug.LogWarning("[BookCutscene] Couldn't line up the closed book with the open one - the book won't animate.", this); return false; }
        Vector3[] Cp = new Vector3[O.Length];
        for (int i = 0; i < O.Length; i++) Cp[i] = R * Cl[i] + t;

        // check the alignment
        double err = 0; int cnt = 0;
        for (int i = 0; i < O.Length; i++)
            if (Vector3.Dot(O[i] - C, W) * frontSign < -0.5f * halfW) { err += (Cp[i] - O[i]).magnitude; cnt++; }
        err /= Mathf.Max(1, cnt);
        if (err > 0.02f * ex[iw])
        {
            Debug.LogWarning($"[BookCutscene] Couldn't line up the closed and open book (error {err:F4}). " +
                             "Select the FBX -> Model tab -> turn OFF 'Weld Vertices' and press Apply.", this);
            return false;
        }

        // 2) find the hinge: the front cover is the same shape rotated around the spine
        int f1 = -1, f2 = -1; float fmax = float.MinValue, fmin = float.MaxValue;
        Vector2 oBar = Vector2.zero, cBar = Vector2.zero; int fn = 0;
        for (int i = 0; i < O.Length; i++)
        {
            float w = Vector3.Dot(O[i] - C, W) * frontSign;
            if (w < 0.5f * halfW) continue;
            if (w > fmax) { fmax = w; f1 = i; }
            if (w < fmin) { fmin = w; f2 = i; }
            oBar += P2(O[i]); cBar += P2(Cp[i]); fn++;
        }
        if (fn == 0) { Debug.LogWarning("[BookCutscene] Couldn't find the front cover - the book won't animate. Try ticking Flip Opening Side.", this); return false; }
        oBar /= fn; cBar /= fn;
        Vector2 dO = P2(O[f1]) - P2(O[f2]), dC = P2(Cp[f1]) - P2(Cp[f2]);
        float a0 = WrapPi(Mathf.Atan2(dC.y, dC.x) - Mathf.Atan2(dO.y, dO.x));

        float cs = Mathf.Cos(a0), sn = Mathf.Sin(a0);
        Vector2 rhs = cBar - Rot(oBar, cs, sn);
        float det = (1 - cs) * (1 - cs) + sn * sn;
        if (det < 1e-6f) { Debug.LogWarning("[BookCutscene] Couldn't find the spine hinge - the book won't animate.", this); return false; }
        H = new Vector2(((1 - cs) * rhs.x - sn * rhs.y) / det, (sn * rhs.x + (1 - cs) * rhs.y) / det);

        // the cover must swing OVER the book, not through it
        float alt = a0 - Mathf.Sign(a0) * 2f * Mathf.PI;
        float midA = (H + Rot(oBar - H, Mathf.Cos(a0 * 0.5f), Mathf.Sin(a0 * 0.5f))).y;
        float midB = (H + Rot(oBar - H, Mathf.Cos(alt * 0.5f), Mathf.Sin(alt * 0.5f))).y;
        alpha = midA >= midB ? a0 : alt;

        // 3) per-vertex polar data around the hinge
        int N = O.Length;
        cR0 = new float[N]; cR1 = new float[N]; cTh1 = new float[N]; cDTh = new float[N];
        cS0 = new float[N]; cS1 = new float[N];
        if (coverMesh.normals == null || coverMesh.normals.Length != N) coverMesh.RecalculateNormals();
        cN1 = coverMesh.normals; cT1 = coverMesh.tangents;
        cOut = new Vector3[N]; cNOut = new Vector3[N];
        cTOut = (cT1 != null && cT1.Length == N) ? new Vector4[N] : null;
        for (int i = 0; i < N; i++)
        {
            Vector2 o = P2(O[i]) - H, c = P2(Cp[i]) - H;
            cR1[i] = o.magnitude; cR0[i] = c.magnitude;
            cTh1[i] = Mathf.Atan2(o.y, o.x);
            float d = Mathf.Atan2(c.y, c.x) - cTh1[i];
            cDTh[i] = alpha * 0.5f + WrapPi(d - alpha * 0.5f);
            cS1[i] = Vector3.Dot(O[i] - C, S);
            cS0[i] = Vector3.Dot(Cp[i] - C, S);
        }

        // pages: closed thickness from the closed cover
        float minU = float.MaxValue, maxU = float.MinValue;
        for (int i = 0; i < N; i++) { float u = Vector3.Dot(Cp[i] - C, U); minU = Mathf.Min(minU, u); maxU = Mathf.Max(maxU, u); }
        SquashPages((maxU - minU) * closedPageThickness);
        return true;
    }

    void PreparePages(float frontSign)
    {
        Vector3[] v = pagesMesh.vertices;
        Vector3[] n = pagesMesh.normals;
        int N = v.Length;
        pOpen = new Vector3[N]; pNrm = new Vector3[N]; pFront = new bool[N]; pSquashU = new float[N];
        pOut = new Vector3[N]; pNOut = new Vector3[N];
        for (int i = 0; i < N; i++)
        {
            pOpen[i] = pagesToCover.MultiplyPoint3x4(v[i]);
            pNrm[i] = (n != null && n.Length == N) ? pagesToCover.MultiplyVector(n[i]).normalized : U;
            pFront[i] = Vector3.Dot(pOpen[i] - C, W) * frontSign > 0f;
            pSquashU[i] = Vector3.Dot(pOpen[i] - C, U);
        }
    }

    // Closed-book shape of the pages: each half becomes an even block that sits on its
    // own cover (the dip at the spine is flattened) and keeps a little away from the spine.
    void SquashPages(float thickness)
    {
        const int bins = 96;
        int N = pOpen.Length;
        float[] w = new float[N], u = new float[N];
        float wMin = float.MaxValue, wMax = float.MinValue, hp = 0f;
        for (int i = 0; i < N; i++)
        {
            Vector3 d = pOpen[i] - C;
            w[i] = Vector3.Dot(d, W); u[i] = Vector3.Dot(d, U);
            wMin = Mathf.Min(wMin, w[i]); wMax = Mathf.Max(wMax, w[i]); hp = Mathf.Max(hp, Mathf.Abs(w[i]));
        }
        float[] lo = new float[bins], hi = new float[bins];
        for (int k = 0; k < bins; k++) { lo[k] = float.MaxValue; hi[k] = float.MinValue; }
        int[] bin = new int[N];
        for (int i = 0; i < N; i++)
        {
            int k = Mathf.Clamp((int)((w[i] - wMin) / Mathf.Max(1e-6f, wMax - wMin) * bins), 0, bins - 1);
            bin[i] = k;
            lo[k] = Mathf.Min(lo[k], u[i]); hi[k] = Mathf.Max(hi[k], u[i]);
        }

        // straight base line per side, fitted away from the spine
        float[] baseA = new float[2], baseB = new float[2];
        for (int side = 0; side < 2; side++)
        {
            float sd = side == 0 ? 1f : -1f;
            double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
            for (int k = 0; k < bins; k++)
            {
                if (lo[k] == float.MaxValue) continue;
                float cw = wMin + (k + 0.5f) * (wMax - wMin) / bins;
                if (Mathf.Sign(cw) != sd || Mathf.Abs(cw) < 0.3f * hp) continue;
                n++; sx += cw; sy += lo[k]; sxx += cw * cw; sxy += cw * lo[k];
            }
            double den = n * sxx - sx * sx;
            if (n < 2 || System.Math.Abs(den) < 1e-12) { baseA[side] = 0f; baseB[side] = 0f; continue; }
            baseB[side] = (float)((n * sxy - sx * sy) / den);
            baseA[side] = (float)((sy - baseB[side] * sx) / n);
        }

        float gap = 0.15f * hp;
        pWClosed = new float[N];
        for (int i = 0; i < N; i++)
        {
            int k = bin[i];
            int side = w[i] >= 0f ? 0 : 1;
            float frac = Mathf.Clamp01((u[i] - lo[k]) / Mathf.Max(1e-6f, hi[k] - lo[k]));
            pSquashU[i] = baseA[side] + baseB[side] * w[i] + frac * thickness;
            pWClosed[i] = Mathf.Sign(w[i]) * (gap + Mathf.Abs(w[i]) * (1f - gap / Mathf.Max(1e-6f, hp)));
        }
    }

    // ------------------------------------------------------------------ pose

    /// <summary>0 = closed, 1 = open.</summary>
    public void SetOpen(float t)
    {
        if (!morphOk) return;

        // cover
        for (int i = 0; i < cOut.Length; i++)
        {
            float ang = cDTh[i] * (1f - t);
            float th = cTh1[i] + ang;
            float r = Mathf.Lerp(cR0[i], cR1[i], t);
            float s = Mathf.LerpUnclamped(cS0[i], cS1[i], t);
            cOut[i] = C + W * (H.x + r * Mathf.Cos(th)) + U * (H.y + r * Mathf.Sin(th)) + S * s;
            float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
            cNOut[i] = RotAroundS(cN1[i], cs, sn);
            if (cTOut != null)
            {
                Vector3 tv = RotAroundS(cT1[i], cs, sn);
                cTOut[i] = new Vector4(tv.x, tv.y, tv.z, cT1[i].w);
            }
        }
        coverMesh.vertices = cOut;
        coverMesh.normals = cNOut;
        if (cTOut != null) coverMesh.tangents = cTOut;
        coverMesh.RecalculateBounds();

        // pages
        float relax = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.25f));
        float fa = alpha * (1f - t), fcs = Mathf.Cos(fa), fsn = Mathf.Sin(fa);
        for (int i = 0; i < pOpen.Length; i++)
        {
            Vector3 d = pOpen[i] - C;
            float s = Vector3.Dot(d, S);
            float w = Mathf.Lerp(pWClosed[i], Vector3.Dot(d, W), relax);
            float u = Mathf.Lerp(pSquashU[i], Vector3.Dot(d, U), relax);
            Vector3 n = pNrm[i];
            if (pFront[i])
            {
                Vector2 p = Rot(new Vector2(w, u) - H, fcs, fsn) + H;
                w = p.x; u = p.y;
                n = RotAroundS(n, fcs, fsn);
            }
            pOut[i] = coverToPages.MultiplyPoint3x4(C + W * w + U * u + S * s);
            pNOut[i] = coverToPages.MultiplyVector(n).normalized;
        }
        pagesMesh.vertices = pOut;
        pagesMesh.normals = pNOut;
        pagesMesh.RecalculateBounds();
    }

    Vector3 RotAroundS(Vector3 v, float cs, float sn)
    {
        float w = Vector3.Dot(v, W), u = Vector3.Dot(v, U), s = Vector3.Dot(v, S);
        return W * (w * cs - u * sn) + U * (w * sn + u * cs) + S * s;
    }

    Vector2 P2(Vector3 p) { Vector3 d = p - C; return new Vector2(Vector3.Dot(d, W), Vector3.Dot(d, U)); }
    static Vector2 Rot(Vector2 v, float cs, float sn) => new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs);
    static float WrapPi(float a) { a = Mathf.Repeat(a + Mathf.PI, 2f * Mathf.PI) - Mathf.PI; return a; }

    static bool RigidFrom3(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 q0, Vector3 q1, Vector3 q2, out Quaternion R, out Vector3 t)
    {
        R = Quaternion.identity; t = Vector3.zero;
        Vector3 pf = p1 - p0, qf = q1 - q0;
        Vector3 pu = Vector3.ProjectOnPlane(p2 - p0, pf.normalized), qu = Vector3.ProjectOnPlane(q2 - q0, qf.normalized);
        if (pf.sqrMagnitude < 1e-12f || pu.sqrMagnitude < 1e-12f || qf.sqrMagnitude < 1e-12f || qu.sqrMagnitude < 1e-12f) return false;
        Quaternion rp = Quaternion.LookRotation(pf, pu), rq = Quaternion.LookRotation(qf, qu);
        R = rq * Quaternion.Inverse(rp);
        t = q0 - R * p0;
        return true;
    }

    // ------------------------------------------------------------------ camera

    void BuildCameraPoses()
    {
        if (cam == null) return;
        Transform ct = openCover.transform;
        Vector3 center = ct.TransformPoint(C);
        Vector3 up = ct.TransformDirection(U).normalized;
        Vector3 spine = ct.TransformDirection(S);
        float wW = ct.TransformVector(W * coverMesh.bounds.size[Axis(W)]).magnitude;
        float wS = ct.TransformVector(S * coverMesh.bounds.size[Axis(S)]).magnitude;

        // the reader sits at the bottom of the pages: work it out from the page texture (V goes up the page)
        Vector3 toReader = -spine.normalized;
        Vector2[] puv = pagesMesh.uv;
        if (puv != null && puv.Length == pOpen.Length)
        {
            double corr = 0;
            for (int i = 0; i < pOpen.Length; i++)
                if (Vector3.Dot(pNrm[i], U) > 0.7f) corr += (puv[i].y - 0.5f) * Vector3.Dot(pOpen[i] - C, S);
            if (corr < 0) toReader = -toReader;
        }

        float size = Mathf.Max(wW, wS);
        float vfov = cam.fieldOfView * Mathf.Deg2Rad;
        float hfov = 2f * Mathf.Atan(Mathf.Tan(vfov / 2f) * cam.aspect);
        float dist = Mathf.Max((wW * 0.6f) / Mathf.Tan(hfov / 2f), (wS * 0.6f) / Mathf.Tan(vfov / 2f));
        Vector3 look = center + up * size * 0.06f;

        Vector3 endDir = (up * Mathf.Cos(15f * Mathf.Deg2Rad) + toReader * Mathf.Sin(15f * Mathf.Deg2Rad)).normalized;
        camEndPos = look + endDir * dist;
        camEndRot = Quaternion.LookRotation(look - camEndPos, -toReader);

        Vector3 startDir = (up * 1.3f + toReader).normalized;
        camStartPos = look + startDir * dist * 2.6f;
        camStartRot = Quaternion.LookRotation(look - camStartPos, up);

        Vector3 midDir = (up * 2.2f + toReader).normalized;
        camMidPos = look + midDir * dist * 1.5f;
        camMidRot = Quaternion.LookRotation(look - camMidPos, up);

        orthoOriginal = cam.orthographicSize;
        camOriginalPos = cam.transform.position;
        camOriginalRot = cam.transform.rotation;
        orthoEnd = Mathf.Max(wS * 0.6f, wW * 0.6f / Mathf.Max(0.1f, cam.aspect));
        orthoMid = orthoEnd * 1.5f;
        orthoStart = orthoEnd * 2.6f;

        if (cameraStart) { camStartPos = cameraStart.position; camStartRot = cameraStart.rotation; }
        if (cameraEnd) { camEndPos = cameraEnd.position; camEndRot = cameraEnd.rotation; }
        if (cameraStart || cameraEnd)
        {
            camMidPos = Vector3.Lerp(camStartPos, camEndPos, 0.5f);
            camMidRot = Quaternion.Slerp(camStartRot, camEndRot, 0.5f);
        }
    }

    static int Axis(Vector3 a) => Mathf.Abs(a.x) > 0.5f ? 0 : (Mathf.Abs(a.y) > 0.5f ? 1 : 2);

    // ------------------------------------------------------------------ playback

    void Start()
    {
        // If CookingSteps is configured to jump straight into a test step, don't hijack the camera/hand.
        var cookingSteps = FindFirstObjectByType<CookingSteps>();
        if (cookingSteps != null && cookingSteps.testStartAtStep >= 0)
        {
            if (hideBookWhenDone) gameObject.SetActive(false);
            return;
        }

        if (hideDuringCutscene == null || hideDuringCutscene.Length == 0) hideDuringCutscene = FindHand();
        foreach (var g in hideDuringCutscene) if (g) g.SetActive(false);
        SetOpen(0f);
        if (cam)
        {
            cam.transform.SetPositionAndRotation(camStartPos, camStartRot);
            if (cam.orthographic) cam.orthographicSize = orthoStart;
        }
        if (playOnStart) Play();
    }

    public void Play()
    {
        StopAllCoroutines();
        StartCoroutine(Run());
    }

    float Total => approachTime + openTime + settleTime;

    IEnumerator Run()
    {
        IsPlaying = true; WaitingForClick = false;
        time = 0f;
        yield return null;
        while (time < Total)
        {
            if (ClickPressed() || EscPressed()) { time = Total; Evaluate(time); break; } // skip
            time += Time.deltaTime;
            Evaluate(time);
            yield return null;
        }
        Evaluate(Total);
        IsPlaying = false;
        WaitingForClick = true;
        yield return null;
        while (!ClickPressed()) yield return null;
        Finish();
    }

    void Evaluate(float tm)
    {
        // book
        if (!openSoundPlayed && tm >= approachTime) { openSoundPlayed = true; GameAudio.Play(openSound); }
        float o = Mathf.Clamp01((tm - approachTime) / Mathf.Max(0.01f, openTime));
        SetOpen(EaseInOut(o));

        // camera
        if (!cam) return;
        if (tm < approachTime)
        {
            float k = EaseInOut(tm / Mathf.Max(0.01f, approachTime));
            cam.transform.SetPositionAndRotation(Vector3.Lerp(camStartPos, camMidPos, k), Quaternion.Slerp(camStartRot, camMidRot, k));
            if (cam.orthographic) cam.orthographicSize = Mathf.Lerp(orthoStart, orthoMid, k);
        }
        else
        {
            float k = EaseInOut(Mathf.Clamp01((tm - approachTime) / Mathf.Max(0.01f, openTime + settleTime)));
            cam.transform.SetPositionAndRotation(Vector3.Lerp(camMidPos, camEndPos, k), Quaternion.Slerp(camMidRot, camEndRot, k));
            if (cam.orthographic) cam.orthographicSize = Mathf.Lerp(orthoMid, orthoEnd, k);
        }
    }

    static float EaseInOut(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    static GameObject[] FindHand()
    {
        foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
            if (mb.GetType().Name == "HandMovement") return new[] { mb.gameObject };
        return new GameObject[0];
    }

    void Finish()
    {
        WaitingForClick = false;
        GameAudio.Play(startSound);
        StartCoroutine(ReturnCameraThenStart());
    }

    // the camera glides back to where it was in the scene (the game's view), then the game starts
    IEnumerator ReturnCameraThenStart()
    {
        if (cam && returnCameraWhenDone)
        {
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation; float s0 = cam.orthographicSize;
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, returnTime))
            {
                float e = EaseInOut(t);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, camOriginalPos, e), Quaternion.Slerp(r0, camOriginalRot, e));
                if (cam.orthographic) cam.orthographicSize = Mathf.Lerp(s0, orthoOriginal, e);
                yield return null;
            }
            cam.transform.SetPositionAndRotation(camOriginalPos, camOriginalRot);
            if (cam.orthographic) cam.orthographicSize = orthoOriginal;
        }
        foreach (var g in hideDuringCutscene) if (g) g.SetActive(true);
        if (hideBookWhenDone) gameObject.SetActive(false);
        onFinished?.Invoke();
    }

    void OnGUI()
    {
        if (!showPrompt || !WaitingForClick || string.IsNullOrEmpty(startPrompt)) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = 34, alignment = TextAnchor.MiddleCenter };
        style.normal.textColor = Color.white;
        string txt = RtlForGui(startPrompt);
        var r = new Rect(0, Screen.height - 110, Screen.width, 60);
        var shadow = new GUIStyle(style); shadow.normal.textColor = new Color(0, 0, 0, 0.7f);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), txt, shadow);
        GUI.Label(r, txt, style);
    }

    // Unity's simple GUI writes left-to-right, so Hebrew is reversed for it.
    static string RtlForGui(string s)
    {
        bool hebrew = false;
        foreach (char ch in s) if (ch >= '\u0590' && ch <= '\u05FF') { hebrew = true; break; }
        if (!hebrew) return s;
        char[] a = s.ToCharArray();
        System.Array.Reverse(a);
        return new string(a);
    }

    // ------------------------------------------------------------------ input

    static bool ClickPressed() => GameInput.ConfirmPressed;
    static bool EscPressed() => GameInput.EscPressed;
}
