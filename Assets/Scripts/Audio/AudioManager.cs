using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Persistent singleton audio controller that plays 3D positional sound effects 
/// through a pool of reused AudioSources. Survives scene changes,
/// so should not really be reinstatiated ever in game
/// 
/// If no instance exists yet (e.g. a GameManager
/// hasn't created one), accessing Instance creates one automatically
/// 
/// 
/// 
/// 
/// Author: Andrew Hu 
/// Sprint 1 Veil Sur
/// </summary>
public class AudioManager : MonoBehaviour
{
    private static AudioManager instance;

    public static AudioManager Instance
    {
        get
        {
            if (instance == null)
            {
                // creates a new game object that beomes audio manager
                instance = new GameObject("AudioManager").AddComponent<AudioManager>();
            }
            return instance;
        }
    }

    [Header("SFX Pool")]
    [Tooltip("How many audio sources are initially present. More sources = more conseecutive sounds that can be played.")] 
    [SerializeField] private int initialPoolSize = 8;
    [SerializeField] private float minDistance = 1f;
    [SerializeField] private float maxDistance = 25f;

    [Header("Mixer")]
    [Tooltip("Master audio mixer with exposed SFXVolume and MusicVolume parameters.")]
    [SerializeField] private AudioMixer audioMixer;
    [Tooltip("Mixer group all pooled SFX sources route through.")]
    [SerializeField] private AudioMixerGroup sfxGroup;
    [Tooltip("Mixer group the music source routes through.")]
    [SerializeField] private AudioMixerGroup musicGroup;

    [Header("Music")]
    [Tooltip("Dedicated AudioSource used for background music playback.")]
    [SerializeField] private AudioSource musicSource;

    [Tooltip("Mixer group the ambience source routes through.")]
    [SerializeField] private AudioMixerGroup ambienceGroup;

    [Header("Ambience")]
    [SerializeField] private AudioSource ambienceSource;
    private const string AmbienceVolumeParam = "AmbienceVolume";
    private float _currentAmbienceVolume = 1f;
    private const string SfxVolumeParam = "SFXVolume";
    private const string MusicVolumeParam = "MusicVolume";
    // PlayerPrefs keys, so volume settings survive scene changes and restarts
    private const string musicVolumeKey = "MusicVolume";
    private const string sfxVolumeKey = "SFXVolume";
    private const string ambienceVolumeKey = "AmbienceVolume";

    private float _currentSfxVolume = 1f;
    private float _currentMusicVolume = 1f;

    private readonly Queue<AudioSource> availableSources = new Queue<AudioSource>();

    // Music volume as set in the prefab. The fade changes the source volume and puts it back after.
    private float musicBaseVolume = 1f;
    private Coroutine musicFade;

    private void OnEnable()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (musicFade != null)
        {
            StopCoroutine(musicFade);
        }

        // A music fade cut off by the scene change was going to end in silence anyway,
        // so finish it: stop the music and put the volume back for the next track.
        if (musicFade != null && musicSource != null) musicSource.Stop();
        musicFade = null;
        if (musicSource != null) musicSource.volume = musicBaseVolume;
    }


    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;

        if (musicSource != null)
        {
            musicSource.outputAudioMixerGroup = musicGroup;
            musicSource.playOnAwake = false;
            musicBaseVolume = musicSource.volume;
        }

        if (ambienceSource != null)
        {
            ambienceSource.outputAudioMixerGroup = ambienceGroup;
            ambienceSource.playOnAwake = false;
        }

        for (int i = 0; i < initialPoolSize; i++)
        {
            availableSources.Enqueue(CreatePooledSource());
        }
    }

    /// <summary>
    /// Applies the saved volumes, or the defaults if none have been saved yet.
    /// </summary>
    private void Start()
    {
        SetMusicVolume(PlayerPrefs.GetFloat(musicVolumeKey, 0.3f));
        SetSfxVolume(PlayerPrefs.GetFloat(sfxVolumeKey, 0.2f));
        SetAmbienceVolume(PlayerPrefs.GetFloat(ambienceVolumeKey, 0.5f));
    }

    /// <summary>
    /// Sets the SFX bus volume and saves it. Value is linear (0 = silent, 1 = full volume).
    /// </summary>
    public void SetSfxVolume(float linearVolume)
    {
        _currentSfxVolume = linearVolume;
        SetMixerVolume(SfxVolumeParam, linearVolume);
        PlayerPrefs.SetFloat(sfxVolumeKey, linearVolume);
    }

    /// <summary>
    /// Sets the music bus volume and saves it. Value is linear (0 = silent, 1 = full volume).
    /// </summary>
    public void SetMusicVolume(float linearVolume)
    {
        _currentMusicVolume = linearVolume;
        SetMixerVolume(MusicVolumeParam, linearVolume);
        PlayerPrefs.SetFloat(musicVolumeKey, linearVolume);
    }

    public float GetSfxVolume() => _currentSfxVolume;
    public float GetMusicVolume() => _currentMusicVolume;

    private void SetMixerVolume(string exposedParam, float linearVolume)
    {
        float dB = linearVolume > 0.0001f ? Mathf.Log10(linearVolume) * 20f : -80f;
        audioMixer.SetFloat(exposedParam, dB);
    }

    /// <summary>
    /// Plays a looping music track through the dedicated music source.
    /// </summary>
    public void PlayMusic(AudioClip clip)
    {
        if (clip == null || musicSource == null) return;

        CancelFade(ref musicFade);
        musicSource.volume = musicBaseVolume;
        musicSource.clip = clip;
        musicSource.loop = true;
        musicSource.Play();
    }

    public void StopMusic()
    {
        if (musicSource == null) return;
        CancelFade(ref musicFade);
        musicSource.Stop();
        musicSource.volume = musicBaseVolume;
    }

    /// <summary>
    /// Fades the music out over <paramref name="duration"/> seconds, then stops it.
    /// Returns the fade so a caller can yield on it, or null if no music is playing.
    /// </summary>
    /// <param name="duration">seconds the fade takes</param>
    /// <param name="unscaledTime">true to keep fading while the game is paused (timeScale 0)</param>
    public Coroutine FadeOutMusic(float duration, bool unscaledTime = false)
    {
        if (musicSource == null || !musicSource.isPlaying) return null;

        CancelFade(ref musicFade);
        musicFade = StartCoroutine(FadeOutMusicRoutine(duration, unscaledTime));
        return musicFade;
    }

    /// <summary>
    /// Lowers the music source to silent, then stops it and restores its normal volume.
    /// </summary>
    /// <param name="duration">seconds the fade takes</param>
    /// <param name="unscaledTime">true to ignore timeScale</param>
    private IEnumerator FadeOutMusicRoutine(float duration, bool unscaledTime)
    {
        float startVolume = musicSource.volume;
        for (float t = 0f; t < duration; t += unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime)
        {
            musicSource.volume = Mathf.Lerp(startVolume, 0f, t / duration);
            yield return null;
        }

        musicSource.Stop();
        musicSource.volume = musicBaseVolume;
        musicFade = null;
    }

    /// <summary>
    /// Starts a looping music track silent and fades it up to the music source's normal volume
    /// over unscaled time. The player's saved Music volume still applies through the mixer.
    /// </summary>
    /// <param name="clip">the track to play</param>
    /// <param name="duration">seconds the fade takes</param>
    public void FadeInMusic(AudioClip clip, float duration)
    {
        if (clip == null || musicSource == null) return;

        PlayMusic(clip);
        musicSource.volume = 0f;
        musicFade = StartCoroutine(FadeInMusicRoutine(duration));
    }

    /// <summary>
    /// Raises the music source from silent to its normal volume, ignoring timeScale.
    /// </summary>
    /// <param name="duration">seconds the fade takes</param>
    private IEnumerator FadeInMusicRoutine(float duration)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            musicSource.volume = Mathf.Lerp(0f, musicBaseVolume, t / duration);
            yield return null;
        }

        musicSource.volume = musicBaseVolume;
        musicFade = null;
    }

    private void CancelFade(ref Coroutine fade)
    {
        if (fade != null)
        {
            StopCoroutine(fade);
            fade = null;
        }
    }

    /// <summary>
    /// Sets the ambience bus volume and saves it. Value is linear (0 = silent, 1 = full volume).
    /// </summary>
    public void SetAmbienceVolume(float linearVolume)
    {
        _currentAmbienceVolume = linearVolume;
        SetMixerVolume(AmbienceVolumeParam, linearVolume);
        PlayerPrefs.SetFloat(ambienceVolumeKey, linearVolume);
    }

    public float GetAmbienceVolume() => _currentAmbienceVolume;

    public void PlayAmbience(AudioClip clip)
    {
        if (clip == null || ambienceSource == null) return;

        ambienceSource.clip = clip;
        ambienceSource.loop = true;
        ambienceSource.Play();
    }

    public void StopAmbience()
    {
        if (ambienceSource == null) return;
        ambienceSource.Stop();
    }


    /// <summary>
    /// Plays a one-shot 3D sound effect at fixed world <paramref name="position"/> using a pooled
    /// AudioSource. It will add to the pool if every source is currently busy.
    /// </summary>
    /// 
    /// <param name="position"> Where the emission of the audio is in the world </param>
    /// 
    /// 
    public void PlaySfxAtPosition(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f, float minDistanceOverride = -1f)
    {
        if (clip == null) return;

        AudioSource source = GetAvailableSource();
        source.transform.SetParent(transform);
        source.transform.position = position;
        PlayOnSource(source, clip, volume, pitch, false, minDistanceOverride);
    }

    /// <summary>
    /// Plays a one-shot 3D sound effect that follows a moving transform (e.g.
    /// footsteps) by parenting a pooled AudioSource to it for the duration of playback.
    /// Returns the playing source so the caller can stop it early, or null if nothing played.
    /// </summary>
    public AudioSource PlaySfxAttached(AudioClip clip, Transform attachTo, float volume = 1f, float pitch = 1f, float minDistanceOverride = -1f)
    {
        if (clip == null || attachTo == null) return null;

        AudioSource source = GetAvailableSource();
        source.transform.SetParent(attachTo, false);
        source.transform.localPosition = Vector3.zero;
        PlayOnSource(source, clip, volume, pitch, false, minDistanceOverride);
        return source;
    }

    /// <summary>
    /// Plays a looping 3D sound that follows a moving transform (e.g.
    /// footsteps) by parenting a pooled AudioSource to it for the duration of playback.
    /// Returns the playing source so the caller can stop it early, or null if nothing played.
    /// </summary>
    public AudioSource PlayMusicAttached(AudioClip clip, Transform attachTo, float volume = 1f, float pitch = 1f)
    {
        if (clip == null || attachTo == null) return null;

        AudioSource source = GetAvailableSource();
        source.transform.SetParent(attachTo, false);
        source.transform.localPosition = Vector3.zero;
        PlayOnSource(source, clip, volume, pitch, true);
        return source;
    }

    /// <summary>
    /// Change what's currently playing on a sound source. Used for mutants
    /// </summary>
    public void SetLoopAttached(
    ref AudioSource source,
    AudioClip clip,
    Transform attachTo,
    float volume = 1f,
    float pitch = 1f)
    {
        // A missing clip means silence.
        if (clip == null || attachTo == null)
        {
            StopLoopAttached(ref source);
            return;
        }

        if (source == null)
        {
            source = PlayMusicAttached(clip, attachTo, volume, pitch);
            return;
        }

        source.volume = volume;
        source.pitch = pitch;

        // Preserve playback when transitioning between states
        // that use the same sound.
        if (source.clip == clip && source.loop && source.isPlaying)
            return;

        source.Stop();
        source.clip = clip;
        source.loop = true;
        source.Play();

        // Don't call PlayOnSource here: the source already has
        // a ReclaimWhenFinished coroutine watching it.
    }
    public void StopLoopAttached(ref AudioSource source)
    {
        if (source != null)
        {
            source.Stop();
            source.loop = false;
        }

        // ReclaimWhenFinished handles reparenting and pooling later.
        source = null;
    }

    private AudioSource CreatePooledSource()
    {
        GameObject sourceObject = new GameObject("PooledAudioSource");
        sourceObject.transform.SetParent(transform);

        AudioSource source = sourceObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f; // pretty sure this is what makes it heard relative to the AudioListener on the player camera
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.outputAudioMixerGroup = sfxGroup;

        return source;
    }

    private AudioSource GetAvailableSource()
    {
        return availableSources.Count > 0 ? availableSources.Dequeue() : CreatePooledSource();
    }

    /// <param name="minDistanceOverride">Distance the sound stays at full volume before fading. Higher = louder from afar. Negative uses the pool default.</param>
    private void PlayOnSource(AudioSource source, AudioClip clip, float volume, float pitch, bool loop = false, float minDistanceOverride = -1f)
    {
        source.minDistance = minDistanceOverride > 0f ? minDistanceOverride : minDistance;
        source.clip = clip;
        source.volume = volume;
        source.pitch = pitch;
        source.loop = loop;
        source.Play();

        StartCoroutine(ReclaimWhenFinished(source));
    }
    

    /// <summary>
    /// Plays a non-positional UI sound.
    /// </summary>
    public void PlayUISFX(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        if (clip == null) return;

        AudioSource source = GetAvailableSource();

        source.transform.SetParent(transform);
        source.transform.localPosition = Vector3.zero;

        source.spatialBlend = 0f; // 2D sound

        PlayOnSource(source, clip, volume, pitch);
    }

    private IEnumerator ReclaimWhenFinished(AudioSource source)
    {
        // Keep looping sources reserved until StopLoopAttached()
        // explicitly sets loop = false.
        // Non-looping sounds are reclaimed when playback finishes.
        yield return new WaitWhile(() =>
            source != null && (source.loop || source.isPlaying));

        if (source == null)
            yield break;

        source.Stop();
        source.clip = null;
        source.loop = false;

        source.transform.SetParent(transform);
        source.transform.localPosition = Vector3.zero;
        source.spatialBlend = 1f;
        source.minDistance = minDistance;
        source.clip = null;

        availableSources.Enqueue(source);
    }

}
