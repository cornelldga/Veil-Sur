using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Video;

public class IntroCutscene : MonoBehaviour
{
    [SerializeField] private VideoPlayer videoPlayer;
    [SerializeField] private string nextSceneName = "TutorialLevel";
    [Tooltip("Optional \"Press Enter or Space to skip\" text. Fades in to the opacity set on its color once the video starts.")]
    [SerializeField] private TMP_Text skipHint;

    private bool isLeaving;
    // Seconds after the video starts before the skip hint fades in, and how long the fade takes
    private const float skipHintDelay = 1.5f;
    private const float skipHintFadeDuration = 0.5f;
    private float skipHintTargetAlpha;
    private float skipHintStartTime = -1f;

    /// <summary>
    /// Hides the skip hint, then prepares the video and plays it once it can decode.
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

        Cursor.visible = false;
        videoPlayer.loopPointReached += _ => Leave();
        // Decoding isn't ready on the first frame, so playing immediately skips the start to catch up
        videoPlayer.prepareCompleted += source => source.Play();
        videoPlayer.started += _ => skipHintStartTime = Time.unscaledTime;
        videoPlayer.Prepare();
    }

    /// <summary>
    /// Fades the skip hint in a moment after the video starts, and skips on Enter or Space.
    /// </summary>
    private void Update()
    {
        if (skipHint != null && skipHintStartTime >= 0f)
            skipHint.alpha = Mathf.Clamp01((Time.unscaledTime - skipHintStartTime - skipHintDelay) / skipHintFadeDuration) * skipHintTargetAlpha;

        Keyboard keyboard = Keyboard.current;
        // Not Escape: GameManager uses it to pause, which freezes the video
        if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
            Leave();
    }

    /// <summary>
    /// Loads the next scene through GameManager.StartFresh, so that scene's own GameManager
    /// (and the level UI nested in it, e.g. the tutorial prompts) takes over.
    /// Skip and the video ending can land on the same frame, so only load once.
    /// </summary>
    private void Leave()
    {
        if (isLeaving) return;
        isLeaving = true;
        GameManager.Instance.StartFresh(nextSceneName);
    }
}