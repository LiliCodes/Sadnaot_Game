#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-time helper for BaseScene: creates the handle pivot and target points from the
/// actual mesh geometry and wires up MeatGrinderSequence. Everything is undoable (Cmd+Z).
/// Safe to run again: it reuses objects it already created.
/// You can delete this file once you are happy with the setup.
/// </summary>
public static class MeatGrinderAutoSetup
{
    const string GrinderName = "meatGrider_assebmle";
    const string BodyName = "default004";      // main body incl. hopper
    const string AugerName = "Group64606";     // screw inside, runs along the crank axle
    const string NutName = "Object005";        // nut on the axle behind the crank
    const string RingName = "Object008";       // front ring at the outlet
    static readonly string[] CrankParts = { "Object006", "Object007" }; // crank arm + grip
    const string RawMeatName = "Beef_low";
    const string GroundMeatName = "groundbeef";

    [MenuItem("Tools/Meat Grinder/Auto Setup In Open Scene")]
    public static void Run()
    {
        var log = new System.Text.StringBuilder("[MeatGrinderAutoSetup v5]\n");
        Undo.SetCurrentGroupName("Meat Grinder Auto Setup");
        int group = Undo.GetCurrentGroup();

        Transform grinder = FindRoot(GrinderName);
        Transform rawMeat = FindRoot(RawMeatName, true);
        Transform groundMeat = FindRoot(GroundMeatName);
        if (grinder == null || rawMeat == null || groundMeat == null)
        {
            Debug.LogError($"[MeatGrinderAutoSetup] Could not find '{GrinderName}', '{RawMeatName}' or '{GroundMeatName}' in the open scene.");
            return;
        }
        Transform body = FindDeep(grinder, BodyName), auger = FindDeep(grinder, AugerName),
                  nut = FindDeep(grinder, NutName), ring = FindDeep(grinder, RingName);
        if (body == null || auger == null || nut == null || ring == null)
        {
            Debug.LogError("[MeatGrinderAutoSetup] Grinder parts are missing (default004 / Group64606 / Object005 / Object008).");
            return;
        }

        float bodyHeight = WorldVerts(body).Select(v => v.y).DefaultIfEmpty().Max() - WorldVerts(body).Select(v => v.y).DefaultIfEmpty().Min();

        // ---------- Handle pivot on the real crank axle ----------
        Mesh augerMesh = auger.GetComponent<MeshFilter>().sharedMesh;
        Vector3 ext = augerMesh.bounds.extents;
        int axisIndex = ext.x >= ext.y && ext.x >= ext.z ? 0 : (ext.y >= ext.z ? 1 : 2);
        Vector3 localAxis = axisIndex == 0 ? Vector3.right : axisIndex == 1 ? Vector3.up : Vector3.forward;
        Vector3 axleDir = auger.TransformDirection(localAxis).normalized;
        Vector3 axlePoint = auger.TransformPoint(augerMesh.bounds.center);
        Vector3 nutCenter = WorldBoundsCenter(nut);
        Vector3 pivotPos = axlePoint + axleDir * Vector3.Dot(nutCenter - axlePoint, axleDir);

        // The imported model is a prefab instance; Unity forbids moving its children, so unpack it.
        if (PrefabUtility.IsPartOfPrefabInstance(grinder.gameObject))
        {
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(grinder.gameObject);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.OutermostRoot, InteractionMode.UserAction);
            log.AppendLine($"  Unpacked prefab instance '{root.name}' so the crank can be re-parented.");
        }

        Transform handlePivot = FindDeep(grinder, "HandlePivot");
        if (handlePivot == null)
        {
            handlePivot = NewEmpty("HandlePivot", grinder);
            handlePivot.SetPositionAndRotation(pivotPos, auger.rotation);
            log.AppendLine("  Created HandlePivot on the crank axle.");
        }
        foreach (string part in CrankParts)
        {
            Transform t = FindDeep(grinder, part);
            if (t == null) { log.AppendLine($"  WARNING: crank part {part} not found."); continue; }
            if (t.parent == handlePivot) continue;
            Undo.SetTransformParent(t, handlePivot, "Parent crank to pivot");
            if (t.parent == handlePivot) log.AppendLine($"  Moved {part} under HandlePivot.");
            else log.AppendLine($"  ERROR: could not move {part} under HandlePivot.");
        }

        // ---------- Hopper opening (top rim of the body) ----------
        List<Vector3> bodyVerts = WorldVerts(body);
        float topY = bodyVerts.Max(v => v.y);
        float band = bodyHeight * 0.02f;
        List<Vector3> rim = bodyVerts.Where(v => v.y >= topY - band).ToList();
        Vector3 rimCenter = new Vector3(rim.Average(v => v.x), topY, rim.Average(v => v.z));
        float rimRadius = rim.Average(v => new Vector2(v.x - rimCenter.x, v.z - rimCenter.z).magnitude);

        Transform opening = GetOrCreate("HopperOpeningPoint", grinder);
        Undo.RecordObject(opening, "Place opening");
        opening.position = rimCenter;

        Transform inside = GetOrCreate("HopperInsidePoint", grinder);
        Undo.RecordObject(inside, "Place inside");
        inside.position = rimCenter - Vector3.up * rimRadius * 1.2f;

        // ---------- Outlet (front face of the ring, along the axle) ----------
        Vector3 ringCenter = WorldBoundsCenter(ring);
        Vector3 outDir = axleDir * Mathf.Sign(Vector3.Dot(ringCenter - axlePoint, axleDir));
        List<Vector3> ringVerts = WorldVerts(ring);
        float frontDist = ringVerts.Max(v => Vector3.Dot(v - ringCenter, outDir));
        float ringRadius = ringVerts.Average(v => Vector3.ProjectOnPlane(v - ringCenter, outDir).magnitude);
        Transform outlet = GetOrCreate("OutletPoint", grinder);
        Undo.RecordObject(outlet, "Place outlet");
        outlet.position = ringCenter + outDir * (frontDist + ringRadius * 0.25f);

        // ---------- Landing point (future bowl spot) on the table in front of the outlet ----------
        Vector3 flatOut = Vector3.ProjectOnPlane(outDir, Vector3.up).normalized;
        Vector3 above = outlet.position + flatOut * ringRadius * 3f + Vector3.up * bodyHeight;
        float surfaceY;
        Renderer rawR = rawMeat.GetComponentInChildren<Renderer>();
        if (Physics.Raycast(above, Vector3.down, out RaycastHit hit, bodyHeight * 5f, ~0, QueryTriggerInteraction.Ignore)
            && !hit.transform.IsChildOf(grinder))
        {
            surfaceY = hit.point.y;
            log.AppendLine($"  Landing surface found by raycast on '{hit.collider.name}'.");
        }
        else
        {
            surfaceY = rawR != null ? rawR.bounds.min.y : outlet.position.y - bodyHeight * 0.5f;
            log.AppendLine("  No collider under the outlet; used the raw meat's bottom height as the table height.");
        }
        Renderer groundR = groundMeat.GetComponentInChildren<Renderer>();
        float groundHalfH = groundR != null ? groundR.bounds.extents.y : 0f;
        float pivotToBottom = groundR != null ? groundMeat.position.y - groundR.bounds.min.y : groundHalfH;

        Transform landing = FindRoot("LandingPoint (future bowl)");
        if (landing == null) landing = NewEmpty("LandingPoint (future bowl)", null);
        Undo.RecordObject(landing, "Place landing");
        Vector3 landPos = new Vector3(above.x, surfaceY + pivotToBottom, above.z);
        // The outlet may face off the table: drop the meat a short way from the outlet
        // toward where the raw meat starts (it sits on the table), so it lands on the table top.
        {
            Vector3 outletFlat = new Vector3(outlet.position.x, 0f, outlet.position.z);
            Vector3 rawFlat = new Vector3(rawMeat.position.x, 0f, rawMeat.position.z);
            if (rawR != null) rawFlat = new Vector3(rawR.bounds.center.x, 0f, rawR.bounds.center.z);
            Vector3 toRaw = rawFlat - outletFlat;
            float dist = Mathf.Min(bodyHeight * 0.6f, toRaw.magnitude * 0.5f);
            Vector3 p = outletFlat + toRaw.normalized * dist;
            landPos = new Vector3(p.x, surfaceY + pivotToBottom, p.z);
            log.AppendLine("  Landing point placed just below the outlet, toward the raw meat's side of the table.");
        }
        landing.position = landPos;

        // ---------- Raw meat centring wrapper (its pivot sits at one end) ----------
        Transform rawTarget = rawMeat;
        if (rawMeat.parent != null && rawMeat.parent.name == "RawMeat (centered)") rawTarget = rawMeat.parent;
        else if (rawR != null)
        {
            Transform wrapper = NewEmpty("RawMeat (centered)", rawMeat.parent);
            wrapper.position = rawR.bounds.center;
            Undo.SetTransformParent(rawMeat, wrapper, "Wrap raw meat");
            rawTarget = wrapper;
            log.AppendLine("  Wrapped Beef_low in 'RawMeat (centered)' so it moves by its centre.");
        }

        // ---------- Sequence component ----------
        Transform seqT = FindRoot("GrindingSequence");
        if (seqT == null) seqT = NewEmpty("GrindingSequence", null);
        var seq = seqT.GetComponent<MeatGrinderSequence>();
        if (seq == null) seq = Undo.AddComponent<MeatGrinderSequence>(seqT.gameObject);

        var so = new SerializedObject(seq);
        so.FindProperty("rawMeat").objectReferenceValue = rawTarget;
        so.FindProperty("groundMeat").objectReferenceValue = groundMeat;
        so.FindProperty("grinderBody").objectReferenceValue = grinder;
        so.FindProperty("grinderHandle").objectReferenceValue = handlePivot;
        so.FindProperty("hopperOpeningPoint").objectReferenceValue = opening;
        so.FindProperty("hopperInsidePoint").objectReferenceValue = inside;
        so.FindProperty("outletPoint").objectReferenceValue = outlet;
        so.FindProperty("landingPoint").objectReferenceValue = landing;
        so.FindProperty("handleRotationAxis").enumValueIndex = axisIndex;
        // Distances scaled to the grinder's size in this scene.
        so.FindProperty("moveArcHeight").floatValue = bodyHeight * 0.35f;
        so.FindProperty("vibrationAmplitude").floatValue = bodyHeight * 0.006f;
        so.FindProperty("fallArcHeight").floatValue = bodyHeight * 0.08f;
        so.FindProperty("landingBounceHeight").floatValue = bodyHeight * 0.04f;
        so.ApplyModifiedProperties();

        Undo.CollapseUndoOperations(group);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(seqT.gameObject.scene);
        Selection.activeTransform = seqT;

        log.AppendLine($"  Grinder body height (world): {bodyHeight:0.###}");
        log.AppendLine($"  Handle axis: local {"XYZ"[axisIndex]} of HandlePivot.");
        log.AppendLine("  All fields on GrindingSequence are connected. Save the scene to keep it (Cmd+S).");
        Debug.Log(log.ToString());
    }

    [MenuItem("Tools/Meat Grinder/Play Test (enter Play mode first)")]
    public static void PlayTest()
    {
        if (!Application.isPlaying) { Debug.LogWarning("[MeatGrinderAutoSetup] Enter Play mode first."); return; }
        var seq = Object.FindAnyObjectByType<MeatGrinderSequence>();
        if (seq != null) seq.PlayGrindingAnimation();
        else Debug.LogWarning("[MeatGrinderAutoSetup] No MeatGrinderSequence in the scene.");
    }

    // ------------------------------------------------------------------ helpers
    static Transform FindRoot(string name, bool deep = false)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == name) return go.transform;
            if (deep) { Transform t = FindDeep(go.transform, name); if (t != null) return t; }
        }
        return null;
    }

    static Transform FindDeep(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    static Transform NewEmpty(string name, Transform parent)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create " + name);
        if (parent != null) go.transform.SetParent(parent, false);
        return go.transform;
    }

    static Transform GetOrCreate(string name, Transform parent)
    {
        Transform t = FindDeep(parent, name);
        return t != null ? t : NewEmpty(name, parent);
    }

    static List<Vector3> WorldVerts(Transform t)
    {
        var mf = t.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return new List<Vector3>();
        return mf.sharedMesh.vertices.Select(v => t.TransformPoint(v)).ToList();
    }

    static Vector3 WorldBoundsCenter(Transform t)
    {
        var r = t.GetComponent<Renderer>();
        return r != null ? r.bounds.center : t.position;
    }
}
#endif
