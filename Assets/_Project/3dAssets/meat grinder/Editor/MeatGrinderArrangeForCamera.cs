#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// Moves ONLY the grinder, the two meat objects and the landing point so the whole grinding
/// action fits the existing (orthographic, top-down) Main Camera. The camera is only read.
/// Undoable. Writes a verification report next to this script (.arrange_report.txt).
public static class MeatGrinderArrangeForCamera
{
    // Measured in BaseScene: table top surface (Table renderer bounds max Y).
    const float TableTopY = -2.8241f;

    // Grinder: outlet faces the bottom of the screen, crank turns in the free strip at the top.
    // Y raised so the wide base plate (file Y -9.1153 * scale) rests exactly on the table top.
    const float GrinderYaw = 180f;
    static readonly Vector2 GrinderXZ = new Vector2(-0.6f, -23.12f);

    static readonly Vector2 RawMeatXZ = new Vector2(5.0f, -22.6f);   // right of the hopper, clear of crank & hand
    static readonly Vector2 LandingXZ = new Vector2(5.0f, -25.3f);   // clear spot for the future bowl

    [MenuItem("Tools/Meat Grinder/Arrange For Game Camera")]
    public static void Run()
    {
        var rep = new StringBuilder("[Arrange v1]\n");
        Undo.SetCurrentGroupName("Arrange Meat Grinder For Game Camera");
        int group = Undo.GetCurrentGroup();

        Transform grinder = Root("meatGrider_assebmle");
        Transform raw = Root("RawMeat (centered)");
        Transform ground = Root("groundbeef");
        Transform landing = Root("LandingPoint (future bowl)");
        Camera cam = Camera.main;
        if (grinder == null || raw == null || ground == null || landing == null || cam == null)
        { Debug.LogError("[Arrange] Missing object(s) or Main Camera."); return; }

        // --- Grinder: rotate about Y and place so the base plate sits on the table.
        float scale = grinder.lossyScale.y;
        float baseFileY = -9.1153f; // bottom of the base plate in model space (from the OBJ)
        Undo.RecordObject(grinder, "Move grinder");
        grinder.rotation = Quaternion.Euler(0f, GrinderYaw, 0f);
        grinder.position = new Vector3(GrinderXZ.x, TableTopY - baseFileY * scale, GrinderXZ.y);
        rep.AppendLine($"grinder pos={grinder.position} yaw={GrinderYaw}");

        // --- Raw meat: bottom on the table top.
        Renderer rawR = raw.GetComponentInChildren<Renderer>();
        Undo.RecordObject(raw, "Move raw meat");
        raw.position = new Vector3(RawMeatXZ.x, raw.position.y, RawMeatXZ.y);
        raw.position += Vector3.up * (TableTopY - rawR.bounds.min.y);
        rep.AppendLine($"raw meat pos={raw.position} bottomY={rawR.bounds.min.y}");

        // --- Landing point & ground meat (ground meat shown resting where it will land).
        Renderer gR = ground.GetComponentInChildren<Renderer>();
        Undo.RecordObject(ground, "Move ground meat");
        ground.position = new Vector3(LandingXZ.x, ground.position.y, LandingXZ.y);
        ground.position += Vector3.up * (TableTopY - gR.bounds.min.y);
        Undo.RecordObject(landing, "Move landing point");
        landing.position = ground.position;
        rep.AppendLine($"landing/ground pos={landing.position} groundBottomY={gR.bounds.min.y}");

        // --- Verify against the camera (current Game view aspect AND 16:9).
        Transform pivot = Deep(grinder, "HandlePivot");
        var boxes = new List<(string, Bounds)>();
        Quaternion pr = pivot.localRotation;
        for (int a = 0; a < 360; a += 15)
        {
            pivot.localRotation = pr * Quaternion.AngleAxis(a, Vector3.forward);
            foreach (Renderer r in grinder.GetComponentsInChildren<Renderer>()) boxes.Add(($"grinder/{r.name}@{a}", r.bounds));
        }
        pivot.localRotation = pr;
        boxes.Add(("rawMeat", rawR.bounds));
        boxes.Add(("groundMeat", gR.bounds));
        boxes.Add(("bowlSpot r1.2", new Bounds(landing.position, new Vector3(2.4f, 0.1f, 2.4f))));

        Bounds hand = Union(Root("Player").GetComponentsInChildren<Renderer>().Select(r => r.bounds));
        Bounds board = Root("cutting_board1").GetComponent<Renderer>().bounds;
        foreach (float aspect in new[] { cam.aspect, 16f / 9f })
        {
            float hw = cam.orthographicSize * aspect, hh = cam.orthographicSize;
            float minX = cam.transform.position.x - hw, maxX = cam.transform.position.x + hw;
            float minZ = cam.transform.position.z - hh, maxZ = cam.transform.position.z + hh;
            float worst = float.MaxValue; string worstName = "";
            foreach (var (n, b) in boxes)
            {
                float m = Mathf.Min(b.min.x - minX, maxX - b.max.x, b.min.z - minZ, maxZ - b.max.z);
                if (m < worst) { worst = m; worstName = n; }
            }
            rep.AppendLine($"aspect {aspect:0.###}: view x[{minX:0.##},{maxX:0.##}] z[{minZ:0.##},{maxZ:0.##}] smallest margin {worst:0.###} ({worstName}) {(worst >= 0 ? "ALL INSIDE" : "OUTSIDE!")}");
        }
        string[] check = { "rawMeat", "groundMeat", "bowlSpot r1.2" };
        foreach (var (n, b) in boxes.Where(x => check.Contains(x.Item1) || x.Item1.StartsWith("grinder/default004")))
        {
            bool hitHand = Overlap2D(b, hand), hitBoard = Overlap2D(b, board);
            if (hitHand || hitBoard) rep.AppendLine($"OVERLAP {n}: hand={hitHand} board={hitBoard}");
        }
        rep.AppendLine($"hand bounds {hand.min}..{hand.max}");
        rep.AppendLine($"camera untouched: pos={cam.transform.position} euler={cam.transform.eulerAngles} ortho={cam.orthographic} size={cam.orthographicSize} fov={cam.fieldOfView}");

        Undo.CollapseUndoOperations(group);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(grinder.gameObject.scene);
        File.WriteAllText(Path.Combine(Application.dataPath, "_Project/3dAssets/meat grinder/Editor/.arrange_report.txt"), rep.ToString());
        Debug.Log(rep.ToString());
    }

    static bool Overlap2D(Bounds a, Bounds b) =>
        a.min.x < b.max.x && a.max.x > b.min.x && a.min.z < b.max.z && a.max.z > b.min.z;

    static Bounds Union(IEnumerable<Bounds> all)
    {
        bool first = true; Bounds u = default;
        foreach (var b in all) { if (first) { u = b; first = false; } else u.Encapsulate(b); }
        return u;
    }

    static Transform Root(string name)
    {
        foreach (GameObject go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name == name) return go.transform;
        return null;
    }

    static Transform Deep(Transform root, string name) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
}
#endif
