using System.Collections;
using _Project.Scripts;
using _Project.Scripts.Player;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Events;
using UnityEngine.Playables;

/// <summary>
/// Serving step:
///   1. Hover the hand over the wooden ladle and press E to pick it up (standard Pickable + HandActions).
///   2. Move the held ladle over the cauldron and click the left mouse button to scoop soup.
///   3. Move the full ladle over the child's head → it automatically tips and pours soup into the head.
/// Supports Head.fbx embedded animation (0..lidOpenNormalizedTime opens lid, lidOpenNormalizedTime..1 fills soup)
/// as well as a fallback skullSoup renderer.
/// </summary>
public class ServeSoup : MonoBehaviour
{
    [Header("References")]
    public Camera cam;
    public SoupPot soup;
    [Tooltip("The ladle lying on the table. Picked up with E via HandActions + Pickable.")]
    public Transform ladle;
    [Tooltip("The soup inside the ladle (a small disc, child of the ladle). Shown when the ladle is full.")]
    public Renderer ladleSoup;
    [Tooltip("Rotate until the ladle is held the right way (only used when not using HandActions Pickable).")]
    public Vector3 ladleRotationOffset = Vector3.zero;
    [Tooltip("How high the ladle floats above the soup (only used in fallback mode without HandActions).")]
    public float ladleHover = 1.8f;
    [Tooltip("Target visual length (world units) for the ladle if its imported model is too tiny or huge. 0 = keep as-is.")]
    public float ladleTargetLength = 3.6f;

    [Header("Child's head / Skull bowl")]
    public Transform skullBowl;
    [Tooltip("How close (sideways, world units) the full ladle must get to the head to automatically pour.")]
    public float skullRadius = 2.8f;
    [Tooltip("Automatically align the visual Head mesh center onto Head World Target XZ (resting on Y) after animation starts.")]
    public bool alignHeadToTarget = true;
    [Tooltip("World-space target for the Head mesh center XZ and bottom Y (inside Main Camera right side).")]
    public Vector3 headWorldTarget = new Vector3(5.4f, -2.8241f, -22.5f);
    [Tooltip("Optional (non-animated fallback): the soup surface inside the bowl, placed where it is FULL.")]
    public Renderer skullSoup;
    [Tooltip("How far below the full position the fallback skull soup starts.")]
    public float skullSoupDepth = 0.05f;
    [Tooltip("Cutout + head-clipped material applied to the Soup mesh inside Head.fbx so nothing exterior to the head is visible.")]
    public Material headSoupMaterial;
    [Tooltip("Fraction of the Head mesh horizontal radius within which the soup plane is visible.")]
    [Range(0.5f, 1.1f)] public float headSoupClipRadiusScale = 0.90f;

    [Header("Head animation (optional)")]
    [Tooltip("Animator on the child's head model (Head.fbx). Found automatically under Skull Bowl if empty.")]
    public Animator headAnimator;
    [Tooltip("Embedded animation clip from Head.fbx (0..lidOpenNormalizedTime opens lid, lidOpenNormalizedTime..1 fills soup).")]
    public AnimationClip headAnimClip;
    [Tooltip("Normalized clip time (0..1) where the lid finishes opening and soup starts rising.")]
    [Range(0f, 1f)] public float lidOpenNormalizedTime = 0.5f;
    [Tooltip("Seconds to animate the head lid opening when this step begins.")]
    public float lidOpenDuration = 1.0f;
    [Tooltip("Seconds to animate the soup rising inside the head per ladle.")]
    public float headFillDuration = 0.65f;

    [Header("Serving")]
    [Range(1, 6)] public int ladlesNeeded = 2;
    [Tooltip("How much the pot goes down per scoop (0..1).")]
    [Range(0f, 0.3f)] public float scoopAmount = 0.14f;

    [Header("Final screen")]
    [Tooltip("Shown at the end (e.g. the spoon standing in the head).")]
    public GameObject[] showAtEnd;
    [Tooltip("Hidden at the end (e.g. the pot, the ladle).")]
    public GameObject[] hideAtEnd;
    [Tooltip("Where the camera goes for the final screen (optional).")]
    public Transform finalCameraPoint;
    public float finalCameraTime = 2f;

    [Header("Sound (optional)")]
    public AudioClip takeLadleSound;
    public AudioClip scoopSound;
    public AudioClip pourSound;

    [Header("Finish")]
    [Tooltip("Connect to CookingSteps → CompleteCurrentStep (plays the final sound).")]
    public UnityEvent onFinished;

    const int PickablesLayer = 6;
    static readonly int HeadCenterId = Shader.PropertyToID("_HeadCenter");
    static readonly int HeadRadiiId = Shader.PropertyToID("_HeadRadii");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int AlphaClipId = Shader.PropertyToID("_AlphaClip");
    static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
    static readonly int CullId = Shader.PropertyToID("_Cull");

    bool full, busy, done;
    HandActions handActions;
    IPickable ladlePickable;
    int served;
    Vector3 skullFullPos;
    Material ladleMat, skullMat;

    PlayableGraph animGraph;
    AnimationClipPlayable clipPlayable;
    bool graphReady;
    float currentAnimNorm;
    bool lidOpened;
    bool headAligned;
    Renderer headCenterRenderer;
    Renderer headSoupRenderer;
    Material headSoupMatInstance;

#if UNITY_EDITOR
    void OnValidate()
    {
        TryResolveHeadClipInEditor();
        if (headSoupMaterial == null)
            headSoupMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/3dAssets/SoupCauldron/HeadSoup.mat");
    }

    void TryResolveHeadClipInEditor()
    {
        if (headAnimClip != null || skullBowl == null) return;
        string path = FindPrefabPathInHierarchy(skullBowl);
        if (string.IsNullOrEmpty(path)) path = "Assets/_Project/3dAssets/SoupCauldron/Head.fbx";
        headAnimClip = LoadEmbeddedClip(path) ?? LoadEmbeddedClip("Assets/_Project/3dAssets/Head/Head.fbx");
        if (headAnimator == null)
            headAnimator = skullBowl.GetComponentInChildren<Animator>(true);
    }

    static string FindPrefabPathInHierarchy(Transform root)
    {
        string p = UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root.gameObject);
        if (!string.IsNullOrEmpty(p)) return p;
        for (int i = 0; i < root.childCount; i++)
        {
            p = UnityEditor.PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root.GetChild(i).gameObject);
            if (!string.IsNullOrEmpty(p)) return p;
        }
        return null;
    }

    static AnimationClip LoadEmbeddedClip(string assetPath)
    {
        if (string.IsNullOrEmpty(assetPath)) return null;
        foreach (Object obj in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(assetPath))
        {
            if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        }
        return null;
    }
#endif

    void Start()
    {
        if (cam == null) cam = Camera.main;
        handActions = FindFirstObjectByType<HandActions>();

        if (ladle)
        {
            NormalizeLadleSize();
            EnsureLadlePickable();
        }
        if (ladleSoup) { ladleMat = ladleSoup.material; ladleSoup.enabled = false; }
        if (skullSoup && headAnimClip == null)
        {
            skullMat = skullSoup.material;
            skullFullPos = skullSoup.transform.position;
            skullSoup.enabled = false;
        }
        foreach (var g in showAtEnd) if (g) g.SetActive(false);

        CacheHeadRenderers();
        SetupHeadSoupClipping();
        EnsureHeadGraph();
    }

    void EnsureLadlePickable()
    {
        // Put ladle and all its children on the Pickables layer so HandActions SphereCast detects it
        SetLayerRecursive(ladle.gameObject, PickablesLayer);

        var rb = ladle.GetComponent<Rigidbody>();
        if (rb == null) rb = ladle.gameObject.AddComponent<Rigidbody>();
        rb.useGravity = false;
        rb.isKinematic = true;
        rb.constraints = RigidbodyConstraints.FreezeAll;

        // Ensure a generous collider exists on the Pickables layer for easy E-key pickup
        if (ladle.GetComponentInChildren<Collider>() == null)
        {
            var box = ladle.gameObject.AddComponent<BoxCollider>();
            Bounds b = GetLadleMeshBounds();
            box.center = ladle.InverseTransformPoint(b.center);
            Vector3 localSize = new Vector3(
                Mathf.Max(b.size.x, 1.2f) / Mathf.Max(1e-4f, ladle.lossyScale.x),
                Mathf.Max(b.size.y, 0.8f) / Mathf.Max(1e-4f, ladle.lossyScale.y),
                Mathf.Max(b.size.z, 1.2f) / Mathf.Max(1e-4f, ladle.lossyScale.z));
            box.size = localSize;
        }

        ladlePickable = ladle.GetComponent<IPickable>();
        if (ladlePickable == null)
            ladlePickable = ladle.gameObject.AddComponent<Pickable>();
    }

    static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform)
            SetLayerRecursive(child.gameObject, layer);
    }

    Bounds GetLadleMeshBounds()
    {
        Renderer firstMesh = null;
        Bounds b = default;
        foreach (var r in ladle.GetComponentsInChildren<Renderer>(true))
        {
            if (r == ladleSoup) continue;
            if (firstMesh == null) { firstMesh = r; b = r.bounds; }
            else b.Encapsulate(r.bounds);
        }
        return firstMesh != null ? b : new Bounds(ladle.position, Vector3.one);
    }

    void NormalizeLadleSize()
    {
        if (ladle == null || ladleTargetLength <= 0f) return;

        Renderer firstMesh = null;
        Bounds b = default;
        foreach (var r in ladle.GetComponentsInChildren<Renderer>(true))
        {
            if (r == ladleSoup) continue;
            if (firstMesh == null) { firstMesh = r; b = r.bounds; }
            else b.Encapsulate(r.bounds);
        }
        if (firstMesh == null) return;

        float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (maxDim > 1e-5f && (maxDim < ladleTargetLength * 0.6f || maxDim > ladleTargetLength * 1.6f))
        {
            float factor = ladleTargetLength / maxDim;
            Transform meshRoot = firstMesh.transform;
            while (meshRoot.parent != null && meshRoot.parent != ladle)
                meshRoot = meshRoot.parent;

            if (meshRoot != ladle)
                meshRoot.localScale *= factor;
            else
                ladle.localScale *= factor;

            b = GetLadleMeshBounds();
            if (meshRoot != ladle)
                meshRoot.position += ladle.position - b.center;
        }

        if (ladleSoup != null)
        {
            b = GetLadleMeshBounds();
            ladleSoup.transform.position = new Vector3(
                Mathf.Lerp(b.center.x, b.max.x, 0.45f),
                b.max.y + 0.04f,
                b.center.z);
            Vector3 ps = ladleSoup.transform.parent ? ladleSoup.transform.parent.lossyScale : Vector3.one;
            const float s = 0.55f;
            ladleSoup.transform.localScale = new Vector3(
                s / Mathf.Max(1e-4f, ps.x),
                s * 0.25f / Mathf.Max(1e-4f, ps.y),
                s / Mathf.Max(1e-4f, ps.z));
        }
    }

    void OnEnable()
    {
        if (!done)
            StartCoroutine(BeginStepAfterStart());
    }

    void OnDisable()
    {
        busy = false;
        if (soup) soup.SetCooking(false);
    }

    void OnDestroy()
    {
        if (animGraph.IsValid()) animGraph.Destroy();
        if (headSoupMatInstance != null) Destroy(headSoupMatInstance);
    }

    void CacheHeadRenderers()
    {
        if (skullBowl == null) return;
        foreach (var r in skullBowl.GetComponentsInChildren<Renderer>(true))
        {
            if (headCenterRenderer == null && r.name == "Head")
                headCenterRenderer = r;
            else if (headSoupRenderer == null && r.name == "Soup")
                headSoupRenderer = r;
        }
    }

    void SetupHeadSoupClipping()
    {
        CacheHeadRenderers();
        if (headSoupRenderer == null) return;

        if (headSoupMaterial != null)
        {
            if (headSoupMatInstance == null)
            {
                Texture existingTex = null;
                if (headSoupRenderer.sharedMaterial != null)
                {
                    if (headSoupRenderer.sharedMaterial.HasProperty(BaseMapId))
                        existingTex = headSoupRenderer.sharedMaterial.GetTexture(BaseMapId);
                    if (existingTex == null)
                        existingTex = headSoupRenderer.sharedMaterial.mainTexture;
                }

                headSoupMatInstance = new Material(headSoupMaterial);
                if (headSoupMatInstance.GetTexture(BaseMapId) == null && existingTex != null)
                    headSoupMatInstance.SetTexture(BaseMapId, existingTex);
            }
            headSoupRenderer.sharedMaterial = headSoupMatInstance;
        }
        else
        {
            // Fallback: enable URP Lit alpha clipping so the transparent rectangle outside the soup circle is hidden
            var mat = headSoupRenderer.material;
            if (mat != null)
            {
                if (mat.HasProperty(AlphaClipId)) mat.SetFloat(AlphaClipId, 1f);
                if (mat.HasProperty(CutoffId)) mat.SetFloat(CutoffId, 0.25f);
                if (mat.HasProperty(CullId)) mat.SetFloat(CullId, 0f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
        }

        UpdateHeadSoupClipBounds();
    }

    void UpdateHeadSoupClipBounds()
    {
        if (headSoupMatInstance == null || headCenterRenderer == null) return;
        Bounds hb = headCenterRenderer.bounds;
        headSoupMatInstance.SetVector(HeadCenterId, new Vector4(hb.center.x, hb.center.y, hb.center.z, 0f));
        headSoupMatInstance.SetVector(HeadRadiiId, new Vector4(
            hb.extents.x * headSoupClipRadiusScale,
            hb.extents.y,
            hb.extents.z * headSoupClipRadiusScale,
            0f));
    }

    void EnsureHeadGraph()
    {
        if (graphReady) return;
#if UNITY_EDITOR
        if (headAnimClip == null) TryResolveHeadClipInEditor();
#endif
        if (headAnimClip == null) return;
        if (headAnimator == null && skullBowl != null)
            headAnimator = skullBowl.GetComponentInChildren<Animator>(true);
        if (headAnimator == null && skullBowl != null)
        {
            // Prefer placing Animator on the FBX child (e.g. "Head") if skullBowl is a wrapper parent,
            // so the animation curves never overwrite skullBowl's world position/scale/rotation!
            Transform animTarget = skullBowl.Find("Head") ?? skullBowl;
            headAnimator = animTarget.gameObject.AddComponent<Animator>();
        }
        if (headAnimator == null) return;

        headAnimator.applyRootMotion = false;
        animGraph = PlayableGraph.Create("ServeHeadAnim");
        animGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        clipPlayable = AnimationClipPlayable.Create(animGraph, headAnimClip);
        clipPlayable.SetSpeed(0);
        var output = AnimationPlayableOutput.Create(animGraph, "Head", headAnimator);
        output.SetSourcePlayable(clipPlayable);
        animGraph.Play();
        graphReady = true;
        SetHeadAnimNormalized(0f);
    }

    void SetHeadAnimNormalized(float norm)
    {
        currentAnimNorm = Mathf.Clamp01(norm);
        if (!graphReady || headAnimClip == null) return;
        clipPlayable.SetTime(currentAnimNorm * headAnimClip.length);
        animGraph.Evaluate(0f);
    }

    void AlignHeadAfterAnim()
    {
        if (!alignHeadToTarget || headAligned || skullBowl == null) return;
        headAligned = true;
        CacheHeadRenderers();

        Bounds b;
        if (headCenterRenderer != null)
        {
            b = headCenterRenderer.bounds;
        }
        else
        {
            var rs = skullBowl.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return;
            b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        }

        Vector3 delta = new Vector3(
            headWorldTarget.x - b.center.x,
            headWorldTarget.y - b.min.y,
            headWorldTarget.z - b.center.z);
        skullBowl.position += delta;
        UpdateHeadSoupClipBounds();
    }

    IEnumerator BeginStepAfterStart()
    {
        EnsureHeadGraph();
        // Wait one frame so if CookingSteps.Start() deactivates this station at launch,
        // the lid stays closed and boiling stays off until the player actually reaches this step.
        yield return null;
        if (!isActiveAndEnabled || done) yield break;

        if (handActions == null) handActions = FindFirstObjectByType<HandActions>();
        if (handActions != null && handActions.CurrentPickable != null && !ReferenceEquals(handActions.CurrentPickable, ladlePickable))
            handActions.ReleaseHeldToHome();

        AlignHeadAfterAnim();
        SetupHeadSoupClipping();
        if (soup) soup.SetCooking(true);
        if (headAnimClip != null && !lidOpened)
        {
            lidOpened = true;
            yield return AnimateHeadTo(lidOpenNormalizedTime, lidOpenDuration);
        }
    }

    IEnumerator AnimateHeadTo(float targetNorm, float duration)
    {
        EnsureHeadGraph();
        if (!graphReady) yield break;
        float from = currentAnimNorm;
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, duration))
        {
            float e = t * t * (3f - 2f * t);
            SetHeadAnimNormalized(Mathf.Lerp(from, targetNorm, e));
            yield return null;
        }
        SetHeadAnimNormalized(targetNorm);
    }

    Vector3 GetSkullCenter()
    {
        if (skullBowl == null) return transform.position;
        CacheHeadRenderers();
        if (headCenterRenderer != null) return headCenterRenderer.bounds.center;
        var rs = skullBowl.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return skullBowl.position;
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b.center;
    }

    bool IsLadleHeldByHand()
    {
        if (handActions == null) handActions = FindFirstObjectByType<HandActions>();
        if (handActions == null || ladlePickable == null) return false;
        if (!ReferenceEquals(handActions.CurrentPickable, ladlePickable)) return false;
        return handActions.GrabSocket == null || ladle.parent == handActions.GrabSocket;
    }

    void LateUpdate()
    {
        UpdateHeadSoupClipBounds();
    }

    void Update()
    {
        if (cam == null || done || soup == null || ladle == null) return;
        if (busy) return;

        // Spoon must be picked up with E by HandActions first
        if (!IsLadleHeldByHand()) return;

        Vector3 ladlePos = ladleSoup != null ? ladleSoup.transform.position : ladle.position;

        // 1. When full, automatically pour as soon as the spoon reaches the child's head
        if (full && skullBowl != null)
        {
            Vector3 toSkull = ladlePos - GetSkullCenter();
            toSkull.y = 0f;
            if (toSkull.magnitude < skullRadius)
            {
                StartCoroutine(PourIntoSkull());
                return;
            }
        }

        // 2. When empty, click the left mouse button over the cauldron to collect soup
        if (!full && GameInput.Pressed)
        {
            Vector3 center = soup.SurfaceCenter;
            float scoopRadius = Mathf.Max(soup.Radius * 1.45f, 2.2f);
            Vector3 toPot = ladlePos - center;
            toPot.y = 0f;
            if (toPot.magnitude < scoopRadius)
            {
                StartCoroutine(Scoop());
            }
        }
    }

    IEnumerator Scoop()
    {
        busy = true;
        Vector3 startLocalPos = ladle.localPosition;
        Quaternion startLocalRot = ladle.localRotation;

        float dipWorld = Mathf.Clamp(ladle.position.y - soup.SurfaceCenter.y, 0.5f, 5.5f);
        Vector3 downOffsetLocal = ladle.parent != null
            ? ladle.parent.InverseTransformVector(Vector3.down * dipWorld)
            : Vector3.down * dipWorld;
        Vector3 downLocalPos = startLocalPos + downOffsetLocal;

        yield return MoveLadleLocal(startLocalPos, downLocalPos, startLocalRot, 0.2f);
        GameAudio.Play(scoopSound);
        soup.Remove(scoopAmount);
        full = true;
        if (ladleSoup) { ladleSoup.enabled = true; if (ladleMat) ladleMat.color = soup.CurrentColor; }
        yield return MoveLadleLocal(downLocalPos, startLocalPos, startLocalRot, 0.25f);
        busy = false;
    }

    IEnumerator PourIntoSkull()
    {
        busy = true;
        Vector3 startLocalPos = ladle.localPosition;
        Quaternion startLocalRot = ladle.localRotation;
        Quaternion tippedLocalRot = startLocalRot * Quaternion.Euler(0f, 0f, -95f);

        yield return MoveLadleLocal(startLocalPos, startLocalPos, tippedLocalRot, 0.28f);
        GameAudio.Play(pourSound);
        if (ladleSoup) ladleSoup.enabled = false;
        full = false;
        served++;

        // Child's head / skull fills up
        if (headAnimClip != null)
        {
            float targetNorm = Mathf.Lerp(lidOpenNormalizedTime, 1f, (float)served / ladlesNeeded);
            yield return AnimateHeadTo(targetNorm, headFillDuration);
        }
        else if (skullSoup)
        {
            skullSoup.enabled = true;
            if (skullMat) skullMat.color = soup.CurrentColor;
            float from = (served - 1f) / ladlesNeeded, to = (float)served / ladlesNeeded;
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.5f)
            {
                float lvl = Mathf.Lerp(from, to, t);
                skullSoup.transform.position = skullFullPos - Vector3.up * skullSoupDepth * (1f - lvl);
                yield return null;
            }
            skullSoup.transform.position = skullFullPos - Vector3.up * skullSoupDepth * (1f - to);
        }

        yield return MoveLadleLocal(startLocalPos, startLocalPos, startLocalRot, 0.22f);
        busy = false;

        if (served >= ladlesNeeded) StartCoroutine(Finish());
    }

    IEnumerator MoveLadleLocal(Vector3 a, Vector3 b, Quaternion targetRot, float time)
    {
        Quaternion r0 = ladle.localRotation;
        for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, time))
        {
            float e = t * t * (3f - 2f * t);
            ladle.localPosition = Vector3.Lerp(a, b, e);
            ladle.localRotation = Quaternion.Slerp(r0, targetRot, e);
            yield return null;
        }
        ladle.localPosition = b;
        ladle.localRotation = targetRot;
    }

    IEnumerator Finish()
    {
        done = true;
        if (headAnimClip != null) SetHeadAnimNormalized(1f);
        yield return new WaitForSeconds(0.4f);

        if (handActions != null && ReferenceEquals(handActions.CurrentPickable, ladlePickable))
            handActions.ReleaseHeldToHome();

        if (ladle) ladle.gameObject.SetActive(false);
        foreach (var g in hideAtEnd) if (g) g.SetActive(false);
        foreach (var g in showAtEnd) if (g) g.SetActive(true);
        if (soup) soup.SetCooking(false);

        onFinished?.Invoke(); // final sound + final music (CookingSteps)

        if (finalCameraPoint && cam)
        {
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation;
            for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, finalCameraTime))
            {
                float e = t * t * (3f - 2f * t);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(p0, finalCameraPoint.position, e),
                                                     Quaternion.Slerp(r0, finalCameraPoint.rotation, e));
                yield return null;
            }
            cam.transform.SetPositionAndRotation(finalCameraPoint.position, finalCameraPoint.rotation);
        }
    }
}
