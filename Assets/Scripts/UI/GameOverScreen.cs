using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>Runs the death overlay in real time while gameplay is frozen.</summary>
public class GameOverScreen : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private RawImage videoImage;
    [SerializeField] private Button reviveButton;
    [SerializeField] private VideoClip exitClip;
    [SerializeField] private VideoClip loopClip;
    [SerializeField] private VideoClip enterClip;
    [SerializeField, Range(0f, 1f)] private float clipVolume = 0.15f;

    private VideoPlayer player;
    private RenderTexture videoTexture;
    private bool pressed;
    private bool finished;
    private bool failed;
    private bool hasFrame;

    private void InitializePlayer()
    {
        if (player != null) return;

        videoImage.color = Color.black;

        player = videoImage.gameObject.AddComponent<VideoPlayer>();
        player.playOnAwake = false;
        int width = exitClip != null ? (int)exitClip.width : 1920;
        int height = exitClip != null ? (int)exitClip.height : 1080;
        videoTexture = new RenderTexture(width, height, 0);
        videoTexture.Create();
        videoImage.texture = videoTexture;
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = videoTexture;
        player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
        player.audioOutputMode = VideoAudioOutputMode.Direct;
        player.waitForFirstFrame = true;
        player.skipOnDrop = false;
        player.loopPointReached += OnClipFinished;
        player.errorReceived += OnVideoError;
        player.sendFrameReadyEvents = true;
        player.frameReady += OnFrameReady;

        reviveButton.onClick.AddListener(() => pressed = true);
        reviveButton.gameObject.SetActive(false);
    }

    public IEnumerator PlaySequence()
    {
        InitializePlayer();
        panel.SetActive(true);
        panel.transform.SetAsLastSibling();
        pressed = false;
        reviveButton.gameObject.SetActive(false);
        Cursor.visible = false;

        yield return PlayClip(exitClip, false);
        yield return PlayClip(loopClip, true);

        reviveButton.gameObject.SetActive(true);
        reviveButton.Select();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        yield return new WaitUntil(() => pressed);

        reviveButton.gameObject.SetActive(false);
        Cursor.visible = false;
        yield return PlayClip(enterClip, false);
        // Hold the final frame over the scene reload until the save is restored.
    }

    private IEnumerator PlayClip(VideoClip clip, bool loop)
    {
        if (clip == null)
        {
            Debug.LogWarning("Game over video is missing.", this);
            yield break;
        }

        player.Stop();
        finished = false;
        failed = false;
        hasFrame = false;
        player.clip = clip;
        player.isLooping = loop;
        player.Prepare();
        float deadline = Time.realtimeSinceStartup + 15f;
        while (!player.isPrepared && !failed && Time.realtimeSinceStartup < deadline)
            yield return null;

        if (!player.isPrepared || failed)
        {
            Debug.LogWarning($"Could not prepare game over video '{clip.name}'.", this);
            yield break;
        }

        for (ushort track = 0; track < player.audioTrackCount; track++)
            player.SetDirectAudioVolume(track, clipVolume);

        player.Play();
        // Wait for an actual decoded frame before replacing the previous image.
        deadline = Time.realtimeSinceStartup + 15f;
        while (!hasFrame && !failed && !finished && Time.realtimeSinceStartup < deadline)
            yield return null;
        if (hasFrame) videoImage.color = Color.white;

        if (!loop)
        {
            deadline = Time.realtimeSinceStartup + (float)clip.length + 15f;
            while (!finished && !failed && Time.realtimeSinceStartup < deadline)
                yield return null;
        }
    }

    public void Hide()
    {
        if (player != null) player.Stop();
        if (reviveButton != null) reviveButton.gameObject.SetActive(false);
        panel.SetActive(false);
    }

    private void OnClipFinished(VideoPlayer source)
    {
        if (!source.isLooping) finished = true;
    }

    private void OnFrameReady(VideoPlayer source, long frame)
    {
        hasFrame = true;
    }

    private void OnDestroy()
    {
        if (player != null)
        {
            player.Stop();
            player.targetTexture = null;
            player.loopPointReached -= OnClipFinished;
            player.errorReceived -= OnVideoError;
            player.frameReady -= OnFrameReady;
        }
        if (videoTexture != null)
        {
            videoTexture.Release();
            Destroy(videoTexture);
        }
    }

    private void OnVideoError(VideoPlayer source, string message)
    {
        failed = true;
        Debug.LogWarning($"Game over video playback failed: {message}", this);
    }
}
