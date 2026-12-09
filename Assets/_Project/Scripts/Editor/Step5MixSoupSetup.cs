#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;

/// <summary>
/// Builds and wires the entire Step 5 (Mix Soup) station live inside the open scene:
///   • Instantiates Cauldron, SoupSurface (SoupPot), SeasoningShaker (Salt_And_Paper_LP), WoodenSpoon (spoon)
///   • Applies URP materials and auto-fits every model to table scale using real Renderer bounds
///   • Adds & wires SauceAndStir (sounds, soup, shaker, spoon, onFinished → CookingSteps.CompleteCurrentStep)
///   • Adds Step5MixSoup into GameManager → CookingSteps.steps (right after Step4MeatGrinder)
/// Safe to re-run anytime. Menu: Tools ▸ Soup Game ▸ Build & Wire Step 5 Mix Soup
/// </summary>
public static class Step5MixSoupSetup
{
    const string StationName = "Step5Sauces";

    const string CauldronAssetPath = "Assets/_Project/3dAssets/Cauldron/source/cauldron.blend";
    const string SpoonAssetPath    = "Assets/_Project/3dAssets/WoodenSpoon/source/spoon.fbx";
    const string ShakerAssetPath   = "Assets/_Project/3dAssets/SaltAndPepper/source/Salt_And_Paper_LP.fbx";

    const string CauldronMatPath   = "Assets/_Project/3dAssets/Cauldron/Cauldron.mat";
    const string SoupMatPath       = "Assets/_Project/3dAssets/Cauldron/SoupLiquid.mat";
    const string SpoonMatPath      = "Assets/_Project/3dAssets/WoodenSpoon/WoodenSpoon.mat";
    const string SaltMatPath       = "Assets/_Project/3dAssets/SaltAndPepper/SaltAndPepper.mat";

    const string BoilingClipPath   = "Assets/_Project/sounds/360717__jofae__boiling-food.mp3";
    const string DripClipPath      = "Assets/_Project/sounds/128185__leonproductions__soup-dripping-into-pot.wav";
    const string PourClipPath      = "Assets/_Project/sounds/freesound_community-water-pouring-98795.mp3";
    const string StirClipPath      = "Assets/_Project/sounds/872129__levi_cunha__having-soup-tomando-sopa-ii.wav";

    [MenuItem("Tools/Soup Game/Build & Wire Step 5 Mix Soup")]
    public static void BuildAndWire()
    {
        Undo.SetCurrentGroupName("Build & Wire Step 5 Mix Soup");
        int group = Undo.GetCurrentGroup();

        // 1. Find or create Step5Sauces station at the table center
        var station = GameObject.Find(StationName);
        if (!station)
        {
            station = new GameObject(StationName);
            Undo.RegisterCreatedObjectUndo(station, "Create Step5Sauces");
            station.transform.position = new Vector3(-4.25482f, -2.41414f, -23.8616f);
        }
        Transform root = station.transform;
        bool wasActive = station.activeSelf;
        station.SetActive(true); // active briefly so Renderer.bounds are valid

        var cauldronMat = AssetDatabase.LoadAssetAtPath<Material>(CauldronMatPath);
        var soupMat     = AssetDatabase.LoadAssetAtPath<Material>(SoupMatPath);
        var spoonMat    = AssetDatabase.LoadAssetAtPath<Material>(SpoonMatPath);
        var saltMat     = AssetDatabase.LoadAssetAtPath<Material>(SaltMatPath);

        // 2. Cauldron
        Transform cauldron = EnsureModelChild(root, "Cauldron", CauldronAssetPath, fallbackPrimitive: PrimitiveType.Cylinder);
        ApplyMaterial(cauldron, cauldronMat);
        FitToMaxSize(cauldron, 3.6f);
        SitOnY(cauldron, root.position.y);
        CenterXZ(cauldron, root.position.x, root.position.z);
        Bounds cauldronBounds = WorldBounds(cauldron);

        // 3. SoupSurface (disc inside the cauldron with SoupPot)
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
        soupPot.startColor = new Color(0.85f, 0.58f, 0.32f, 1f);
        soupPot.bubbleRate = 8f;
        soupPot.bubbleSize = diameter * 0.06f;
        soupPot.bubblingLoopSound = AssetDatabase.LoadAssetAtPath<AudioClip>(BoilingClipPath);
        soupPot.bubblingVolume = 0.6f;
        EditorUtility.SetDirty(soupPot);

        float sideOffset = Mathf.Max(2.6f, cauldronBounds.extents.x + 1.35f);

        // 4. SeasoningShaker (Salt & Pepper)
        Transform shaker = EnsureModelChild(root, "SeasoningShaker", ShakerAssetPath, fallbackPrimitive: PrimitiveType.Capsule);
        ApplyMaterial(shaker, saltMat);
        FitToMaxSize(shaker, 1.5f);
        SitOnY(shaker, root.position.y);
        CenterXZ(shaker, root.position.x - sideOffset, root.position.z + 0.4f);

        // 5. WoodenSpoon
        Transform spoon = EnsureModelChild(root, "WoodenSpoon", SpoonAssetPath, fallbackPrimitive: PrimitiveType.Capsule);
        ApplyMaterial(spoon, spoonMat);
        FitToMaxSize(spoon, 3.0f);
        SitOnY(spoon, root.position.y + 0.1f);
        CenterXZ(spoon, root.position.x + sideOffset, root.position.z);

        // 6. SauceAndStir on Step5Sauces
        var sauceAndStir = station.GetComponent<SauceAndStir>();
        if (!sauceAndStir) sauceAndStir = Undo.AddComponent<SauceAndStir>(station);
        Undo.RecordObject(sauceAndStir, "Configure SauceAndStir");
        sauceAndStir.cam = Camera.main;
        sauceAndStir.soup = soupPot;
        sauceAndStir.sauces = new[]
        {
            new SauceAndStir.Sauce
            {
                name = "Salt & Pepper",
                bottle = shaker,
                tint = new Color(0.45f, 0.18f, 0.08f, 1f),
                strength = 0.35f,
                sound = AssetDatabase.LoadAssetAtPath<AudioClip>(DripClipPath)
            }
        };
        sauceAndStir.sauceSound = AssetDatabase.LoadAssetAtPath<AudioClip>(PourClipPath);
        sauceAndStir.carryHeight = cauldronBounds.size.y * 0.65f + 0.6f;
        sauceAndStir.bottleTilt = 135f;
        sauceAndStir.pourDuration = 1.0f;
        sauceAndStir.spoon = spoon;
        sauceAndStir.spoonHeight = 0.45f;
        sauceAndStir.requiredTurns = 3f;
        sauceAndStir.stewColor = new Color(0.36f, 0.19f, 0.09f, 1f);
        sauceAndStir.stirLoopSound = AssetDatabase.LoadAssetAtPath<AudioClip>(StirClipPath);
        sauceAndStir.finishDelay = 1.0f;
        EditorUtility.SetDirty(sauceAndStir);

        // 7. Wire into CookingSteps (GameManager)
        WireCookingSteps(station, sauceAndStir);

        station.SetActive(wasActive);
        Undo.CollapseUndoOperations(group);
        Selection.activeGameObject = station;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(station.scene);
        Debug.Log("[Step5Setup] Built & wired Step5Sauces (Cauldron, SoupSurface, SeasoningShaker, WoodenSpoon) into CookingSteps! Press Ctrl+S to save.");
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
            Debug.LogWarning($"[Step5Setup] Asset '{assetPath}' had no Renderer; using primitive fallback for '{childName}'.");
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

    static void WireCookingSteps(GameObject station, SauceAndStir sauceAndStir)
    {
        var steps = Object.FindAnyObjectByType<CookingSteps>(FindObjectsInactive.Include);
        if (!steps)
        {
            Debug.LogError("[Step5Setup] No CookingSteps found in scene!");
            return;
        }

        Undo.RecordObject(steps, "Wire Step5MixSoup into CookingSteps");
        var list = new List<CookingSteps.Step>(steps.steps ?? new CookingSteps.Step[0]);
        var existing = list.Find(s => s != null && (s.station == station || s.name.ToLowerInvariant().Contains("soup") || s.name.ToLowerInvariant().Contains("sauce")));
        if (existing == null)
        {
            existing = new CookingSteps.Step { name = "Step5MixSoup" };
            list.Add(existing);
        }
        existing.name = "Step5MixSoup";
        existing.station = station;
        existing.cameraPoint = null;
        steps.steps = list.ToArray();
        EditorUtility.SetDirty(steps);

        bool wired = false;
        for (int i = 0; i < sauceAndStir.onFinished.GetPersistentEventCount(); i++)
            if (sauceAndStir.onFinished.GetPersistentTarget(i) == steps) wired = true;
        if (!wired)
        {
            Undo.RecordObject(sauceAndStir, "Wire SauceAndStir.onFinished");
            UnityEventTools.AddVoidPersistentListener(sauceAndStir.onFinished, steps.CompleteCurrentStep);
            EditorUtility.SetDirty(sauceAndStir);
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
