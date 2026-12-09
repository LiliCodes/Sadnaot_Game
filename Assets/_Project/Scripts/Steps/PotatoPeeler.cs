using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Put this on the potato (the object that has the MeshFilter + MeshRenderer).
/// It turns the skin into peeled "flesh" wherever the knife touches, slightly
/// shrinks the potato there, and spawns curly peel strips that fall with physics.
/// Works with any potato model that has non-overlapping UVs (0..1).
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class PotatoPeeler : MonoBehaviour
{
    [Header("Look")]
    [Tooltip("Resolution of the peel texture. 512 is a good default; 1024 = sharper edges but slower to start.")]
    public int textureSize = 512;
    [Tooltip("Colour of the potato under the skin.")]
    public Color fleshColor = new Color(0.97f, 0.89f, 0.62f);
    [Tooltip("How much of the original texture's detail stays visible on the peeled part.")]
    [Range(0f, 1f)] public float fleshKeepsDetail = 0.25f;

    [Header("Knife")]
    [Tooltip("Width of the knife cut, relative to the potato size.")]
    [Range(0.02f, 0.4f)] public float brushSize = 0.14f;
    [Tooltip("Soft edge of the cut (0 = hard edge).")]
    [Range(0f, 1f)] public float brushSoftness = 0.35f;

    [Header("Shape")]
    [Tooltip("How much the potato sinks in where it was peeled (relative to its size). 0 = no change.")]
    [Range(0f, 0.05f)] public float peelThickness = 0.01f;

    [Header("Peel strips")]
    public bool createStrips = true;
    [Tooltip("Distance between strip points, relative to potato size.")]
    [Range(0.005f, 0.2f)] public float stripSegmentLength = 0.03f;
    [Tooltip("A strip breaks off when it gets this long (relative to potato size).")]
    [Range(0.2f, 5f)] public float maxStripLength = 1.2f;
    [Tooltip("How tightly the peel curls (radius relative to potato size). Smaller = tighter curl.")]
    [Range(0.02f, 1f)] public float stripCurlRadius = 0.12f;
    [Tooltip("Seconds before a fallen strip is deleted (0 = never).")]
    public float stripLifetime = 15f;

    [Header("Progress")]
    [Tooltip("Fraction of skin that must be removed to count as fully peeled.")]
    [Range(0.5f, 1f)] public float doneThreshold = 0.95f;
    public UnityEvent onFullyPeeled;

    public float Progress { get; private set; }
    public bool IsFullyPeeled { get; private set; }

    // ---- internal data ----
    MeshFilter meshFilter;
    MeshRenderer meshRenderer;
    Mesh mesh;
    Vector3[] originalVerts, verts, vertNormals;
    bool[] vertShrunk;
    bool vertsDirty;

    int N;
    Color32[] original, result;
    float[] mask;
    Vector3[] texelPos;     // local-space position of every texel on the surface
    bool[] paintable;       // texel belongs to the surface (incl. small padding at seams)
    bool[] counted;         // texel counts for progress (no padding)
    int countedTotal, peeledCount;
    Texture2D resultTex, originalTex;
    bool texDirty;

    readonly Dictionary<Vector3Int, List<int>> grid = new Dictionary<Vector3Int, List<int>>();
    float cellSize;
    float sizeRef;

    Material skinStripMat, fleshStripMat;
    PeelStrip currentStrip;
    Vector3 lastStripPoint;
    Collider[] ownColliders;
    bool initialized;

    public float BrushRadius => brushSize * sizeRef * 0.5f;

    void Awake()
    {
        Init();
    }

    void Init()
    {
        if (initialized) return;
        meshFilter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();

        mesh = meshFilter.mesh; // instance copy, safe to edit
        if (mesh.normals == null || mesh.normals.Length == 0) mesh.RecalculateNormals();

        Vector2[] uvs = mesh.uv;
        Vector2[] sourcePaletteUvs = null;
        if (NeedsAutoUnwrap(mesh, uvs))
        {
            uvs = AutoUnwrapBoxUVs(mesh, uvs, out sourcePaletteUvs);
        }

        originalVerts = mesh.vertices;
        verts = (Vector3[])originalVerts.Clone();
        vertNormals = mesh.normals;
        vertShrunk = new bool[verts.Length];
        mesh.MarkDynamic();

        Bounds b = mesh.bounds;
        sizeRef = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (sizeRef <= 0f) sizeRef = 1f;

        // A collider is needed so the knife ray can hit the potato.
        if (GetComponent<Collider>() == null)
        {
            var mc = gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = true; // needed if the potato gets a Rigidbody (e.g. thrown in the bucket)
        }
        ownColliders = GetComponentsInChildren<Collider>();

        N = Mathf.Clamp(textureSize, 64, 2048);
        BuildTextures();
        RasterizeSurface(uvs, sourcePaletteUvs);
        BuildGrid();
        initialized = true;
    }

    static bool NeedsAutoUnwrap(Mesh m, Vector2[] uvs)
    {
        if (uvs == null || uvs.Length != m.vertexCount) return true;
        int[] tris = m.triangles;
        float totalArea = 0f;
        for (int t = 0; t < tris.Length; t += 3)
            totalArea += Mathf.Abs(Edge(uvs[tris[t]], uvs[tris[t + 1]], uvs[tris[t + 2]]));
        return totalArea < 1e-4f;
    }

    static Vector2[] AutoUnwrapBoxUVs(Mesh m, Vector2[] oldUvs, out Vector2[] oldUvsOut)
    {
        Vector3[] srcVerts = m.vertices;
        Vector3[] srcNormals = m.normals;
        bool hasOldUvs = oldUvs != null && oldUvs.Length == srcVerts.Length;
        Bounds b = m.bounds;
        Vector3 min = b.min;
        Vector3 size = new Vector3(
            Mathf.Max(b.size.x, 1e-5f),
            Mathf.Max(b.size.y, 1e-5f),
            Mathf.Max(b.size.z, 1e-5f));

        int subMeshCount = m.subMeshCount;
        int totalIndices = 0;
        int[][] subTris = new int[subMeshCount][];
        for (int sm = 0; sm < subMeshCount; sm++)
        {
            subTris[sm] = m.GetTriangles(sm);
            totalIndices += subTris[sm].Length;
        }

        var newVerts = new Vector3[totalIndices];
        var newNormals = new Vector3[totalIndices];
        var newUvs = new Vector2[totalIndices];
        oldUvsOut = hasOldUvs ? new Vector2[totalIndices] : null;

        const float pad = 0.04f;
        int cursor = 0;
        for (int sm = 0; sm < subMeshCount; sm++)
        {
            int[] tris = subTris[sm];
            var newSubTris = new int[tris.Length];
            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                Vector3 p0 = srcVerts[i0], p1 = srcVerts[i1], p2 = srcVerts[i2];
                Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
                float ax = Mathf.Abs(fn.x), ay = Mathf.Abs(fn.y), az = Mathf.Abs(fn.z);

                int axis, col, row;
                if (ax >= ay && ax >= az) { axis = 0; col = fn.x >= 0f ? 0 : 1; row = 0; }
                else if (ay >= az)        { axis = 1; col = fn.y >= 0f ? 2 : 0; row = fn.y >= 0f ? 0 : 1; }
                else                      { axis = 2; col = fn.z >= 0f ? 1 : 2; row = 1; }

                int[] srcIdx = { i0, i1, i2 };
                for (int k = 0; k < 3; k++)
                {
                    int si = srcIdx[k];
                    int di = cursor++;
                    Vector3 p = srcVerts[si];
                    newVerts[di] = p;
                    newNormals[di] = srcNormals[si];
                    if (hasOldUvs) oldUvsOut[di] = oldUvs[si];

                    Vector3 n = new Vector3((p.x - min.x) / size.x, (p.y - min.y) / size.y, (p.z - min.z) / size.z);
                    float u01, v01;
                    if (axis == 0)      { u01 = n.z; v01 = n.y; }
                    else if (axis == 1) { u01 = n.x; v01 = n.z; }
                    else                { u01 = n.x; v01 = n.y; }

                    newUvs[di] = new Vector2(
                        (col + Mathf.Lerp(pad, 1f - pad, u01)) / 3f,
                        (row + Mathf.Lerp(pad, 1f - pad, v01)) / 2f);
                    newSubTris[t + k] = di;
                }
            }
            subTris[sm] = newSubTris;
        }

        m.Clear();
        if (totalIndices > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.vertices = newVerts;
        m.normals = newNormals;
        m.uv = newUvs;
        m.subMeshCount = subMeshCount;
        for (int sm = 0; sm < subMeshCount; sm++) m.SetTriangles(subTris[sm], sm);
        m.RecalculateBounds();
        return newUvs;
    }

    // ------------------------------------------------------------------ textures

    void BuildTextures()
    {
        Material mat = meshRenderer.material; // instance
        Texture src = mat.mainTexture;
        Color tint = mat.color;

        originalTex = new Texture2D(N, N, TextureFormat.RGBA32, true);
        if (src != null)
        {
            // Copy through a RenderTexture so it works even if the texture isn't "Read/Write enabled".
            RenderTexture rt = RenderTexture.GetTemporary(N, N, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            originalTex.ReadPixels(new Rect(0, 0, N, N), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            original = originalTex.GetPixels32();
        }
        else
        {
            original = new Color32[N * N];
            for (int i = 0; i < original.Length; i++) original[i] = Color.white;
        }

        // Bake the material tint into the pixels, then make the tint white.
        for (int i = 0; i < original.Length; i++)
        {
            Color c = original[i];
            c *= tint;
            c.a = 1f;
            original[i] = c;
        }
        originalTex.SetPixels32(original);
        originalTex.Apply(true);
        mat.color = Color.white;

        // Materials for the peel strips: skin on one side, flesh on the other.
        skinStripMat = new Material(mat) { name = "PeelStrip_Skin" };
        skinStripMat.mainTexture = originalTex;
        fleshStripMat = new Material(mat) { name = "PeelStrip_Flesh" };
        fleshStripMat.mainTexture = Texture2D.whiteTexture;
        fleshStripMat.color = fleshColor;

        result = (Color32[])original.Clone();
        mask = new float[N * N];
        resultTex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        resultTex.wrapMode = TextureWrapMode.Clamp;
        resultTex.filterMode = FilterMode.Bilinear;
        resultTex.SetPixels32(result);
        resultTex.Apply(false);
        mat.mainTexture = resultTex;
    }

    // Finds the 3D position of every texel by drawing each triangle into UV space.
    void RasterizeSurface(Vector2[] uvs, Vector2[] sourcePaletteUvs)
    {
        texelPos = new Vector3[N * N];
        paintable = new bool[N * N];
        counted = new bool[N * N];
        int[] tris = mesh.triangles;
        Color32[] palette = null;
        if (sourcePaletteUvs != null && sourcePaletteUvs.Length > 0)
        {
            palette = original;
            Color32 fallback = SampleNearest(palette, sourcePaletteUvs[0]);
            original = new Color32[N * N];
            for (int i = 0; i < original.Length; i++) original[i] = fallback;
        }

        for (int t = 0; t < tris.Length; t += 3)
        {
            int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
            Vector2 a = uvs[i0] * N, b = uvs[i1] * N, c = uvs[i2] * N;
            float area = Edge(a, b, c);
            if (Mathf.Abs(area) < 1e-8f) continue;

            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            int maxX = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            int maxY = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));

            Vector3 p0 = originalVerts[i0], p1 = originalVerts[i1], p2 = originalVerts[i2];
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float w0 = Edge(b, c, p) / area;
                    float w1 = Edge(c, a, p) / area;
                    float w2 = Edge(a, b, p) / area;
                    if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                    int idx = y * N + x;
                    texelPos[idx] = p0 * w0 + p1 * w1 + p2 * w2;
                    if (palette != null)
                    {
                        Vector2 oldUv = sourcePaletteUvs[i0] * w0 + sourcePaletteUvs[i1] * w1 + sourcePaletteUvs[i2] * w2;
                        original[idx] = SampleNearest(palette, oldUv);
                    }
                    paintable[idx] = true;
                    if (!counted[idx]) { counted[idx] = true; countedTotal++; }
                }
            }
        }

        // Pad the UV islands by a few pixels so no skin line stays visible at the seams.
        for (int pass = 0; pass < 3; pass++)
        {
            bool[] next = (bool[])paintable.Clone();
            for (int y = 0; y < N; y++)
            {
                for (int x = 0; x < N; x++)
                {
                    int idx = y * N + x;
                    if (paintable[idx]) continue;
                    int src = -1;
                    if (x > 0 && paintable[idx - 1]) src = idx - 1;
                    else if (x < N - 1 && paintable[idx + 1]) src = idx + 1;
                    else if (y > 0 && paintable[idx - N]) src = idx - N;
                    else if (y < N - 1 && paintable[idx + N]) src = idx + N;
                    if (src >= 0)
                    {
                        texelPos[idx] = texelPos[src];
                        if (palette != null) original[idx] = original[src];
                        next[idx] = true;
                    }
                }
            }
            paintable = next;
        }

        if (palette != null)
        {
            originalTex.SetPixels32(original);
            originalTex.Apply(true);
            result = (Color32[])original.Clone();
            resultTex.SetPixels32(result);
            resultTex.Apply(false);
        }

        if (countedTotal == 0)
            Debug.LogWarning($"[PotatoPeeler] '{name}': UVs seem to be outside the 0..1 range, peeling won't show.", this);
    }

    Color32 SampleNearest(Color32[] src, Vector2 uv)
    {
        int x = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uv.x, 1f) * N), 0, N - 1);
        int y = Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(uv.y, 1f) * N), 0, N - 1);
        return src[y * N + x];
    }

    static float Edge(Vector2 a, Vector2 b, Vector2 p)
    {
        return (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
    }

    void BuildGrid()
    {
        cellSize = Mathf.Max(BrushRadius, sizeRef * 0.01f);
        grid.Clear();
        for (int i = 0; i < texelPos.Length; i++)
        {
            if (!paintable[i]) continue;
            Vector3Int key = Cell(texelPos[i]);
            if (!grid.TryGetValue(key, out var list)) { list = new List<int>(); grid[key] = list; }
            list.Add(i);
        }
    }

    Vector3Int Cell(Vector3 p)
    {
        return new Vector3Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.y / cellSize), Mathf.FloorToInt(p.z / cellSize));
    }

    // ------------------------------------------------------------------ peeling API

    /// <summary>Call when the knife starts touching the potato.</summary>
    public void BeginStroke()
    {
        DetachStrip();
    }

    /// <summary>Call when the knife leaves the potato / the mouse is released.</summary>
    public void EndStroke()
    {
        DetachStrip();
    }

    /// <summary>
    /// Peel at a world-space point on the potato. Returns how many skin pixels were removed
    /// this call (0 = the spot was already peeled) — handy for playing a peeling sound.
    /// </summary>
    public float PeelAt(Vector3 worldPoint, Vector3 worldNormal)
    {
        if (!initialized) Init();
        if (!enabled) return 0f;

        Vector3 lp = transform.InverseTransformPoint(worldPoint);
        Vector3 ln = transform.InverseTransformDirection(worldNormal).normalized;
        float r = BrushRadius;
        float r2 = r * r;
        float inner = r * (1f - brushSoftness);
        float removed = 0f;
        int nearest = -1;
        float nearestD = float.MaxValue;

        Vector3Int c = Cell(lp);
        int range = Mathf.CeilToInt(r / cellSize);
        for (int dx = -range; dx <= range; dx++)
        for (int dy = -range; dy <= range; dy++)
        for (int dz = -range; dz <= range; dz++)
        {
            if (!grid.TryGetValue(new Vector3Int(c.x + dx, c.y + dy, c.z + dz), out var list)) continue;
            for (int k = 0; k < list.Count; k++)
            {
                int i = list[k];
                float d2 = (texelPos[i] - lp).sqrMagnitude;
                if (d2 < nearestD && counted[i]) { nearestD = d2; nearest = i; }
                if (d2 >= r2) continue;

                float d = Mathf.Sqrt(d2);
                float amt = d <= inner ? 1f : 1f - (d - inner) / Mathf.Max(1e-5f, r - inner);
                if (amt <= mask[i]) continue;

                if (counted[i] && mask[i] < 0.5f && amt >= 0.5f) { peeledCount++; removed += 1f; }
                mask[i] = amt;
                result[i] = Color32.Lerp(original[i], Flesh(i), amt);
                texDirty = true;
            }
        }

        // Sink the surface a little where the skin was cut away.
        if (peelThickness > 0f)
        {
            float vr2 = (r * 0.75f) * (r * 0.75f);
            float depth = peelThickness * sizeRef;
            for (int v = 0; v < verts.Length; v++)
            {
                if (vertShrunk[v]) continue;
                if ((originalVerts[v] - lp).sqrMagnitude > vr2) continue;
                verts[v] = originalVerts[v] - vertNormals[v] * depth;
                vertShrunk[v] = true;
                vertsDirty = true;
            }
        }

        // Peel strip
        if (createStrips && nearest >= 0)
        {
            if (removed > 0f)
            {
                Vector3 sp = texelPos[nearest];
                Vector2 uv = new Vector2(((nearest % N) + 0.5f) / N, ((nearest / N) + 0.5f) / N);
                AddStripPoint(sp, ln, uv);
            }
            else if (currentStrip != null && (lp - lastStripPoint).magnitude > r)
            {
                DetachStrip(); // knife slid over already-peeled area → the peel breaks off
            }
        }

        UpdateProgress();
        return removed;
    }

    Color32 Flesh(int i)
    {
        Color32 o = original[i];
        float lum = (o.r * 0.299f + o.g * 0.587f + o.b * 0.114f) / 255f;
        float k = Mathf.Lerp(1f, 0.8f + lum * 0.5f, fleshKeepsDetail);
        Color f = fleshColor * k;
        f.a = 1f;
        return f;
    }

    void UpdateProgress()
    {
        Progress = countedTotal > 0 ? (float)peeledCount / countedTotal : 0f;
        if (!IsFullyPeeled && Progress >= doneThreshold)
        {
            IsFullyPeeled = true;
            DetachStrip();
            onFullyPeeled?.Invoke();
        }
    }

    // ------------------------------------------------------------------ strips

    void AddStripPoint(Vector3 localPos, Vector3 localNormal, Vector2 uv)
    {
        float seg = stripSegmentLength * sizeRef;
        if (currentStrip != null && (localPos - lastStripPoint).magnitude < seg) return;

        if (currentStrip == null)
        {
            var go = new GameObject("Peel Strip");
            go.transform.SetParent(transform, false);
            currentStrip = go.AddComponent<PeelStrip>();
            currentStrip.Init(skinStripMat, fleshStripMat,
                              BrushRadius * 1.6f,
                              stripCurlRadius * sizeRef,
                              peelThickness * sizeRef * 0.5f + sizeRef * 0.002f);
        }

        currentStrip.AddPoint(localPos, localNormal, uv);
        lastStripPoint = localPos;

        if (currentStrip.Length >= maxStripLength * sizeRef) DetachStrip();
    }

    void DetachStrip()
    {
        if (currentStrip == null) return;
        currentStrip.Detach(ownColliders, stripLifetime);
        currentStrip = null;
    }

    // ------------------------------------------------------------------ upload

    void LateUpdate()
    {
        if (texDirty)
        {
            resultTex.SetPixels32(result);
            resultTex.Apply(false);
            texDirty = false;
        }
        if (vertsDirty)
        {
            mesh.vertices = verts;
            mesh.RecalculateBounds();
            vertsDirty = false;
        }
    }

    void OnDestroy()
    {
        if (resultTex) Destroy(resultTex);
        // originalTex is kept: fallen peel strips still use it.
    }
}
