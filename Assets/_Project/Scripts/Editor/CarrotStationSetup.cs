#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;

/// <summary>
/// Connects the carrot-cutting step to what is already in the open scene:
///   • the carrot you placed (name contains "carrot") gets CarrotCutter and goes into Station_Carrot
///   • the hand's pickable knife (KnifeRig, the one with Pickable) gets CuttingKnife
///   • CamPoint_Carrot is added, and if there is a CookingSteps the step is filled in and wired.
/// Safe to run again. Menu: Tools ▸ Soup Game ▸ Build Carrot Station. Undo works (Ctrl+Z).
/// </summary>
public static class CarrotStationSetup
{
    const string StationName = "Station_Carrot";
    const string CarrotPath = "Assets/_Project/3dAssets/Models/fruitsandvegetables/fbx/carrot01.fbx";
    const string InsideMatPath = "Assets/_Project/3dAssets/Models/fruitsandvegetables/CarrotInside.mat";

    [MenuItem("Tools/Soup Game/Build Carrot Station")]
    public static void Build()
    {
        Transform carrot = FindCarrot();
        if (carrot == null) { Debug.LogError("[CarrotStation] Put a carrot in the scene first (an object whose name contains 'carrot')."); return; }
        var knifePickable = FindKnifePickable();
        if (knifePickable == null) { Debug.LogError("[CarrotStation] No pickable knife found (an object with Pickable whose name contains 'knife', like KnifeRig)."); return; }

        // the cutter slices the mesh at runtime → the carrot FBX must be readable
        if (AssetImporter.GetAtPath(CarrotPath) is ModelImporter imp && !imp.isReadable)
        {
            imp.isReadable = true;
            imp.SaveAndReimport();
        }

        Undo.SetCurrentGroupName("Build Carrot Station");
        int group = Undo.GetCurrentGroup();

        // ---------------------------------------------------------------- station
        Bounds cb = WorldBounds(carrot);
        var stationGo = GameObject.Find(StationName);
        if (!stationGo)
        {
            stationGo = new GameObject(StationName);
            Undo.RegisterCreatedObjectUndo(stationGo, "Create station");
            stationGo.transform.position = new Vector3(cb.center.x, cb.min.y, cb.center.z);
        }
        Transform station = stationGo.transform;
        if (carrot.parent != station) Undo.SetTransformParent(carrot, station, "Move carrot into station");

        // the knife made by the first version of this tool is no longer needed (the hand uses KnifeRig)
        var oldKnife = station.Find("Knife");
        if (oldKnife) Undo.DestroyObjectImmediate(oldKnife.gameObject);

        // ---------------------------------------------------------------- carrot
        var mf = carrot.GetComponentInChildren<MeshFilter>();
        var cutter = mf.GetComponent<CarrotCutter>();
        if (!cutter) cutter = Undo.AddComponent<CarrotCutter>(mf.gameObject);
        Undo.RecordObject(cutter, "Set up CarrotCutter");
        if (!cutter.insideMaterial) cutter.insideMaterial = InsideMaterial();        EditorUtility.SetDirty(cutter);

        // the hand can pick the carrot up too (same Pickable as the knife: collider + pickables layer)
        if (!carrot.GetComponentInChildren<Collider>())
        {
            var box = Undo.AddComponent<BoxCollider>(mf.gameObject);
            box.center = mf.sharedMesh.bounds.center;
            box.size = mf.sharedMesh.bounds.size;
        }
        if (!carrot.GetComponent<_Project.Scripts.Player.Pickable>())
            Undo.AddComponent<_Project.Scripts.Player.Pickable>(carrot.gameObject); // adds a Rigidbody too
        int pickLayer = LayerMask.NameToLayer("pickables");
        if (pickLayer >= 0 && carrot.gameObject.layer != pickLayer)
        {
            Undo.RecordObject(carrot.gameObject, "Carrot layer");
            carrot.gameObject.layer = pickLayer;
            foreach (var c in carrot.GetComponentsInChildren<Collider>(true)) { Undo.RecordObject(c.gameObject, "Carrot layer"); c.gameObject.layer = pickLayer; }
        }

        // ---------------------------------------------------------------- knife
        if (!knifePickable.GetComponent<CuttingKnife>()) Undo.AddComponent<CuttingKnife>(knifePickable.gameObject);

        // ---------------------------------------------------------------- camera point
        Transform camPoint = station.Find("CamPoint_Carrot");
        if (!camPoint)
        {
            camPoint = new GameObject("CamPoint_Carrot").transform;
            Undo.RegisterCreatedObjectUndo(camPoint.gameObject, "Create cam point");
            camPoint.SetParent(station, false);
            float d = Mathf.Max(cb.size.x, cb.size.z) * 2.2f;
            Vector3 top = new Vector3(cb.center.x, cb.min.y, cb.center.z);
            camPoint.position = top + Vector3.back * d * 0.6f + Vector3.up * d * 0.9f;
            camPoint.LookAt(top);
        }

        WireCookingSteps(stationGo, camPoint, cutter);

        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = stationGo;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(stationGo.scene);
        Debug.Log($"[CarrotStation] Done: '{carrot.name}' has CarrotCutter, '{knifePickable.name}' has CuttingKnife. " +
                  "Play: pick up the knife with the hand, then click over the carrot to chop (click elsewhere drops it).");
    }

    // ==================================================================== helpers

    static Transform FindCarrot()
    {
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (!t.name.ToLowerInvariant().Contains("carrot") || t.name.Contains("Piece") || t.name.EndsWith("_Carrot")) continue;
            if (t.parent && t.parent.name != StationName && t.parent.name.ToLowerInvariant().Contains("carrot")) continue; // want the top carrot object
            if (t.GetComponentInChildren<MeshFilter>()) return t;
        }
        return null;
    }

    static Component FindKnifePickable()
    {
        foreach (var p in Object.FindObjectsByType<_Project.Scripts.Player.Pickable>(FindObjectsInactive.Include))
            if (p.name.ToLowerInvariant().Contains("knife")) return p;
        return null;
    }

    static Bounds WorldBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Material InsideMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(InsideMatPath);
        if (mat) return mat;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) return null;
        mat = new Material(sh) { name = "CarrotInside" };
        mat.SetColor("_BaseColor", new Color(1f, 0.66f, 0.3f));
        AssetDatabase.CreateAsset(mat, InsideMatPath);
        return mat;
    }

    static void WireCookingSteps(GameObject station, Transform camPoint, CarrotCutter cutter)
    {
        var steps = Object.FindAnyObjectByType<CookingSteps>(FindObjectsInactive.Include);
        if (!steps)
        {
            Debug.Log("[CarrotStation] No CookingSteps in this scene yet, so the step isn't wired. Run this again after adding GameManager.");
            return;
        }

        Undo.RecordObject(steps, "Add carrot step");
        var list = new System.Collections.Generic.List<CookingSteps.Step>(steps.steps ?? new CookingSteps.Step[0]);
        var step = list.Find(s => s != null && s.name.ToLowerInvariant().Contains("carrot"));
        if (step == null)
        {
            step = new CookingSteps.Step { name = "Cut the carrot" };
            list.Insert(Mathf.Min(1, list.Count), step); // after peeling the potato
        }
        step.station = station;
        step.cameraPoint = camPoint;
        steps.steps = list.ToArray();
        EditorUtility.SetDirty(steps);

        bool wired = false;
        for (int i = 0; i < cutter.onFinished.GetPersistentEventCount(); i++)
            if (cutter.onFinished.GetPersistentTarget(i) == steps) wired = true;
        if (!wired)
        {
            Undo.RecordObject(cutter, "Wire On Finished");
            UnityEventTools.AddVoidPersistentListener(cutter.onFinished, steps.CompleteCurrentStep);
            EditorUtility.SetDirty(cutter);
        }
    }
}
#endif
