using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Serving: long press on the ladle → the hand picks it up.
/// Click over the pot → the ladle fills. Move over the skull bowl and click → the skull fills.
/// After enough ladles the final screen shows: the skull bowl full, with the spoon in it.
/// </summary>
public class ServeSoup : MonoBehaviour
{
    [Header("References")]
    public Camera cam;
    public SoupPot soup;
    [Tooltip("The ladle lying on the table. Long press to pick it up.")]
    public Transform ladle;
    [Tooltip("The soup inside the ladle (a small disc, child of the ladle). Shown when the ladle is full.")]
    public Renderer ladleSoup;
    [Tooltip("Rotate until the ladle is held the right way.")]
    public Vector3 ladleRotationOffset = Vector3.zero;
    [Tooltip("How high the ladle floats above the soup while you move it.")]
    public float ladleHover = 0.12f;

    [Header("Skull bowl")]
    public Transform skullBowl;
    [Tooltip("How close (sideways, metres) the ladle must be to the skull to pour.")]
    public float skullRadius = 0.08f;
    [Tooltip("The soup surface inside the skull (a disc placed where the skull is FULL).")]
    public Renderer skullSoup;
    [Tooltip("How far below the full position the skull soup starts.")]
    public float skullSoupDepth = 0.05f;

    [Header("Serving")]
    [Range(1, 6)] public int ladlesNeeded = 2;
    [Tooltip("How much the pot goes down per scoop (0..1).")]
    [Range(0f, 0.3f)] public float scoopAmount = 0.08f;

    [Header("Final screen")]
    [Tooltip("Shown at the end (e.g. the spoon standing in the skull).")]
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

    bool full, busy, done;
    GrabbableTool ladleTool;
    int served;
    Vector3 skullFullPos;
    Material ladleMat, skullMat;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (ladle)
        {
            ladleTool = GrabbableTool.On(ladle);
            if (takeLadleSound && ladleTool.grabSound == null) ladleTool.grabSound = takeLadleSound;
        }
        if (ladleSoup) { ladleMat = ladleSoup.material; ladleSoup.enabled = false; }
        if (skullSoup)
        {
            skullMat = skullSoup.material;
            skullFullPos = skullSoup.transform.position;
            skullSoup.enabled = false;
        }
        foreach (var g in showAtEnd) if (g) g.SetActive(false);
    }

    void Update()
    {
        if (cam == null || done || soup == null) return;
        Vector3 center = soup.SurfaceCenter;
        float potR = soup.Radius;

        // the ladle must be in the hand first (long press on it)
        if (ladleTool != null && !ladleTool.IsHeld) return;

        if (busy || ladle == null) return;

        Vector3 mouse = GameInput.MouseOnHeight(cam, center.y + ladleHover);
        float k = 1f - Mathf.Exp(-18f * Time.deltaTime);
        ladle.position = Vector3.Lerp(ladle.position, mouse, k);
        ladle.rotation = Quaternion.Slerp(ladle.rotation, Quaternion.Euler(ladleRotationOffset), k);

        if (!GameInput.Pressed || (ladleTool != null && !ladleTool.ReadyToUse)) return;

        Vector3 toPot = ladle.position - center; toPot.y = 0f;
        if (!full && toPot.magnitude < potR)
        {
            StartCoroutine(Scoop());
            return;
        }
        if (full && skullBowl)
        {
            Vector3 toSkull = ladle.position - skullBowl.position; toSkull.y = 0f;
            if (toSkull.magnitude < skullRadius) StartCoroutine(PourIntoSkull());
        }
    }

    IEnumerator Scoop()
    {
        busy = true;
        Vector3 up = ladle.position;
        Vector3 down = new Vector3(up.x, soup.SurfaceCenter.y - 0.02f, up.z);
        yield return MoveLadle(up, down, Quaternion.Euler(ladleRotationOffset), 0.2f);
        GameAudio.Play(scoopSound);
        soup.Remove(scoopAmount);
        full = true;
        if (ladleSoup) { ladleSoup.enabled = true; if (ladleMat) ladleMat.color = soup.CurrentColor; }
        yield return MoveLadle(down, up, Quaternion.Euler(ladleRotationOffset), 0.25f);
        busy = false;
    }

    IEnumerator PourIntoSkull()
    {
        busy = true;
        Vector3 pos = ladle.position;
        Vector3 toSkull = skullBowl.position - pos; toSkull.y = 0f;
        Vector3 axis = Vector3.Cross(Vector3.up, toSkull.sqrMagnitude > 1e-6f ? toSkull.normalized : cam.transform.right);
        Quaternion rest = Quaternion.Euler(ladleRotationOffset);
        Quaternion tipped = Quaternion.AngleAxis(100f, axis) * rest;

        yield return MoveLadle(pos, pos, tipped, 0.3f);
        GameAudio.Play(pourSound);
        if (ladleSoup) ladleSoup.enabled = false;
        full = false;
        served++;

        // skull fills up
        if (skullSoup)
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
        yield return MoveLadle(pos, pos, rest, 0.25f);
        busy = false;

        if (served >= ladlesNeeded) StartCoroutine(Finish());
    }

    IEnumerator MoveLadle(Vector3 a, Vector3 b, Quaternion rot, float time)
    {
        Quaternion r0 = ladle.rotation;
        for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, time))
        {
            float e = t * t * (3f - 2f * t);
            ladle.position = Vector3.Lerp(a, b, e);
            ladle.rotation = Quaternion.Slerp(r0, rot, e);
            yield return null;
        }
        ladle.position = b; ladle.rotation = rot;
    }

    IEnumerator Finish()
    {
        done = true;
        yield return new WaitForSeconds(0.4f);
        if (ladleTool) ladleTool.Release();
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
