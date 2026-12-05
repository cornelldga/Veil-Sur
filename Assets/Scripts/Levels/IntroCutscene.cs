// Intro Cutscene: plays the intro video, then loads the tutorial when the video ends or the player
// skips with Enter/Space. Shows a "Press Enter or Space to skip" hint that fades out after a few
// seconds and comes back on any input, and pauses the video and its sound with the game.

using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Video;

public class IntroCutscene : MonoBehaviour
{
    [Tooltip("The VideoPlayer that plays the intro video.")]
    [SerializeField] private VideoPlayer videoPlayer;
    [Tooltip("Scene to load when the video ends or is skipped.")]
    [SerializeField] private string nextSceneName = "TutorialLevel";
    [Tooltip("Optional CanvasGroup on the skip hint box (background + text).")]
    [SerializeField] private CanvasGroup skipHint;
    [Tooltip("Seconds the skip hint stays fully visible before fading out. Any key, click, or controller button restarts it.")]
    [SerializeField] private float skipHintVisibleDuration = 3f;

    private bool isLeaving;
    // Seconds into the video before the skip hint first fades in, and how long each fade takes
    private const float skipHintDelay = 1.5f;
    private const float skipHintFadeDuration = 0.5f;
    private float skipHintTargetAlpha;
    // 0 = hidden, 1 = fully shown
    private float skipHintLevel;
    // Seconds left before the hint fades out
    private float skipHintTimeLeft;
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
            skipHintTimeLeft = skipHintVisibleDuration;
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
    /// Fades the skip hint and the video's sound, and skips on Enter or Space.
    /// Does nothing while the game is paused or once the next scene is loading.
    /// </summary>
    private void Update()
    {
        if (isLeaving || GameManager.Instance.state == GameManager.GameState.PAUSED) return;

        if (skipHint != null && videoPlayer.time >= skipHintDelay)
            UpdateSkipHint();
        if (videoAudio != null)
            videoAudio.volume = Mathf.Clamp01((float)videoPlayer.time / videoAudioFadeInDuration) * videoAudioVolume;

        Keyboard keyboard = Keyboard.current;
        // Not Escape: GameManager uses it to pause, which freezes the video
        if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
            Leave();
    }

    /// <summary>
    /// Fades the skip hint in, holds it for skipHintVisibleDuration, then fades it out.
    /// Any input restarts the hold, which fades it back in if it was hidden.
    /// </summary>
    private void UpdateSkipHint()
    {
        if (AnyInputPressed()) skipHintTimeLeft = skipHintVisibleDuration;
        if (skipHintLevel >= 1f) skipHintTimeLeft -= Time.deltaTime;

        float target = skipHintTimeLeft > 0f ? 1f : 0f;
        skipHintLevel = Mathf.MoveTowards(skipHintLevel, target, Time.deltaTime / skipHintFadeDuration);
        skipHint.alpha = skipHintLevel * skipHintTargetAlpha;
    }

    /// <summary>
    /// Checks for a keyboard key (except Escape, which pauses), mouse click, or controller button this frame.
    /// </summary>
    /// <returns>true if any of them was pressed this frame</returns>
    private bool AnyInputPressed()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.anyKey.wasPressedThisFrame && !keyboard.escapeKey.wasPressedThisFrame)
            return true;

        Mouse mouse = Mouse.current;
        if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
            return true;

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null)
        {
            foreach (InputControl control in gamepad.allControls)
            {
                if (control is ButtonControl button && button.wasPressedThisFrame) return true;
            }
        }

        return false;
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
    /// <returns>the coroutine that runs the fade</returns>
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