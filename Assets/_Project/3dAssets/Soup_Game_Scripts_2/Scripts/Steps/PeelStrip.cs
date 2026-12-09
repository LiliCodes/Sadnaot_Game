using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A curly strip of peel. Created automatically by PotatoPeeler — you don't
/// need to add this yourself. While the knife is cutting, the strip grows and
/// curls up behind the knife; when it breaks off it falls with physics.
/// </summary>
public class PeelStrip : MonoBehaviour
{
    readonly List<Vector3> pts = new List<Vector3>();
    readonly List<Vector3> nrms = new List<Vector3>();
    readonly List<Vector2> uvs = new List<Vector2>();

    // reused mesh buffers
    readonly List<Vector3> mVerts = new List<Vector3>();
    readonly List<Vector3> mNormals = new List<Vector3>();
    readonly List<Vector2> mUVs = new List<Vector2>();
    readonly List<int> trisFront = new List<int>();
    readonly List<int> trisBack = new List<int>();

    Mesh mesh;
    float width, curlRadius, lift;
    Vector3 smoothedBack;
    bool detached;

    public float Length { get; private set; }

    public void Init(Material skin, Material flesh, float width, float curlRadius, float lift)
    {
        this.width = width;
        this.curlRadius = Mathf.Max(0.0001f, curlRadius);
        this.lift = lift;

        mesh = new Mesh { name = "PeelStrip" };
        mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { skin, flesh };
    }

    public void AddPoint(Vector3 localPos, Vector3 localNormal, Vector2 uv)
    {
        if (detached) return;
        if (pts.Count > 0) Length += Vector3.Distance(pts[pts.Count - 1], localPos);
        pts.Add(localPos);
        nrms.Add(localNormal.normalized);
        uvs.Add(uv);
        Rebuild();
    }

    void Rebuild()
    {
        int c = pts.Count;
        mesh.Clear();
        if (c < 2) return;

        // Frame at the knife: K = cut point, N = surface normal, T = direction back along the strip.
        Vector3 K = pts[c - 1];
        Vector3 N = nrms[c - 1];
        Vector3 back = Vector3.ProjectOnPlane(pts[c - 2] - pts[c - 1], N);
        if (back.sqrMagnitude < 1e-12f) back = smoothedBack;
        back.Normalize();
        smoothedBack = smoothedBack == Vector3.zero ? back : Vector3.Slerp(smoothedBack, back, 0.5f);
        Vector3 T = Vector3.ProjectOnPlane(smoothedBack, N).normalized;
        if (T == Vector3.zero) T = Vector3.Cross(N, Vector3.up).normalized;
        Vector3 S = Vector3.Cross(T, N).normalized;

        mVerts.Clear(); mNormals.Clear(); mUVs.Clear();
        trisFront.Clear(); trisBack.Clear();

        // Walk from the knife back along the strip, rolling it into a spiral.
        float x = 0f, y = 0f, theta = 0f, s = 0f;
        Vector3 origin = K + N * lift;
        var frontL = new Vector3[c]; var frontR = new Vector3[c]; var normals = new Vector3[c]; var uv = new Vector2[c];

        for (int j = 0; j < c; j++)
        {
            int i = c - 1 - j;
            if (j > 0)
            {
                float ds = Vector3.Distance(pts[i], pts[i + 1]);
                float r0 = curlRadius / (1f + 0.25f * theta);
                float mid = theta + 0.5f * ds / r0;
                x += Mathf.Cos(mid) * ds;
                y += Mathf.Sin(mid) * ds;
                theta += ds / r0;
                s += ds;
            }

            Vector3 P = origin + T * x + N * y;
            Vector3 skinNormal = -T * Mathf.Sin(theta) + N * Mathf.Cos(theta);

            float tipTaper = 0.45f + 0.55f * Mathf.Clamp01((Length - s) / Mathf.Max(1e-5f, width));
            float w = width * 0.5f * tipTaper;

            frontL[j] = P - S * w;
            frontR[j] = P + S * w;
            normals[j] = skinNormal;
            uv[j] = uvs[i];
        }

        // front (skin) vertices
        for (int j = 0; j < c; j++)
        {
            mVerts.Add(frontL[j]); mVerts.Add(frontR[j]);
            mNormals.Add(normals[j]); mNormals.Add(normals[j]);
            mUVs.Add(uv[j]); mUVs.Add(uv[j]);
        }
        // back (flesh) vertices
        int o = mVerts.Count;
        for (int j = 0; j < c; j++)
        {
            mVerts.Add(frontL[j]); mVerts.Add(frontR[j]);
            mNormals.Add(-normals[j]); mNormals.Add(-normals[j]);
            mUVs.Add(Vector2.zero); mUVs.Add(Vector2.right);
        }

        for (int j = 0; j < c - 1; j++)
        {
            int a = 2 * j;
            trisFront.Add(a); trisFront.Add(a + 1); trisFront.Add(a + 2);
            trisFront.Add(a + 1); trisFront.Add(a + 3); trisFront.Add(a + 2);

            int b = o + 2 * j;
            trisBack.Add(b); trisBack.Add(b + 2); trisBack.Add(b + 1);
            trisBack.Add(b + 1); trisBack.Add(b + 2); trisBack.Add(b + 3);
        }

        mesh.SetVertices(mVerts);
        mesh.SetNormals(mNormals);
        mesh.SetUVs(0, mUVs);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(trisFront, 0);
        mesh.SetTriangles(trisBack, 1);
        mesh.RecalculateBounds();
    }

    /// <summary>Breaks the strip off the potato and lets it fall.</summary>
    public void Detach(Collider[] ignore, float lifetime)
    {
        if (detached) return;
        detached = true;

        if (pts.Count < 2)
        {
            Destroy(gameObject);
            return;
        }

        transform.SetParent(null, true);

        Bounds b = mesh.bounds;
        var box = gameObject.AddComponent<BoxCollider>();
        float min = width * 0.15f;
        box.center = b.center;
        box.size = new Vector3(Mathf.Max(b.size.x, min), Mathf.Max(b.size.y, min), Mathf.Max(b.size.z, min));
        if (ignore != null)
            foreach (var col in ignore)
                if (col) Physics.IgnoreCollision(box, col);

        var rb = gameObject.AddComponent<Rigidbody>();
        rb.mass = 0.01f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.AddTorque(Random.insideUnitSphere * 3f, ForceMode.VelocityChange);

        if (lifetime > 0f) Destroy(gameObject, lifetime);
    }

    void OnDestroy()
    {
        if (mesh) Destroy(mesh);
    }
}
