using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Runs the recipe one step at a time, Cooking Mama style:
/// finish a step → victory sound → short pause → fade to black → next station → fade in.
/// The background music (GameAudio) keeps playing through the whole game.
/// Each step has its own "station" object (everything for that step) and camera point.
/// Any script (also your own, like the meat grinder) finishes a step with:
///     FindFirstObjectByType&lt;CookingSteps&gt;().CompleteCurrentStep();
/// </summary>
public class CookingSteps : MonoBehaviour
{
    [System.Serializable]
    public class Step
    {
        public string name = "Step";
        [Tooltip("Parent object with everything for this step. Only on during this step.")]
        public GameObject station;
        [Tooltip("Where the camera is during this step.")]
        public Transform cameraPoint;
        [Tooltip("Optional: sound when this step starts.")]
        public AudioClip startSound;
        public UnityEvent onStepStart;
        public UnityEvent onStepEnd;
    }

    public Step[] steps;
    public Camera cam;

    [Header("Start")]
    [Tooltip("OFF = wait for StartCooking() (the book cutscene calls it).")]
    public bool startAutomatically = false;
    [Tooltip("For testing: start straight at this step number (0 = first). -1 = normal game.")]
    public int testStartAtStep = -1;

    [Header("Between steps")]
    [Tooltip("Victory sound/music played every time a step is finished.")]
    public AudioClip successSound;
    [Range(0f, 1f)] public float successVolume = 1f;
    [Tooltip("Played on the final screen (e.g. drinking the soup).")]
    public AudioClip finalSound;
    [Tooltip("Pause after the success sound before moving on.")]
    public float delayBeforeNext = 1.2f;
    public bool fadeBetweenSteps = true;
    public float fadeTime = 0.45f;
    public Color fadeColor = Color.black;

    [Header("End")]
    [Tooltip("Called after the last step.")]
    public UnityEvent onAllStepsDone;

    public int CurrentIndex { get; private set; } = -1;
    public Step Current => steps != null && CurrentIndex >= 0 && CurrentIndex < steps.Length ? steps[CurrentIndex] : null;
    public bool IsBusy { get; private set; }

    float fade; // 0 = clear, 1 = covered

    void Start()
    {
        if (cam == null) cam = Camera.main;
        if (steps != null)
            foreach (var s in steps)
                if (s.station) s.station.SetActive(false);
        if (testStartAtStep >= 0) GoToStep(testStartAtStep);
        else if (startAutomatically) StartCooking();
    }

    /// <summary>Starts the first step (the book cutscene's On Finished calls this).</summary>
    public void StartCooking()
    {
        if (CurrentIndex >= 0 || IsBusy) return;
        StartCoroutine(SwitchTo(0, false));
    }

    /// <summary>Call this when the current step is finished.</summary>
    public void CompleteCurrentStep()
    {
        if (Current == null || IsBusy) return;
        StartCoroutine(Advance());
    }

    IEnumerator Advance()
    {
        IsBusy = true;
        bool last = CurrentIndex == steps.Length - 1;
        if (last) GameAudio.Play(finalSound);
        else GameAudio.Play(successSound, successVolume);
        Current.onStepEnd?.Invoke();

        if (last)
        {
            // the last station stays on: it is the final screen
            CurrentIndex = steps.Length;
            onAllStepsDone?.Invoke();
            IsBusy = false;
            yield break;
        }

        yield return new WaitForSeconds(delayBeforeNext);
        yield return SwitchTo(CurrentIndex + 1, true);
    }

    IEnumerator SwitchTo(int index, bool fromStep)
    {
        IsBusy = true;
        if (fadeBetweenSteps) yield return Fade(0f, 1f);

        if (fromStep && Current != null && Current.station) Current.station.SetActive(false);
        CurrentIndex = index;
        var s = Current;
        if (s != null)
        {
            // Always clear any GrabbableTool held from the previous step
            if (GrabbableTool.InHand != null) GrabbableTool.InHand.PutBack();

            // If the next station doesn't use the knife (Potato / Carrot), neatly return any held Pickable
            // so the knife doesn't block the meat grinder, cauldron, or serve ladle.
            if (s.station != null &&
                s.station.GetComponentInChildren<PeelingController>(true) == null &&
                s.station.GetComponentInChildren<CarrotCutter>(true) == null)
            {
                var hand = FindFirstObjectByType<HandActions>();
                if (hand != null) hand.ReleaseHeldToHome();
            }

            if (s.cameraPoint && cam) cam.transform.SetPositionAndRotation(s.cameraPoint.position, s.cameraPoint.rotation);
            if (s.station) s.station.SetActive(true);
            HandCursor.Show(true);
        }

        if (fadeBetweenSteps) yield return Fade(1f, 0f);

        if (s != null)
        {
            GameAudio.Play(s.startSound);
            s.onStepStart?.Invoke();
        }
        IsBusy = false;
    }

    IEnumerator Fade(float from, float to)
    {
        for (float t = 0f; t < fadeTime; t += Time.deltaTime)
        {
            fade = Mathf.Lerp(from, to, t / Mathf.Max(0.01f, fadeTime));
            yield return null;
        }
        fade = to;
    }

    /// <summary>Jump straight to a step (handy for testing one step).</summary>
    public void GoToStep(int index)
    {
        if (steps == null || index < 0 || index >= steps.Length) return;
        StopAllCoroutines();
        if (Current != null && Current.station) Current.station.SetActive(false);
        fade = 0f;
        IsBusy = false;
        CurrentIndex = -1;
        StartCoroutine(SwitchTo(index, false));
    }

    void OnGUI()
    {
        if (fade <= 0f) return;
        Color c = fadeColor; c.a *= fade;
        var prev = GUI.color;
        GUI.color = c;
        GUI.depth = -1000;
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prev;
    }
}
