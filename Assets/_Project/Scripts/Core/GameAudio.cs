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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    [Header("Music")]
    [Tooltip("Plays from the start of the game (also during the book).")]
    public AudioClip backgroundMusic;
    [Range(0f, 1f)] public float musicVolume = 0.7f;
    public float musicFadeTime = 1.5f;

    [Header("Sound effects")]
    [Range(0f, 1f)] public float effectsVolume = 1f;

    AudioSource musicA, musicB, current, sfx;

    void Awake()
    {
        Instance = this;
        AudioListener.pause = false;
        if (AudioListener.volume <= 0.01f) AudioListener.volume = 1f;

        // Reuse a serialized AudioSource on this GameObject (so PlayOnAwake works natively in builds too)
        var existing = GetComponent<AudioSource>();
        musicA = existing != null ? ConfigureSource(existing, true) : MakeSource(true);
        musicB = MakeSource(true);
        sfx = MakeSource(false);

        if (existing != null && backgroundMusic == null && existing.clip != null)
            backgroundMusic = existing.clip;
    }

    AudioSource MakeSource(bool loop)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.playOnAwake = false;
        return ConfigureSource(s, loop);
    }

    static AudioSource ConfigureSource(AudioSource s, bool loop)
    {
        s.loop = loop;
        s.spatialBlend = 0f;
        s.mute = false;
        s.pitch = 1f;
        if (loop)
        {
            s.priority = 0;
            s.bypassEffects = true;
            s.bypassListenerEffects = true;
            s.bypassReverbZones = true;
        }
        return s;
    }

    void Start()
    {
        if (backgroundMusic == null)
        {
            Debug.LogWarning("[GameAudio] backgroundMusic is not assigned!");
            return;
        }

        if (musicA.clip == backgroundMusic && musicA.isPlaying)
        {
            current = musicA;
            musicA.volume = musicVolume;
            LogMusicState("PlayOnAwake", musicA);
        }
        else
        {
            PlayMusic(backgroundMusic);
        }
    }

    /// <summary>Switch to another music track (smooth crossfade). Same track = nothing happens.</summary>
    public void PlayMusic(AudioClip clip)
    {
        if (clip == null) return;
        if (current != null && current.clip == clip && current.isPlaying) return;
        AudioSource from = current;
        AudioSource next = current == musicA ? musicB : musicA;
        current = next;
        StopAllCoroutines();
        StartCoroutine(LoadAndCrossfade(from, next, clip));
    }

    public void StopMusic()
    {
        StopAllCoroutines();
        StartCoroutine(Crossfade(current, null));
        current = null;
    }

    IEnumerator LoadAndCrossfade(AudioSource from, AudioSource to, AudioClip clip)
    {
        if (clip.loadState == AudioDataLoadState.Unloaded)
            clip.LoadAudioData();
        while (clip.loadState == AudioDataLoadState.Loading)
            yield return null;

        if (clip.loadState != AudioDataLoadState.Loaded)
        {
            Debug.LogWarning($"[GameAudio] Failed to load music clip '{clip.name}' (state={clip.loadState}).");
            yield break;
        }

        to.clip = clip;
        to.loop = true;
        to.spatialBlend = 0f;
        to.mute = false;
        to.volume = from == null ? musicVolume : 0f;
        to.Play();
        LogMusicState("PlayMusic", to);

        if (from != null)
            yield return Crossfade(from, to);
    }

    static void LogMusicState(string reason, AudioSource src)
    {
        var cfg = AudioSettings.GetConfiguration();
        Debug.Log($"[GameAudio] {reason}: clip='{(src.clip ? src.clip.name : "null")}', state={(src.clip ? src.clip.loadState.ToString() : "n/a")}, isPlaying={src.isPlaying}, vol={src.volume:F2}, listenerVol={AudioListener.volume:F2}, listenerPause={AudioListener.pause}, speakerMode={cfg.speakerMode}");
    }

    IEnumerator Crossfade(AudioSource from, AudioSource to)
    {
        float fromVol = from ? from.volume : 0f;
        for (float t = 0f; t < musicFadeTime; t += Time.unscaledDeltaTime)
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
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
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
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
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
