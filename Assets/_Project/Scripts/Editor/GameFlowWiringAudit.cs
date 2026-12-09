#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>
/// Audits and fixes wiring, missing sounds, and build-safety references across the non-cauldron
/// game flow in the currently open scene (Book -> Potato -> Carrot -> Meat Grinder -> Serve).
/// Intentionally does NOT touch Step5Sauces / Cauldron / SauceAndStir so parallel cauldron work
/// is never overwritten.
/// Menu: Tools ▸ Soup Game ▸ Audit & Fix Non-Cauldron Wiring
/// </summary>
public static class GameFlowWiringAudit
{
    const string SparkleClipPath   = "Assets/_Project/sounds/shidenbeatsmusic-sound-effect-twinklesparkle-115095.mp3";
    const string DrinkClipPath     = "Assets/_Project/sounds/872129__levi_cunha__having-soup-tomando-sopa-ii.wav";
    const string HarpClipPath      = "Assets/_Project/sounds/freesound_community-harp-strum-90205.mp3";
    const string PeelClipPath      = "Assets/_Project/sounds/680522__maurelio817__peeling.m4a";
    const string CarrotCutClipPath = "Assets/_Project/sounds/carrot_cut.wav";
    const string CarrotInsideMat   = "Assets/_Project/3dAssets/Fruitsandvegetables/CarrotInside.mat";
    const string GrinderClipPath   = "Assets/_Project/sounds/721753__alexarje__kitchen-machine-soundaction-071.wav";
    const string BgMusicFallback   = "Assets/_Project/sounds/Ralph Marterie & his Orchestra - Pretend.mp3";
    const string HeadPrimaryPath   = "Assets/_Project/3dAssets/SoupCauldron/Head.fbx";
    const string HeadFallbackPath  = "Assets/_Project/3dAssets/Head/Head.fbx";

    [MenuItem("Tools/Soup Game/Audit & Fix Non-Cauldron Wiring")]
    public static void AuditAndFix()
    {
        Undo.SetCurrentGroupName("Audit & Fix Non-Cauldron Game Flow Wiring");
        int undoGroup = Undo.GetCurrentGroup();

        var fixes = new List<string>();
        var warnings = new List<string>();
        var mainCam = Camera.main;

        // 1. GameManager -> CookingSteps & GameAudio
        var steps = Object.FindAnyObjectByType<CookingSteps>(FindObjectsInactive.Include);
        if (steps == null)
        {
            warnings.Add("No CookingSteps component found in scene!");
        }
        else
        {
            if (steps.cam == null && mainCam != null)
            {
                Undo.RecordObject(steps, "Assign CookingSteps.cam");
                steps.cam = mainCam;
                EditorUtility.SetDirty(steps);
                fixes.Add("CookingSteps.cam -> Main Camera");
            }
            if (steps.successSound == null)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(SparkleClipPath);
                if (clip != null)
                {
                    Undo.RecordObject(steps, "Assign CookingSteps.successSound");
                    steps.successSound = clip;
                    EditorUtility.SetDirty(steps);
                    fixes.Add($"CookingSteps.successSound -> {clip.name}");
                }
            }
            if (steps.finalSound == null)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(DrinkClipPath);
                if (clip != null)
                {
                    Undo.RecordObject(steps, "Assign CookingSteps.finalSound");
                    steps.finalSound = clip;
                    EditorUtility.SetDirty(steps);
                    fixes.Add($"CookingSteps.finalSound -> {clip.name}");
                }
            }

            if (steps.steps == null || steps.steps.Length == 0)
            {
                warnings.Add("CookingSteps.steps array is empty!");
            }
            else
            {
                for (int i = 0; i < steps.steps.Length; i++)
                {
                    var s = steps.steps[i];
                    if (s == null || s.station == null)
                        warnings.Add($"CookingSteps.steps[{i}] has a null station!");
                }
            }
        }

        var audio = Object.FindAnyObjectByType<GameAudio>(FindObjectsInactive.Include);
        if (audio == null)
        {
            warnings.Add("No GameAudio component found in scene!");
        }
        else if (audio.backgroundMusic == null)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(BgMusicFallback);
            if (clip != null)
            {
                Undo.RecordObject(audio, "Assign GameAudio.backgroundMusic");
                audio.backgroundMusic = clip;
                EditorUtility.SetDirty(audio);
                fixes.Add($"GameAudio.backgroundMusic -> {clip.name}");
            }
        }

        // 2. Step 1: BookCutscene
        var book = Object.FindAnyObjectByType<BookCutscene>(FindObjectsInactive.Include);
        if (book != null)
        {
            if (book.cam == null && mainCam != null)
            {
                Undo.RecordObject(book, "Assign BookCutscene.cam");
                book.cam = mainCam;
                EditorUtility.SetDirty(book);
                fixes.Add("BookCutscene.cam -> Main Camera");
            }
            if (book.startSound == null)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(HarpClipPath);
                if (clip != null)
                {
                    Undo.RecordObject(book, "Assign BookCutscene.startSound");
                    book.startSound = clip;
                    EditorUtility.SetDirty(book);
                    fixes.Add($"BookCutscene.startSound -> {clip.name}");
                }
            }
            if (steps != null && EnsureVoidListener(book, book.onFinished, steps, steps.StartCooking))
                fixes.Add("BookCutscene.onFinished -> CookingSteps.StartCooking");
        }
        else
        {
            warnings.Add("No BookCutscene found in scene.");
        }

        // 3. Step 2: Potato Peeling
        var peeling = Object.FindAnyObjectByType<PeelingController>(FindObjectsInactive.Include);
        if (peeling != null)
        {
            if (peeling.cam == null && mainCam != null)
            {
                Undo.RecordObject(peeling, "Assign PeelingController.cam");
                peeling.cam = mainCam;
                EditorUtility.SetDirty(peeling);
                fixes.Add("PeelingController.cam -> Main Camera");
            }
            if (peeling.peelLoopSound == null)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(PeelClipPath);
                if (clip != null)
                {
                    Undo.RecordObject(peeling, "Assign PeelingController.peelLoopSound");
                    peeling.peelLoopSound = clip;
                    EditorUtility.SetDirty(peeling);
                    fixes.Add($"PeelingController.peelLoopSound -> {clip.name}");
                }
            }
            if (steps != null && EnsureVoidListener(peeling, peeling.onFinished, steps, steps.CompleteCurrentStep))
                fixes.Add("PeelingController.onFinished -> CookingSteps.CompleteCurrentStep");
            if (peeling.potato == null)
                warnings.Add("PeelingController.potato is unassigned!");
        }

        // 4. Step 3: Carrot Cutting & Knife
        var carrots = Object.FindObjectsByType<CarrotCutter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var carrot in carrots)
        {
            if (carrot.cutSound == null)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(CarrotCutClipPath);
                if (clip != null)
                {
                    Undo.RecordObject(carrot, "Assign CarrotCutter.cutSound");
                    carrot.cutSound = clip;
                    EditorUtility.SetDirty(carrot);
                    fixes.Add($"{carrot.name}.cutSound -> {clip.name}");
                }
            }
            if (carrot.insideMaterial == null)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(CarrotInsideMat);
                if (mat != null)
                {
                    Undo.RecordObject(carrot, "Assign CarrotCutter.insideMaterial");
                    carrot.insideMaterial = mat;
                    EditorUtility.SetDirty(carrot);
                    fixes.Add($"{carrot.name}.insideMaterial -> {mat.name}");
                }
            }
            if (steps != null && EnsureVoidListener(carrot, carrot.onFinished, steps, steps.CompleteCurrentStep))
                fixes.Add($"{carrot.name}.onFinished -> CookingSteps.CompleteCurrentStep");
        }

        var knife = Object.FindAnyObjectByType<CuttingKnife>(FindObjectsInactive.Include);
        if (knife != null && knife.logMisses)
        {
            Undo.RecordObject(knife, "Quiet CuttingKnife.logMisses");
            knife.logMisses = false;
            EditorUtility.SetDirty(knife);
            fixes.Add("CuttingKnife.logMisses -> false");
        }

        // 5. Step 4: Meat Grinder
        var grinder = Object.FindAnyObjectByType<MeatGrinderSequence>(FindObjectsInactive.Include);
        if (grinder != null)
        {
            if (grinder.grindSound == null)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(GrinderClipPath);
                if (clip != null)
                {
                    Undo.RecordObject(grinder, "Assign MeatGrinderSequence.grindSound");
                    grinder.grindSound = clip;
                    EditorUtility.SetDirty(grinder);
                    fixes.Add($"MeatGrinderSequence.grindSound -> {clip.name}");
                }
            }
            if (steps != null && EnsureVoidListener(grinder, grinder.onGrindingFinished, steps, steps.CompleteCurrentStep))
                fixes.Add("MeatGrinderSequence.onGrindingFinished -> CookingSteps.CompleteCurrentStep");
        }

        // 6. Serve step: serialize headAnimator & headAnimClip for standalone builds (without touching layout/cauldron)
        var serve = Object.FindAnyObjectByType<ServeSoup>(FindObjectsInactive.Include);
        if (serve != null)
        {
            if (serve.cam == null && mainCam != null)
            {
                Undo.RecordObject(serve, "Assign ServeSoup.cam");
                serve.cam = mainCam;
                EditorUtility.SetDirty(serve);
                fixes.Add("ServeSoup.cam -> Main Camera");
            }
            if (serve.skullBowl != null)
            {
                if (serve.headAnimator == null)
                {
                    var anim = serve.skullBowl.GetComponentInChildren<Animator>(true);
                    if (anim == null) anim = Undo.AddComponent<Animator>(serve.skullBowl.gameObject);
                    anim.applyRootMotion = false;
                    Undo.RecordObject(serve, "Assign ServeSoup.headAnimator");
                    serve.headAnimator = anim;
                    EditorUtility.SetDirty(serve);
                    fixes.Add($"ServeSoup.headAnimator -> {anim.name}");
                }
                if (serve.headAnimClip == null)
                {
                    string prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(serve.skullBowl.gameObject);
                    var clip = LoadEmbeddedClip(prefabPath)
                        ?? LoadEmbeddedClip(HeadPrimaryPath)
                        ?? LoadEmbeddedClip(HeadFallbackPath);
                    if (clip != null)
                    {
                        Undo.RecordObject(serve, "Assign ServeSoup.headAnimClip");
                        serve.headAnimClip = clip;
                        EditorUtility.SetDirty(serve);
                        fixes.Add($"ServeSoup.headAnimClip -> {clip.name} (serialized for builds)");
                    }
                    else
                    {
                        warnings.Add("ServeSoup.headAnimClip is null and no AnimationClip was found in Head.fbx!");
                    }
                }
            }
            if (steps != null && EnsureVoidListener(serve, serve.onFinished, steps, steps.CompleteCurrentStep))
                fixes.Add("ServeSoup.onFinished -> CookingSteps.CompleteCurrentStep");
        }

        // 7. Remove inactive dead missing-prefab root objects (e.g. broken 'head animated')
        var activeScene = SceneManager.GetActiveScene();
        foreach (var root in activeScene.GetRootGameObjects())
        {
            if (!root.activeSelf && PrefabUtility.IsPrefabAssetMissing(root))
            {
                string deadName = root.name;
                Undo.DestroyObjectImmediate(root);
                fixes.Add($"Removed inactive broken missing-prefab root '{deadName}'");
            }
        }

        Undo.CollapseUndoOperations(undoGroup);
        if (fixes.Count > 0)
            EditorSceneManager.MarkSceneDirty(activeScene);

        // Log concise audit summary
        string stepList = "";
        if (steps != null && steps.steps != null)
        {
            var names = new List<string>();
            for (int i = 0; i < steps.steps.Length; i++)
                names.Add($"{i}:{(steps.steps[i]?.station ? steps.steps[i].station.name : "NULL")}");
            stepList = string.Join(" -> ", names);
        }

        Debug.Log($"[GameFlowAudit] Flow: Book -> {stepList}\n" +
                  $"Applied {fixes.Count} fix(es):\n  - " + (fixes.Count > 0 ? string.Join("\n  - ", fixes) : "(everything already wired)") +
                  (fixes.Count > 0 ? "\nPress Ctrl+S to save the scene." : ""));

        foreach (var w in warnings)
            Debug.LogWarning("[GameFlowAudit] " + w);
    }

    static bool EnsureVoidListener(Object owner, UnityEvent evt, Object target, UnityAction action)
    {
        if (evt == null || target == null) return false;
        for (int i = 0; i < evt.GetPersistentEventCount(); i++)
        {
            if (evt.GetPersistentTarget(i) == target && evt.GetPersistentMethodName(i) == action.Method.Name)
                return false;
        }
        Undo.RecordObject(owner, $"Wire {owner.name} -> {action.Method.Name}");
        UnityEventTools.AddVoidPersistentListener(evt, action);
        EditorUtility.SetDirty(owner);
        return true;
    }

    static AnimationClip LoadEmbeddedClip(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath)) return null;
        foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
        {
            if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        }
        return null;
    }
}
#endif
