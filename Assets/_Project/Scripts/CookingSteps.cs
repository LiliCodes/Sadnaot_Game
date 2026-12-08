using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Runs the recipe one step at a time (peel potato → cut carrot → ...).
/// Each step has its own "station" object: everything that belongs to that step
/// (the potato, knife, controller, UI...). Only the current station is turned on.
/// When a step calls CompleteCurrentStep(), the next one starts.
/// </summary>
public class CookingSteps : MonoBehaviour
{
    [System.Serializable]
    public class Step
    {
        public string name = "Peel the potato";
        [Tooltip("Parent object with everything for this step. Turned on only during this step.")]
        public GameObject station;
        [Tooltip("Optional: the camera moves here for this step.")]
        public Transform cameraPoint;
        public UnityEvent onStepStart;
        public UnityEvent onStepEnd;
    }

    public Step[] steps;
    public Camera cam;
    public float cameraMoveSpeed = 3f;
    [Tooltip("Called after the last step (the soup is ready!).")]
    public UnityEvent onAllStepsDone;
    public bool showStepOnScreen = true;

    public int CurrentIndex { get; private set; } = -1;
    public Step Current => CurrentIndex >= 0 && CurrentIndex < steps.Length ? steps[CurrentIndex] : null;

    void Start()
    {
        if (cam == null) cam = Camera.main;
        foreach (var s in steps)
            if (s.station) s.station.SetActive(false);
        GoToStep(0);
    }

    /// <summary>Call this when the current step is finished.</summary>
    public void CompleteCurrentStep()
    {
        if (Current == null) return;
        Current.onStepEnd?.Invoke();
        if (Current.station) Current.station.SetActive(false);

        if (CurrentIndex + 1 < steps.Length) GoToStep(CurrentIndex + 1);
        else
        {
            CurrentIndex = steps.Length;
            onAllStepsDone?.Invoke();
        }
    }

    public void GoToStep(int index)
    {
        if (steps == null || index < 0 || index >= steps.Length) return;
        CurrentIndex = index;
        if (Current.station) Current.station.SetActive(true);
        Current.onStepStart?.Invoke();
    }

    void Update()
    {
        // smoothly move the camera to the current step's point
        var s = Current;
        if (s == null || s.cameraPoint == null || cam == null) return;
        float k = 1f - Mathf.Exp(-cameraMoveSpeed * Time.deltaTime);
        cam.transform.position = Vector3.Lerp(cam.transform.position, s.cameraPoint.position, k);
        cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, s.cameraPoint.rotation, k);
    }

    void OnGUI()
    {
        if (!showStepOnScreen) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = 22 };
        string text = Current != null ? $"Step {CurrentIndex + 1}/{steps.Length}: {Current.name}" : "The soup is ready!";
        GUI.Label(new Rect(20, 55, 800, 40), text, style);
    }
}
