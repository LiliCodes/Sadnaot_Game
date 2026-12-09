#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// Read-only: writes camera / table / grinder measurements to a hidden text file next to this script.
public static class MeatGrinderSceneInfo
{
    [MenuItem("Tools/Meat Grinder/Log Scene Info")]
    public static void Run()
    {
        var sb = new StringBuilder();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        sb.AppendLine("SCENE " + scene.name);

        foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            sb.AppendLine($"CAMERA path={Path(c.transform)} active={c.gameObject.activeInHierarchy} enabled={c.enabled} tag={c.tag} main={(Camera.main == c)}");
            sb.AppendLine($"  pos={V(c.transform.position)} euler={V(c.transform.eulerAngles)} fwd={V(c.transform.forward)} up={V(c.transform.up)}");
            sb.AppendLine($"  ortho={c.orthographic} fov={c.fieldOfView} orthoSize={c.orthographicSize} near={c.nearClipPlane} far={c.farClipPlane} aspect={c.aspect} rect={c.rect} depth={c.depth} target={c.targetTexture}");
            sb.AppendLine($"  pixel={c.pixelWidth}x{c.pixelHeight} usePhysical={c.usePhysicalProperties}");
        }
        Vector2 gv = Handles.GetMainGameViewSize();
        sb.AppendLine($"GAMEVIEW size={gv.x}x{gv.y}");

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            sb.AppendLine($"ROOT {root.name} active={root.activeSelf} pos={V(root.transform.position)} euler={V(root.transform.eulerAngles)} scale={V(root.transform.lossyScale)} prefab={PrefabUtility.IsPartOfPrefabInstance(root)}");
            Dump(sb, root.transform, 1, root.name == "meatGrider_assebmle" || root.name == "Table" || root.name == "Player" || root.name.StartsWith("RawMeat") || root.name == "cutting_board1" || root.name == "groundbeef" || root.name.StartsWith("LandingPoint"));
        }
        string outPath = System.IO.Path.Combine(Application.dataPath, "_Project/3dAssets/meat grinder/Editor/.sceneinfo.txt");
        File.WriteAllText(outPath, sb.ToString());
        Debug.Log("[MeatGrinderSceneInfo] written " + outPath);
    }

    static void Dump(StringBuilder sb, Transform t, int depth, bool detail)
    {
        if (!detail && depth > 1) return;
        string ind = new string(' ', depth * 2);
        var comps = t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name);
        var r = t.GetComponent<Renderer>();
        var col = t.GetComponent<Collider>();
        sb.AppendLine($"{ind}{t.name} active={t.gameObject.activeSelf} lpos={V(t.localPosition)} pos={V(t.position)} euler={V(t.eulerAngles)} lscale={V(t.localScale)} comps=[{string.Join(",", comps)}]"
            + (r != null ? $" rbounds min={V(r.bounds.min)} max={V(r.bounds.max)} renabled={r.enabled}" : "")
            + (col != null ? $" cbounds min={V(col.bounds.min)} max={V(col.bounds.max)} trig={col.isTrigger}" : ""));
        if (!detail) return;
        foreach (Transform ch in t) Dump(sb, ch, depth + 1, detail);
    }

    static string V(Vector3 v) => $"({v.x:0.####},{v.y:0.####},{v.z:0.####})";
    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
}
#endif
