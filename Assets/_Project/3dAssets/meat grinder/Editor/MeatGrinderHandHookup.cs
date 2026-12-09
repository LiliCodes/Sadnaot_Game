#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// One-time: makes the raw meat detectable by the hand and adds GrinderInteractTrigger.
public static class MeatGrinderHandHookup
{
    [MenuItem("Tools/Meat Grinder/Connect Hand To Grinder")]
    public static void Run()
    {
        var rep = new StringBuilder("[HandHookup v1]\n");
        Undo.SetCurrentGroupName("Connect Hand To Grinder");
        int group = Undo.GetCurrentGroup();

        HandActions hand = Object.FindAnyObjectByType<HandActions>(FindObjectsInactive.Include);
        MeatGrinderSequence seq = Object.FindAnyObjectByType<MeatGrinderSequence>(FindObjectsInactive.Include);
        Transform raw = null;
        foreach (GameObject go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (go.name == "RawMeat (centered)") raw = go.transform;
        if (hand == null || seq == null || raw == null) { Debug.LogError("[HandHookup] Missing HandActions, MeatGrinderSequence or RawMeat (centered)."); return; }

        // Pickables layer = first layer in the hand's mask.
        var so = new SerializedObject(hand);
        int mask = so.FindProperty("pickables").intValue;
        int layer = -1;
        for (int i = 0; i < 32; i++) if ((mask & (1 << i)) != 0) { layer = i; break; }
        if (layer < 0) { Debug.LogError("[HandHookup] HandActions 'Pickables' mask is empty."); return; }
        rep.AppendLine($"pickables mask={mask} -> layer {layer} '{LayerMask.LayerToName(layer)}'");

        Undo.RecordObject(raw.gameObject, "Set raw meat layer");
        raw.gameObject.layer = layer;

        // Box collider fitted to the meat mesh.
        var box = raw.GetComponent<BoxCollider>();
        if (box == null) box = Undo.AddComponent<BoxCollider>(raw.gameObject);
        Renderer r = raw.GetComponentInChildren<Renderer>();
        Undo.RecordObject(box, "Fit collider");
        box.isTrigger = false;
        box.enabled = true;
        box.center = raw.InverseTransformPoint(r.bounds.center);
        Vector3 s = raw.lossyScale;
        box.size = new Vector3(r.bounds.size.x / s.x, r.bounds.size.y / s.y, r.bounds.size.z / s.z) + Vector3.one * 0.1f;
        rep.AppendLine($"collider center={box.center} size={box.size}");

        var trig = seq.GetComponent<GrinderInteractTrigger>();
        if (trig == null) trig = Undo.AddComponent<GrinderInteractTrigger>(seq.gameObject);
        var tso = new SerializedObject(trig);
        tso.FindProperty("hand").objectReferenceValue = hand;
        tso.FindProperty("sequence").objectReferenceValue = seq;
        tso.FindProperty("target").objectReferenceValue = box;
        tso.ApplyModifiedProperties();
        rep.AppendLine($"trigger on '{seq.name}' -> hand '{hand.name}', target '{raw.name}'");

        var hso = new SerializedObject(hand);
        rep.AppendLine($"hand interact assigned={hso.FindProperty("interact").objectReferenceValue != null} rayDistance={hso.FindProperty("rayCastDistance").floatValue}");

        Undo.CollapseUndoOperations(group);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(raw.gameObject.scene);
        File.WriteAllText(Path.Combine(Application.dataPath, "_Project/3dAssets/meat grinder/Editor/.hookup_report.txt"), rep.ToString());
        Debug.Log(rep.ToString());
    }
}
#endif
