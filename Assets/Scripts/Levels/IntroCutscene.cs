using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Video;

public class IntroCutscene : MonoBehaviour
{
    [SerializeField] private VideoPlayer videoPlayer;
    [SerializeField] private string nextSceneName = "TutorialLevel";
    [Tooltip("Optional CanvasGroup on the \"Press Enter or Space to skip\" box (background + text). Fades in to its starting alpha once the video starts.")]
    [SerializeField] private CanvasGroup skipHint;

    private bool isLeaving;
    // Seconds after the video starts before the skip hint fades in, and how long the fade takes
    private const float skipHintDelay = 1.5f;
    private const float skipHintFadeDuration = 0.5f;
    private float skipHintTargetAlpha;
    // Seconds the video's sound fades in at the start, and fades out when leaving (short so a skip feels instant)
    private const float videoAudioFadeInDuration = 0.75f;
    private const float videoAudioFadeOutDuration = 0.4f;
    // The AudioSource the VideoPlayer plays its sound through (its Track 0 target), and that source's set volume
    private AudioSource videoAudio;
    private float videoAudioVolume;

    /// <summary>
    /// Listens for the game pausing and resuming, so the video pauses with it.
    /// </summary>
    private void OnEnable()
    {
        GameManager.StateChanged += OnGameStateChanged;
    }

    /// <summary>
    /// Stops listening for pause and resume.
    /// </summary>
    private void OnDisable()
    {
        GameManager.StateChanged -= OnGameStateChanged;
    }

    /// <summary>
    /// Hides the skip hint, then prepares the video and plays it once it can decode
    /// (or leaves it paused if the game was paused while it loaded).
    /// </summary>
    private void Start()
    {
        if (skipHint != null)
        {
            skipHintTargetAlpha = skipHint.alpha;
            skipHint.alpha = 0f;
        }

        // Skip straight to the tutorial until the intro video exists.
        if (videoPlayer.clip == null)
        {
            Leave();
            return;
        }

        videoAudio = videoPlayer.GetTargetAudioSource(0);
        if (videoAudio != null)
        {
            videoAudioVolume = videoAudio.volume;
            videoAudio.volume = 0f;
        }

        Cursor.visible = false;
        videoPlayer.loopPointReached += _ => Leave();
        // Decoding isn't ready on the first frame, so playing immediately skips the start to catch up
        videoPlayer.prepareCompleted += source => source.Play();
        videoPlayer.prepareCompleted += source =>
        {
            if (GameManager.Instance.state == GameManager.GameState.PAUSED) source.Pause();
        };
        videoPlayer.Prepare();
    }

    /// <summary>
    /// Fades the skip hint in a moment into the video, and skips on Enter or Space.
    /// Does nothing while the game is paused or once the next scene is loading.
    /// </summary>
    private void Update()
    {
        if (isLeaving || GameManager.Instance.state == GameManager.GameState.PAUSED) return;

        // Follows the video's own clock, so the fade holds still while the video is paused
        if (skipHint != null)
            skipHint.alpha = Mathf.Clamp01(((float)videoPlayer.time - skipHintDelay) / skipHintFadeDuration) * skipHintTargetAlpha;
        if (videoAudio != null)
            videoAudio.volume = Mathf.Clamp01((float)videoPlayer.time / videoAudioFadeInDuration) * videoAudioVolume;

        Keyboard keyboard = Keyboard.current;
        // Not Escape: GameManager uses it to pause, which freezes the video
        if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
            Leave();
    }

    /// <summary>
    /// Pauses the video (and its audio) when the game pauses, and resumes it from the same
    /// frame when the game resumes. Before the video is ready, Start handles this instead.
    /// </summary>
    /// <param name="oldState">the game state before the change</param>
    /// <param name="newState">the game state after the change</param>
    private void OnGameStateChanged(GameManager.GameState oldState, GameManager.GameState newState)
    {
        if (isLeaving || !videoPlayer.isPrepared) return;

        if (newState == GameManager.GameState.PAUSED)
            videoPlayer.Pause();
        else if (oldState == GameManager.GameState.PAUSED)
            videoPlayer.Play();
    }

    /// <summary>
    /// Fades the video's sound out, then loads the next scene through GameManager.StartFresh,
    /// so that scene's own GameManager (and the level UI nested in it, e.g. the tutorial
    /// prompts) takes over. Skip and the video ending can land on the same frame, so only load once.
    /// </summary>
    private void Leave()
    {
        if (isLeaving) return;
        isLeaving = true;
        StartCoroutine(FadeOutThenLeave());
    }

    /// <summary>
    /// Fades the video's sound to silent over unscaled time (so pausing can't stall it),
    /// then hands over to the next scene.
    /// </summary>
    private IEnumerator FadeOutThenLeave()
    {
        if (videoAudio != null)
        {
            float startVolume = videoAudio.volume;
            for (float t = 0f; t < videoAudioFadeOutDuration; t += Time.unscaledDeltaTime)
            {
                videoAudio.volume = Mathf.Lerp(startVolume, 0f, t / videoAudioFadeOutDuration);
                yield return null;
            }
            videoAudio.volume = 0f;
        }

        GameManager.Instance.StartFresh(nextSceneName);
    }
}