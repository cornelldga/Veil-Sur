using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Video;

public class IntroCutscene : MonoBehaviour
{
    [SerializeField] private VideoPlayer videoPlayer;
    [SerializeField] private string nextSceneName = "TutorialLevel";

    private bool isLeaving;

    private void Start()
    {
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
        videoPlayer.Prepare();
    }

    private void Update()
    {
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