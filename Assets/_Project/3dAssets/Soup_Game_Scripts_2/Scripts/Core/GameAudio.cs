using System.Collections;
using UnityEngine;

/// <summary>
/// Background music + sound effects for the whole game.
/// Put ONE of these in the scene (e.g. on the GameManager).
/// The background music plays through the whole game.
/// </summary>
public class GameAudio : MonoBehaviour
{
    public static GameAudio Instance { get; private set; }

    [Header("Music")]
    [Tooltip("Plays from the start of the game (also during the book).")]
    public AudioClip backgroundMusic;
    [Range(0f, 1f)] public float musicVolume = 0.5f;
    public float musicFadeTime = 1.5f;

    [Header("Sound effects")]
    [Range(0f, 1f)] public float effectsVolume = 1f;

    AudioSource musicA, musicB, current, sfx;

    void Awake()
    {
        Instance = this;
        musicA = MakeSource(true);
        musicB = MakeSource(true);
        sfx = MakeSource(false);
    }

    AudioSource MakeSource(bool loop)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 0f;
        return s;
    }

    void Start()
    {
        if (backgroundMusic) PlayMusic(backgroundMusic);
    }

    /// <summary>Switch to another music track (smooth crossfade). Same track = nothing happens.</summary>
    public void PlayMusic(AudioClip clip)
    {
        if (clip == null) return;
        if (current != null && current.clip == clip && current.isPlaying) return;
        AudioSource next = current == musicA ? musicB : musicA;
        next.clip = clip;
        next.volume = 0f;
        next.Play();
        StopAllCoroutines();
        StartCoroutine(Crossfade(current, next));
        current = next;
    }

    public void StopMusic()
    {
        StopAllCoroutines();
        StartCoroutine(Crossfade(current, null));
        current = null;
    }

    IEnumerator Crossfade(AudioSource from, AudioSource to)
    {
        float fromVol = from ? from.volume : 0f;
        for (float t = 0f; t < musicFadeTime; t += Time.deltaTime)
        {
            float k = t / Mathf.Max(0.01f, musicFadeTime);
            if (from) from.volume = Mathf.Lerp(fromVol, 0f, k);
            if (to) to.volume = Mathf.Lerp(0f, musicVolume, k);
            yield return null;
        }
        if (from && from != to) from.Stop();
        if (to) to.volume = musicVolume;
    }

    // ------------------------------------------------------------------ static helpers

    /// <summary>Play a one-shot sound effect (safe to call with null).</summary>
    public static void Play(AudioClip clip, float volume = 1f)
    {
        if (clip == null) return;
        if (Instance != null) Instance.sfx.PlayOneShot(clip, volume * Instance.effectsVolume);
        else if (Camera.main) AudioSource.PlayClipAtPoint(clip, Camera.main.transform.position, volume);
    }

    /// <summary>Change music from anywhere (safe if there's no GameAudio).</summary>
    public static void Music(AudioClip clip)
    {
        if (Instance != null) Instance.PlayMusic(clip);
    }

    /// <summary>Creates a looping sound on an object (for scraping, stirring, bubbling...).</summary>
    public static AudioSource MakeLoop(GameObject owner, AudioClip clip)
    {
        if (clip == null) return null;
        var s = owner.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = true;
        s.playOnAwake = false;
        s.spatialBlend = 0f;
        s.volume = 0f;
        return s;
    }

    /// <summary>Fades a looping sound in/out. Call every frame.</summary>
    public static void FadeLoop(AudioSource s, bool on, float maxVolume = 1f, float speed = 6f)
    {
        if (s == null) return;
        float vol = maxVolume * (Instance ? Instance.effectsVolume : 1f);
        s.volume = Mathf.MoveTowards(s.volume, on ? vol : 0f, Time.deltaTime * speed * Mathf.Max(0.01f, vol));
        if (s.volume > 0f && !s.isPlaying) s.Play();
        if (s.volume <= 0f && s.isPlaying) s.Stop();
    }
}
