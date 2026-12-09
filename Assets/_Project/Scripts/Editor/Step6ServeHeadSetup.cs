#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds and wires the Serve Soup into Child's Head station as the FINAL step in the open scene:
///   • Reuses existing step5Serve / Step6Serve station and Head model if present
///   • Instantiates Cauldron + SoupSurface (SoupPot), WoodenSpoon (Ladle + LadleSoup), and Head.fbx (with animation)
///   • Auto-fits all models to the table surface using real Renderer bounds
///   • Assigns the embedded AnimationClip ("Scene") from Head.fbx to ServeSoup (0..0.5 opens lid, 0.5..1 fills soup)
///   • Wires the serve station as the LAST step in GameManager → CookingSteps.steps
///   • Wires ServeSoup.onFinished → CookingSteps.CompleteCurrentStep
/// Safe to re-run anytime. Menu: Tools ▸ Soup Game ▸ Build & Wire Step 6 Serve Head
/// </summary>
public static class Step6ServeHeadSetup
{
    const string PrimaryStationName  = "step5Serve";
    const string FallbackStationName = "Step6Serve";
    const string Step5StationName    = "Step5Sauces";

    const float TableTopY = -2.8241f;

    const string CauldronAssetPath     = "Assets/_Project/3dAssets/Cauldron/source/cauldron.blend";
    const string SpoonAssetPath        = "Assets/_Project/3dAssets/WoodenSpoon/source/spoon.fbx";
    const string HeadAssetPathPrimary  = "Assets/_Project/3dAssets/SoupCauldron/Head.fbx";
    const string HeadAssetPathFallback = "Assets/_Project/3dAssets/Head/Head.fbx";

    const string CauldronMatPath   = "Assets/_Project/3dAssets/Cauldron/Cauldron.mat";
    const string SoupMatPath       = "Assets/_Project/3dAssets/Cauldron/SoupLiquid.mat";
    const string SpoonMatPath      = "Assets/_Project/3dAssets/WoodenSpoon/WoodenSpoon.mat";

    const string BoilingClipPath   = "Assets/_Project/sounds/360717__jofae__boiling-food.mp3";
    const string DripClipPath      = "Assets/_Project/sounds/128185__leonproductions__soup-dripping-into-pot.wav";
    const string PourClipPath      = "Assets/_Project/sounds/freesound_community-water-pouring-98795.mp3";
    const string DrinkClipPath     = "Assets/_Project/sounds/872129__levi_cunha__having-soup-tomando-sopa-ii.wav";

    [MenuItem("Tools/Soup Game/Build & Wire Step 6 Serve Head")]
    public static void BuildAndWire()
    {
        Undo.SetCurrentGroupName("Build & Wire Serve Soup Step");
        int group = Undo.GetCurrentGroup();

        // 1. Find existing serve station (step5Serve or Step6Serve, including inactive) or create it
        var station = FindSceneObject(PrimaryStationName) ?? FindSceneObject(FallbackStationName);
        if (!station)
        {
            station = new GameObject(PrimaryStationName);
            Undo.RegisterCreatedObjectUndo(station, "Create step5Serve");
            station.transform.position = new Vector3(-4.25482f, -2.41415f, -23.8616f);
        }
        Transform root = station.transform;
        bool wasActive = station.activeSelf;
        station.SetActive(true); // active briefly so Renderer.bounds are valid

        var cauldronMat = AssetDatabase.LoadAssetAtPath<Material>(CauldronMatPath);
        var soupMat     = AssetDatabase.LoadAssetAtPath<Material>(SoupMatPath);
        var spoonMat    = AssetDatabase.LoadAssetAtPath<Material>(SpoonMatPath);

        string headPath = AssetDatabase.LoadAssetAtPath<GameObject>(HeadAssetPathPrimary)
            ? HeadAssetPathPrimary
            : HeadAssetPathFallback;

        // 2. Cauldron on the left side of the camera's table center (cam center X ≈ 1.88, Z ≈ -22.9)
        Transform cauldron = EnsureModelChild(root, "Cauldron", CauldronAssetPath, PrimitiveType.Cylinder);
        ApplyMaterial(cauldron, cauldronMat);
        FitToMaxSize(cauldron, 3.6f);
        SitOnY(cauldron, TableTopY);
        CenterXZ(cauldron, -0.5f, -22.9f);
        Bounds cauldronBounds = WorldBounds(cauldron);

        // 3. SoupSurface inside cauldron (SoupPot, pre-filled with finished stew color)
        Transform soupDisc = root.Find("SoupSurface");
        if (!soupDisc)
        {
            var discGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            discGo.name = "SoupSurface";
            Object.DestroyImmediate(discGo.GetComponent<Collider>());
            Undo.RegisterCreatedObjectUndo(discGo, "Create SoupSurface");
            discGo.transform.SetParent(root, false);
            soupDisc = discGo.transform;
        }
        ApplyMaterial(soupDisc, soupMat);
        Undo.RecordObject(soupDisc, "Fit SoupSurface");
        float diameter = Mathf.Max(cauldronBounds.size.x, cauldronBounds.size.z) * 0.78f;
        soupDisc.position = new Vector3(
            cauldronBounds.center.x,
            Mathf.Lerp(cauldronBounds.min.y, cauldronBounds.max.y, 0.72f),
            cauldronBounds.center.z);
        soupDisc.localScale = new Vector3(diameter, 0.05f, diameter);

        var soupPot = soupDisc.GetComponent<SoupPot>();
        if (!soupPot) soupPot = Undo.AddComponent<SoupPot>(soupDisc.gameObject);
        Undo.RecordObject(soupPot, "Configure SoupPot");
        soupPot.startLevel = 0.85f;
        soupPot.emptyDepth = cauldronBounds.size.y * 0.35f;
        soupPot.bottomScale = 0.85f;
        soupPot.startColor = new Color(0.36f, 0.19f, 0.09f, 1f);
        soupPot.bubbleRate = 5f;
        soupPot.bubbleSize = diameter * 0.05f;
        soupPot.bubblingLoopSound = AssetDatabase.LoadAssetAtPath<AudioClip>(BoilingClipPath);
        soupPot.bubblingVolume = 0.45f;
        EditorUtility.SetDirty(soupPot);

        // 4. Child's Head (reuse existing "Head" or "ChildHead" child) on the right side
        Transform head = root.Find("Head") ?? root.Find("ChildHead") ?? EnsureModelChild(root, "Head", headPath, PrimitiveType.Sphere);
        FitToMaxSize(head, 3.2f);
        SitOnY(head, TableTopY);
        CenterXZ(head, 4.4f, -22.9f);
        Bounds headBounds = WorldBounds(head);

        Animator headAnimator = head.GetComponentInChildren<Animator>(true);
        if (!headAnimator) headAnimator = Undo.AddComponent<Animator>(head.gameObject);
        Undo.RecordObject(headAnimator, "Configure Head Animator");
        headAnimator.applyRootMotion = false;
        EditorUtility.SetDirty(headAnimator);

        AnimationClip headClip = FindEmbeddedClip(headPath) ?? FindEmbeddedClip(HeadAssetPathFallback);
        if (!headClip)
            Debug.LogWarning($"[Step6Setup] No AnimationClip found inside '{headPath}'. Make sure Import Animation is enabled on Head.fbx.");

        // 5. Ladle (WoodenSpoon) sitting in front between cauldron and head
        Transform ladle = EnsureModelChild(root, "Ladle", SpoonAssetPath, PrimitiveType.Capsule);
        ApplyMaterial(ladle, spoonMat);
        FitToMaxSize(ladle, 3.0f);
        SitOnY(ladle, TableTopY + 0.08f);
        CenterXZ(ladle, 1.95f, -25.4f);
        Bounds ladleBounds = WorldBounds(ladle);

        // Small soup indicator inside the ladle
        Transform ladleSoupT = ladle.Find("LadleSoup");
        if (!ladleSoupT)
        {
            var ls = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ls.name = "LadleSoup";
            Object.DestroyImmediate(ls.GetComponent<Collider>());
            Undo.RegisterCreatedObjectUndo(ls, "Create LadleSoup");
            ls.transform.SetParent(ladle, true);
            ladleSoupT = ls.transform;
        }
        ApplyMaterial(ladleSoupT, soupMat);
        Undo.RecordObject(ladleSoupT, "Fit LadleSoup");
        ladleSoupT.position = new Vector3(ladleBounds.center.x, ladleBounds.max.y + 0.02f, ladleBounds.center.z);
        Vector3 pScale = ladle.lossyScale;
        const float soupIndicatorSize = 0.45f;
        ladleSoupT.localScale = new Vector3(
            soupIndicatorSize / Mathf.Max(1e-4f, pScale.x),
            soupIndicatorSize * 0.25f / Mathf.Max(1e-4f, pScale.y),
            soupIndicatorSize / Mathf.Max(1e-4f, pScale.z));
        Renderer ladleSoupRenderer = ladleSoupT.GetComponent<Renderer>();

        // 6. ServeSoup component on serve station
        var serve = station.GetComponent<ServeSoup>();
        if (!serve) serve = Undo.AddComponent<ServeSoup>(station);
        Undo.RecordObject(serve, "Configure ServeSoup");
        serve.cam = Camera.main;
        serve.soup = soupPot;
        serve.ladle = ladle;
        serve.ladleSoup = ladleSoupRenderer;
        serve.ladleRotationOffset = Vector3.zero;
        serve.ladleHover = cauldronBounds.size.y * 0.45f + 0.5f;
        serve.skullBowl = head;
        serve.skullRadius = Mathf.Max(2.2f, Mathf.Max(headBounds.extents.x, headBounds.extents.z) * 1.4f);
        serve.skullSoup = null;
        serve.headAnimator = headAnimator;
        serve.headAnimClip = headClip;
        serve.lidOpenNormalizedTime = 0.5f;
        serve.lidOpenDuration = 1.0f;
        serve.headFillDuration = 0.65f;
        serve.ladlesNeeded = 2;
        serve.scoopAmount = 0.14f;
        serve.hideAtEnd = new[] { cauldron.gameObject, soupDisc.gameObject };
        serve.showAtEnd = System.Array.Empty<GameObject>();
        serve.scoopSound = AssetDatabase.LoadAssetAtPath<AudioClip>(DripClipPath);
        serve.pourSound  = AssetDatabase.LoadAssetAtPath<AudioClip>(PourClipPath);
        EditorUtility.SetDirty(serve);

        // 7. Wire into CookingSteps (GameManager) as the LAST step
        WireCookingSteps(station, serve);

        station.SetActive(wasActive);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = station;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(station.scene);
        Debug.Log($"[Step6Setup] Built & wired {station.name} (Cauldron, SoupSurface, Ladle, Head + clip '{(headClip ? headClip.name : "NONE")}') as the LAST step in CookingSteps! Press Ctrl+S to save.");
    }

    static GameObject FindSceneObject(string name)
    {
        var scene = SceneManager.GetActiveScene();
        foreach (var rootGo in scene.GetRootGameObjects())
        {
            if (rootGo.name == name) return rootGo;
            foreach (var t in rootGo.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t.gameObject;
        }
        return null;
    }

    static AnimationClip FindEmbeddedClip(string assetPath)
    {
        foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
        {
            if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        }
        return null;
    }

    static Transform EnsureModelChild(Transform parent, string childName, string assetPath, PrimitiveType fallbackPrimitive)
    {
        Transform existing = parent.Find(childName);
        if (existing) return existing;

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        GameObject go;
        if (prefab && prefab.GetComponentInChildren<Renderer>(true) != null)
        {
            go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = childName;
            Undo.RegisterCreatedObjectUndo(go, "Instantiate " + childName);
        }
        else
        {
            Debug.LogWarning($"[Step6Setup] Asset '{assetPath}' had no Renderer; using primitive fallback for '{childName}'.");
            go = GameObject.CreatePrimitive(fallbackPrimitive);
            go.name = childName;
            go.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(go, "Create fallback " + childName);
        }
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    static void WireCookingSteps(GameObject station, ServeSoup serve)
    {
        var steps = Object.FindAnyObjectByType<CookingSteps>(FindObjectsInactive.Include);
        if (!steps)
        {
            Debug.LogError("[Step6Setup] No CookingSteps found in scene!");
            return;
        }

        Undo.RecordObject(steps, "Wire ServeSoup as last step in CookingSteps");
        var list = new List<CookingSteps.Step>(steps.steps ?? System.Array.Empty<CookingSteps.Step>());

        // If Step5Sauces is populated with SauceAndStir, ensure it precedes the serve step
        GameObject step5Go = FindSceneObject(Step5StationName);
        if (step5Go != null && step5Go.GetComponent<SauceAndStir>() != null)
        {
            bool hasStep5 = list.Exists(s => s != null && (s.station == step5Go ||
                s.name.ToLowerInvariant().Contains("soup") || s.name.ToLowerInvariant().Contains("sauce")));
            if (!hasStep5)
                list.Add(new CookingSteps.Step { name = "Step5MixSoup", station = step5Go });
        }

        // Remove any prior serve entry so we can guarantee it sits at the VERY END
        CookingSteps.Step serveStep = list.Find(s => s != null && (s.station == station || s.name.ToLowerInvariant().Contains("serve")));
        if (serveStep != null) list.Remove(serveStep);
        else serveStep = new CookingSteps.Step();

        serveStep.name = "Step5Serve";
        serveStep.station = station;
        serveStep.cameraPoint = null;
        list.Add(serveStep); // always last!

        steps.steps = list.ToArray();
        if (steps.finalSound == null)
            steps.finalSound = AssetDatabase.LoadAssetAtPath<AudioClip>(DrinkClipPath);
        EditorUtility.SetDirty(steps);

        bool wired = false;
        for (int i = 0; i < serve.onFinished.GetPersistentEventCount(); i++)
            if (serve.onFinished.GetPersistentTarget(i) == steps) wired = true;
        if (!wired)
        {
            Undo.RecordObject(serve, "Wire ServeSoup.onFinished");
            UnityEventTools.AddVoidPersistentListener(serve.onFinished, steps.CompleteCurrentStep);
            EditorUtility.SetDirty(serve);
        }
    }

    static void ApplyMaterial(Transform t, Material mat)
    {
        if (!t || !mat) return;
        foreach (var r in t.GetComponentsInChildren<Renderer>(true))
        {
            Undo.RecordObject(r, "Apply Material");
            var mats = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
            EditorUtility.SetDirty(r);
        }
    }

    static void FitToMaxSize(Transform t, float targetMaxDim)
    {
        Bounds b = WorldBounds(t);
        float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (maxDim < 1e-5f) return;
        Undo.RecordObject(t, "Fit Scale");
        t.localScale *= targetMaxDim / maxDim;
    }

    static void SitOnY(Transform t, float y)
    {
        Bounds b = WorldBounds(t);
        Undo.RecordObject(t, "Sit On Y");
        t.position += Vector3.up * (y - b.min.y);
    }

    static void CenterXZ(Transform t, float x, float z)
    {
        Bounds b = WorldBounds(t);
        Undo.RecordObject(t, "Center XZ");
        t.position += new Vector3(x - b.center.x, 0f, z - b.center.z);
    }

    static Bounds WorldBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(t.position, Vector3.one);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }
}
#endif
