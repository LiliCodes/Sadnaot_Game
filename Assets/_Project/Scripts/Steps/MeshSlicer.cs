using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cuts a mesh in two with a plane and closes both holes with a flat "cap".
/// Used by CarrotCutter. Works best on round-ish shapes like a carrot.
/// </summary>
public static class MeshSlicer
{
    class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<List<int>> subs = new List<List<int>>();
        public readonly Dictionary<int, int> map = new Dictionary<int, int>();

        public Builder(int subCount) { for (int i = 0; i < subCount; i++) subs.Add(new List<int>()); }

        public int Orig(int i, Vector3[] V, Vector3[] N, Vector2[] UV)
        {
            if (map.TryGetValue(i, out int k)) return k;
            k = v.Count;
            v.Add(V[i]); n.Add(N[i]); uv.Add(UV != null ? UV[i] : Vector2.zero);
            map[i] = k;
            return k;
        }

        public int Add(Vector3 p, Vector3 nn, Vector2 t)
        {
            v.Add(p); n.Add(nn); uv.Add(t);
            return v.Count - 1;
        }

        public bool HasTriangles
        {
            get { foreach (var s in subs) if (s.Count > 0) return true; return false; }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
            m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>
    /// Splits <paramref name="src"/> with a plane (in mesh space).
    /// positive = the part on the side the normal points to.
    /// capSubmesh = index of the submesh that gets the cut faces (-1 = submesh 0).
    /// Returns false if the plane misses the mesh.
    /// </summary>
    public static bool Slice(Mesh src, Vector3 planePoint, Vector3 planeNormal, int capSubmesh,
                             out Mesh positive, out Mesh negative)
    {
        positive = negative = null;
        planeNormal.Normalize();
        Vector3[] V = src.vertices;
        Vector3[] N = src.normals;
        if (N == null || N.Length != V.Length) { src.RecalculateNormals(); N = src.normals; }
        Vector2[] UV = src.uv;
        if (UV != null && UV.Length != V.Length) UV = null;

        int subCount = src.subMeshCount;
        int outSubs = subCount;
        var pos = new Builder(outSubs);
        var neg = new Builder(outSubs);

        float[] d = new float[V.Length];
        for (int i = 0; i < V.Length; i++) d[i] = Vector3.Dot(V[i] - planePoint, planeNormal);

        var capPts = new List<Vector3>();
        Vector2 capUvSum = Vector2.zero;

        for (int sm = 0; sm < subCount; sm++)
        {
            int[] tris = src.GetTriangles(sm);
            for (int t = 0; t < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                bool s0 = d[i0] >= 0f, s1 = d[i1] >= 0f, s2 = d[i2] >= 0f;

                if (s0 == s1 && s1 == s2)
                {
                    var b = s0 ? pos : neg;
                    b.subs[sm].Add(b.Orig(i0, V, N, UV));
                    b.subs[sm].Add(b.Orig(i1, V, N, UV));
                    b.subs[sm].Add(b.Orig(i2, V, N, UV));
                    continue;
                }

                // rotate so 'a' is the vertex alone on its side (keeps winding)
                int a, bI, c;
                if (s0 != s1 && s0 != s2) { a = i0; bI = i1; c = i2; }
                else if (s1 != s0 && s1 != s2) { a = i1; bI = i2; c = i0; }
                else { a = i2; bI = i0; c = i1; }

                bool aPos = d[a] >= 0f;
                var lone = aPos ? pos : neg;
                var other = aPos ? neg : pos;

                float tab = d[a] / (d[a] - d[bI]);
                float tac = d[a] / (d[a] - d[c]);
                Vector3 pAB = Vector3.Lerp(V[a], V[bI], tab), pAC = Vector3.Lerp(V[a], V[c], tac);
                Vector3 nAB = Vector3.Lerp(N[a], N[bI], tab).normalized, nAC = Vector3.Lerp(N[a], N[c], tac).normalized;
                Vector2 uAB = UV != null ? Vector2.Lerp(UV[a], UV[bI], tab) : Vector2.zero;
                Vector2 uAC = UV != null ? Vector2.Lerp(UV[a], UV[c], tac) : Vector2.zero;

                // lone side: (a, ab, ac)
                int la = lone.Orig(a, V, N, UV);
                int lab = lone.Add(pAB, nAB, uAB), lac = lone.Add(pAC, nAC, uAC);
                lone.subs[sm].Add(la); lone.subs[sm].Add(lab); lone.subs[sm].Add(lac);

                // other side: (ab, b, c) and (ab, c, ac)
                int ob = other.Orig(bI, V, N, UV), oc = other.Orig(c, V, N, UV);
                int oab = other.Add(pAB, nAB, uAB), oac = other.Add(pAC, nAC, uAC);
                other.subs[sm].Add(oab); other.subs[sm].Add(ob); other.subs[sm].Add(oc);
                other.subs[sm].Add(oab); other.subs[sm].Add(oc); other.subs[sm].Add(oac);

                capPts.Add(pAB); capPts.Add(pAC);
                capUvSum += uAB + uAC;
            }
        }

        if (!pos.HasTriangles || !neg.HasTriangles || capPts.Count < 3) return false;

        Vector2 capUv = capUvSum / capPts.Count;
        int capSm = (capSubmesh >= 0 && capSubmesh < subCount) ? capSubmesh : 0;
        AddCap(pos, capPts, planeNormal, -planeNormal, capUv, capSm);
        AddCap(neg, capPts, planeNormal, planeNormal, capUv, capSm);

        positive = pos.ToMesh(src.name + "_A");
        negative = neg.ToMesh(src.name + "_B");
        return true;
    }

    static void AddCap(Builder b, List<Vector3> pts, Vector3 planeNormal, Vector3 faceNormal, Vector2 uv, int sm)
    {
        Vector3 center = Vector3.zero;
        foreach (var p in pts) center += p;
        center /= pts.Count;

        Vector3 u = Vector3.Cross(planeNormal, Mathf.Abs(planeNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        Vector3 w = Vector3.Cross(planeNormal, u);
        var sorted = new List<Vector3>(pts);
        sorted.Sort((p, q) =>
        {
            float ap = Mathf.Atan2(Vector3.Dot(p - center, w), Vector3.Dot(p - center, u));
            float aq = Mathf.Atan2(Vector3.Dot(q - center, w), Vector3.Dot(q - center, u));
            return ap.CompareTo(aq);
        });

        int ci = b.Add(center, faceNormal, uv);
        int first = b.v.Count;
        foreach (var p in sorted) b.Add(p, faceNormal, uv);
        int count = sorted.Count;

        // pick the winding that faces faceNormal
        Vector3 test = Vector3.zero;
        for (int i = 0; i < count; i++) test += Vector3.Cross(sorted[i] - center, sorted[(i + 1) % count] - center);
        bool flip = Vector3.Dot(test, faceNormal) < 0f;

        for (int i = 0; i < count; i++)
        {
            int p0 = first + i, p1 = first + (i + 1) % count;
            if (flip) { b.subs[sm].Add(ci); b.subs[sm].Add(p1); b.subs[sm].Add(p0); }
            else { b.subs[sm].Add(ci); b.subs[sm].Add(p0); b.subs[sm].Add(p1); }
        }
    }
}
