using System.Collections;
using _Project.Scripts;
using UnityEngine;

/// <summary>
/// Makes a Pickable knife chop. Put it next to the Pickable (on KnifeRig).
/// The hand picks the knife up as usual (E); while it is held, left-clicking (or pressing E)
/// where the blade crosses the carrot chops it there. Pressing E anywhere else drops the knife.
/// </summary>
public class CuttingKnife : MonoBehaviour, IUsable
{
    [Tooltip("How far the knife moves down on each chop (world units).")]
    public float chopDepth = 0.3f;
    public float downTime = 0.07f;
    public float upTime = 0.12f;
    [Tooltip("Allow left mouse click to chop while the knife is held.")]
    public bool chopOnLeftClick = true;
    [Tooltip("Debug: write to the Console how far the blade was from the carrot when a click doesn't chop.")]
    public bool logMisses = false;

    bool chopping;
    MeshFilter[] meshes;
    HandActions handActions;
    IPickable pickable;

    void Awake()
    {
        meshes = GetComponentsInChildren<MeshFilter>();
        pickable = GetComponent<IPickable>();
    }

    void Update()
    {
        if (!chopOnLeftClick || chopping || CarrotCutter.Active.Count == 0 || !GameInput.Pressed) return;
        if (handActions == null) handActions = FindFirstObjectByType<HandActions>();
        if (handActions == null || pickable == null) return;
        if (!ReferenceEquals(handActions.CurrentPickable, pickable)) return;
        if (handActions.GrabSocket != null && transform.parent != handActions.GrabSocket) return;

        TryUse();
    }

    /// <summary>The knife as a line (tip to handle end), from its mesh corners.</summary>
    void GetBlade(out Vector3 a, out Vector3 b)
    {
        a = b = transform.position;
        var pts = new System.Collections.Generic.List<Vector3>();
        foreach (var mf in meshes)
        {
            if (!mf || !mf.sharedMesh) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                pts.Add(mf.transform.TransformPoint(c));
            }
        }
        float best = -1f;
        for (int i = 0; i < pts.Count; i++)
            for (int j = i + 1; j < pts.Count; j++)
            {
                float d = (pts[i] - pts[j]).sqrMagnitude;
                if (d > best) { best = d; a = pts[i]; b = pts[j]; }
            }
    }

    public bool TryUse()
    {
        if (chopping) return true; // still chopping: keep holding, ignore the click
        if (CarrotCutter.Active.Count == 0) return false;
        GetBlade(out Vector3 a, out Vector3 b);
        foreach (var cutter in CarrotCutter.Active)
        {
            if (cutter.FindCut(a, b, out Vector3 point, out float dist))
            {
                StartCoroutine(Chop(cutter, point));
                return true;
            }
            if (logMisses)
                Debug.Log($"[CuttingKnife] Not over '{cutter.name}': blade is {dist:0.00} away, needs ≤ {cutter.Radius * cutter.reach:0.00}.", this);
        }
        return false; // not over a carrot: the hand drops the knife if triggered via E
    }

    IEnumerator Chop(CarrotCutter cutter, Vector3 point)
    {
        chopping = true;
        // the carrot can be picked up (it has a Rigidbody): don't let the knife shove it away
        foreach (var k in GetComponentsInChildren<Collider>())
            foreach (var c in cutter.GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(k, c);
        Vector3 start = transform.localPosition;
        Vector3 down = start + (transform.parent ? transform.parent.InverseTransformVector(Vector3.down * chopDepth) : Vector3.down * chopDepth);

        for (float t = 0; t < 1f; t += Time.deltaTime / downTime)
        {
            transform.localPosition = Vector3.Lerp(start, down, t * t);
            yield return null;
        }
        transform.localPosition = down;
        cutter.CutAt(point);

        for (float t = 0; t < 1f; t += Time.deltaTime / upTime)
        {
            transform.localPosition = Vector3.Lerp(down, start, t);
            yield return null;
        }
        transform.localPosition = start;
        chopping = false;
    }

    void OnDisable() => chopping = false;
}
