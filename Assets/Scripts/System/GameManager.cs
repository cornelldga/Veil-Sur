using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Threading.Tasks;
using System;
using System.Collections;
using UnityEngine.InputSystem; 
using System.Collections.Generic;

public class GameManager : MonoBehaviour
{
    [SerializeField] DialogueManager dialogueManager;
    public static GameManager Instance { get; private set; }
    public static GameObject PlayerInstance { get; set; }
    public static Camera PlayerCamera { get; set; }

    [Header("Music")]
    [SerializeField] private AudioClip titleMusic;
    [SerializeField] private AudioClip lobbyMusic;
    // Seconds the music fades out when leaving the title, and fades in when a scene's music starts
    private const float menuMusicFadeOutDuration = 1f;
    private const float musicFadeInDuration = 1.5f;
    // True from GoToLevelAfterMusicFade until the scene has loaded, so repeat calls are ignored
    private bool isGoingToLevel;

    [Header("Ambience")]
    [SerializeField] private AudioClip levelOneAmbience;

    [Header("Startup")]
    [SerializeField] private string titleSceneName = "TitleScreen";

    [Header("Game Settings")]

    [Header("Text Scaling")]
    [SerializeField] private float smallTextScale = 0.85f;
    [SerializeField] private float mediumTextScale = 0.95f;
    [SerializeField] private float largeTextScale = 1.05f;

    public enum TextSizePreset
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    private const string TextPresetKey = "TextSizePreset";
    public TextSizePreset CurrentTextPreset { get; private set; } = TextSizePreset.Medium;
    public float TextScale => GetScaleForPreset(CurrentTextPreset);

    private readonly Dictionary<TMP_Text, float> _baseFontSizes = new Dictionary<TMP_Text, float>();

    [Header("Debug Settings")]
    [SerializeField] private bool debugMode = true;
    [SerializeField] private Key reloadKey = Key.Y;

    [SerializeField] GameObject losePanel;
    [SerializeField] private GameOverScreen gameOverScreen;
    private bool isReviving;
    [SerializeField] private AudioClip flatlineClip;
    [Tooltip("Seconds the player takes to turn and face the mutant that caught them")]
    [SerializeField, Min(0f)] private float loseTurnDuration = 0.3f;

    [Header("Level Info")]
    public string currentSceneName;
    private int currentLevelIndex;

    /// <summary>True only for the scene load from the tutorial into Level One.</summary>
    public bool ShowLevelOneIntroduction { get; private set; }

    private GameState _state = GameState.DEFAULT;
    public GameState state
    {
        get => _state;
        set => RequestStateChange(value);
    }

    private GameState _stateBeforePause = GameState.DEFAULT;

    public enum GameState
    {
        MAIN_MENU,
        PAUSED,
        DEFAULT,
        CAMERA,
        NOTEBOOK,
        LOST
    }
    
    private const string SensitivityKey = "MouseSensitivity";
    public float MouseSensitivity { get; private set; } = 1f;
    /// <summary>
    /// Player's pose relative to the Elevator
    /// </summary>
    public Pose ArrivalPose { get; set; }
    private bool hasLost = false;
    public void SetMouseSensitivity(float value)
    {
        MouseSensitivity = value;
        PlayerPrefs.SetFloat(SensitivityKey, value);
    }

    private const string SkipJumpscaresKey = "SkipJumpscares";
    public bool SkipJumpscares { get; private set; }

    /// <summary>
    /// Saved to PlayerPrefs so the choice survives restarts. Hooked to the settings toggle.
    /// </summary>
    /// <param name="skip">true skips jumpscares</param>
    public void SetSkipJumpscares(bool skip)
    {
        SkipJumpscares = skip;
        PlayerPrefs.SetInt(SkipJumpscaresKey, skip ? 1 : 0);
    }

    /// <summary>
    /// Fired after every state change as (oldState, newState). UIManager listens to this.
    /// </summary>
    public static event Action<GameState, GameState> StateChanged;

    private const string RebindsKey = "InputRebinds";
    private static PlayerControls _controls;

    /// <summary>
    /// The one shared PlayerControls instance. Created on first use, with any saved
    /// rebinds applied, so it doesn't matter which script asks for it first.
    /// </summary>
    public static PlayerControls Controls
    {
        get
        {
            if (_controls == null)
            {
                _controls = new PlayerControls();
                string json = PlayerPrefs.GetString(RebindsKey, "");
                if (!string.IsNullOrEmpty(json))
                    _controls.asset.LoadBindingOverridesFromJson(json);
            }
            return _controls;
        }
    }

    public static void SaveBindings()
    {
        PlayerPrefs.SetString(RebindsKey, Controls.asset.SaveBindingOverridesAsJson());
        PlayerPrefs.Save();
    }

    public static void ResetBindings()
    {
        Controls.asset.RemoveAllBindingOverrides();
        PlayerPrefs.DeleteKey(RebindsKey);
    }

    private float GetScaleForPreset(TextSizePreset preset)
    {
        return preset switch
        {
            TextSizePreset.Small => smallTextScale,
            TextSizePreset.Large => largeTextScale,
            _ => mediumTextScale
        };
    }

    public void SetTextSizePreset(int presetIndex)
    {
        SetTextSizePreset((TextSizePreset)Mathf.Clamp(presetIndex, 0, 2));
    }

    public void SetTextSizePreset(TextSizePreset preset)
    {
        CurrentTextPreset = preset;
        PlayerPrefs.SetInt(TextPresetKey, (int)preset);

        foreach (var kvp in _baseFontSizes)
        {
            if (kvp.Key != null)
            {
                ApplyScaleToText(kvp.Key);
            }
        }
    }

    public void RegisterAndScaleAllText()
    {
        // Remove destroyed objects from previous scenes instead of wiping persistent ones
        var deadKeys = new List<TMP_Text>();
        foreach (var key in _baseFontSizes.Keys)
        {
            if (key == null) deadKeys.Add(key);
        }
        foreach (var key in deadKeys)
        {
            _baseFontSizes.Remove(key);
        }

        TMP_Text[] allTexts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include);

        foreach (TMP_Text tmp in allTexts)
        {
            RegisterText(tmp);
        }
    }

    /// <summary>
    /// Registers a single TMP_Text element (useful for dynamically spawned tutorial prompts),
    /// enables word wrapping, and applies the active text size preset.
    /// </summary>
    public void RegisterText(TMP_Text tmp)
    {
        if (tmp == null) return;

        if (!_baseFontSizes.ContainsKey(tmp))
        {
            _baseFontSizes[tmp] = tmp.fontSize;
        }

        tmp.textWrappingMode = TextWrappingModes.Normal;
        ApplyScaleToText(tmp);
    }

    private void ApplyScaleToText(TMP_Text tmp)
    {
        float baseSize = _baseFontSizes[tmp];
        tmp.fontSize = baseSize * TextScale;

        if (tmp.enableAutoSizing)
        {
            tmp.fontSizeMax = baseSize * TextScale;
        }
    }

    public static bool IsRebinding { get; set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject); // Clear duplicates out of the scene
            return;
        }

        Instance = this;

        MouseSensitivity = PlayerPrefs.GetFloat(SensitivityKey, 1f);
        SkipJumpscares = PlayerPrefs.GetInt(SkipJumpscaresKey, 0) == 1;
        CurrentTextPreset = (TextSizePreset)Mathf.Clamp(
            PlayerPrefs.GetInt(TextPresetKey, (int)TextSizePreset.Medium), 0, 2);

        // Keeps this object alive when switching scenes
        DontDestroyOnLoad(gameObject);

        InitializeGame();
    }
    
    private void OnEnable()
    {
        if (Instance != null && Instance != this) return; // duplicate about to be destroyed
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ShowLevelOneIntroduction = currentSceneName == "TutorialLevel" && scene.name == "LevelOne";
        currentSceneName = scene.name;
        isGoingToLevel = false;
        // undo the lose state, e.g. after loading the last save from the lose panel
        if (hasLost && !isReviving)
        {
            if (losePanel != null)
            {
                losePanel.SetActive(false);
                Transform staminaTransform = losePanel.transform.parent != null 
                    ? losePanel.transform.parent.Find("StaminaUI") 
                    : null;

                staminaTransform?.gameObject.SetActive(true);
            }

            if (gameOverScreen != null) gameOverScreen.Hide();
            UIManager.Instance.HideJumpscare();
            SetState(GameState.DEFAULT); // handles timeScale too
        }
        if (!isReviving) hasLost = false;

        if (scene.name == titleSceneName)
            SetState(GameState.MAIN_MENU);        // entering the title scene
        else if (_state == GameState.MAIN_MENU)
            SetState(GameState.DEFAULT);          // leaving the title scene

        // Each scene starts with empty photo storage, remove this if you want to keep photos between scenes
        if (PhotoStorage.Instance != null) PhotoStorage.Instance.ClearAll();

        SaveManager.Instance.SpawnDeathMarkers(scene.name);
        HandleSceneAmbience(scene.name);
        
        RegisterAndScaleAllText();
    }

    private void HandleSceneAmbience(string sceneName)
    {
        AudioManager.Instance.StopAmbience();

        if (sceneName == "LevelOne")
            AudioManager.Instance.PlayAmbience(levelOneAmbience);
    }

    private void Update()
    {
        if (debugMode)
        {
            HandleDebugInput();
        }
        
        var kb = Keyboard.current;
        if (kb == null || _state == GameState.MAIN_MENU || IsRebinding) return;

        if (kb.escapeKey.wasPressedThisFrame)
            HandleEscape();
    }

    /// <summary>
    /// One-time setup for the GameManager that survives. The first scene's music starts in Start.
    /// </summary>
    private void InitializeGame()
    {
        Debug.Log("GameManager Initialized. Setting up systems...");
        // Setup sound, saving profiles, loading data, etc.
    }

    /// <summary>
    /// Starts the first scene's music. Done here rather than in Awake because AudioManager
    /// cancels music fades on scene load, which happens after Awake but before Start.
    /// </summary>
    private void Start()
    {
        if (Instance != this) return; // duplicate about to be destroyed
        HandleSceneMusic(SceneManager.GetActiveScene().name);
        RegisterAndScaleAllText();
    }

    /// <summary>
    /// Fades the music out, then loads the scene. Calls made while one is already in
    /// progress are ignored, so a double-clicked button only loads once.
    /// </summary>
    /// <param name="sceneName">the scene to load, which must be in Build Settings</param>
    public void GoToLevelAfterMusicFade(string sceneName)
    {
        if (isGoingToLevel) return;
        isGoingToLevel = true;
        StartCoroutine(GoToLevelAfterMusicFadeRoutine(sceneName));
    }

    /// <summary>
    /// Waits for the music to fade out (unscaled time), then loads the scene.
    /// </summary>
    /// <param name="sceneName">the scene to load</param>
    private IEnumerator GoToLevelAfterMusicFadeRoutine(string sceneName)
    {
        yield return AudioManager.Instance.FadeOutMusic(menuMusicFadeOutDuration, true);
        GoToLevel(sceneName);
    }

    /// <summary>
    /// Loads a scene after discarding this GameManager, so the new scene's own GameManager
    /// takes over exactly as if that scene had been the first one run. Only for leaving the
    /// intro cutscene: anything stored on this GameManager is lost, so the elevator keeps
    /// using PreloadScene.
    /// </summary>
    /// <param name="sceneName">the scene to load, which must be in Build Settings</param>
    public void StartFresh(string sceneName)
    {
        // The new GameManager starts unpaused without calling SetState, so undo a pause here
        Time.timeScale = 1f;
        Instance = null;
        Destroy(gameObject);
        SceneManager.LoadScene(sceneName);
    }

    public async void GoToLevel(string sceneName)
    {
        await LoadSceneAsync(sceneName);
    }
    
    /// <summary>
    /// Loads a scene by name and completes once the new scene is active.
    /// Returns false if the scene isn't in Build Settings.
    /// </summary>
    public async Task<bool> LoadSceneAsync(string sceneName)
    {
        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
        if (op == null)
        {
            Debug.LogError($"Scene '{sceneName}' could not be loaded. Is it in Build Settings?");
            return false;
        }

        while (!op.isDone)
            await Task.Yield();

        HandleSceneMusic(sceneName);
        return true;
    }

    private void HandleEscape()
    {
        if (_state == GameState.LOST) return;
        if (_state == GameState.NOTEBOOK)
        {
            var notebook = UIManager.Instance.Notebook;
            if (notebook != null && notebook.IsPhotoPreviewOpen)
                notebook.ClosePhotoPreview();     // enlarged photo -> normal notebook view
            else
                SetState(GameState.DEFAULT);      // notebook -> game
        }
        else
            TogglePause();
    }

    /// <summary>
    /// True when the Player is loading in the new scene 
    /// by elevator (post-Tutorial). The Elevator in the next scene
    /// will read this.
    /// </summary>
    public bool ArrivingByElevator { get; set; }

    private AsyncOperation preloadOperation;
    private string preloadSceneName;

    /// <summary>
    /// True when the PreloadScene has finished loading.
    /// Progress above 90% is held until the scene transition is activated.
    /// </summary>
    public bool IsScenePreloaded => preloadOperation != null && preloadOperation.progress >= 0.9f;

    /// <summary>
    /// Start loading the scene in the background BUT DONT switch
    /// (this is the prime difference from LoadScene and GoToLevel).
    /// Call ActivatePreloadedScene() to transition to the next scene.
    /// </summary>
    /// <param name="sceneName">String of the scene to load</param>
    public void PreloadScene(string sceneName)
    {
        if (preloadOperation != null) return;

        preloadOperation = SceneManager.LoadSceneAsync(sceneName);
        if (preloadOperation == null)
        {
            Debug.LogError($"Scene '{sceneName} was not loaded. Check Build Settings and names");
            return;
        }
        preloadOperation.allowSceneActivation = false; // will not switch to scene

        preloadSceneName = sceneName;
    }

    /// <summary>
    /// Activate the preloaded scene.
    /// May pivot to the modern Unity Awaitable. Need to look into this.
    /// </summary>
    public async Task ActivatePreloadedScene()
    {
        if (preloadOperation == null) return; // nothing to activate

        AsyncOperation op = preloadOperation;
        preloadOperation = null;

        op.allowSceneActivation = true;

        while (!op.isDone)
        {
            await Task.Yield();
        }
    }

    /// <summary>
    /// Requests the game manager to change the state.
    /// There is no guarantee that the change actually happens.
    /// </summary>
    /// <param name="newState">the state you want to change to</param>
    public void RequestStateChange(GameState newState)
    {
        // While paused, only TogglePause can leave the state. This stops things like
        // releasing right-click (which sets DEFAULT) from silently unpausing the game.
        if (_state == GameState.PAUSED && newState != GameState.PAUSED) return;
        if (_state == GameState.LOST) return;
        SetState(newState);
    }

     /// <summary>
     /// Pause/resume. Resume returns to whatever state you paused from.
     /// </summary>
    public void TogglePause()
    {
        SetState(_state == GameState.PAUSED ? _stateBeforePause : GameState.PAUSED);
    }
 
    /// <summary>
    /// The only place _state is actually written.
    /// </summary>
    /// <param name="newState"></param>
    private void SetState(GameState newState)
    {
        if (newState == _state) return;
 
        GameState old = _state;
        if (newState == GameState.PAUSED) _stateBeforePause = old;
 
        _state = newState;
        Time.timeScale = (newState == GameState.PAUSED || newState == GameState.LOST) ? 0f : 1f;
 
        StateChanged?.Invoke(old, newState);
    }

    /// <summary>
    /// Plays the catching mutant's jumpscare, then the game over video sequence.
    /// Only the first call per run does anything.
    /// </summary>
    /// <param name="frames">the jumpscare frames of the mutant that caught the player</param>
    /// <param name="fps">playback speed of the jumpscare frames</param>
    /// <param name="audio">the jumpscare sound of the mutant that caught the player</param>
    /// <param name="mutant">the mutant that caught the player</param>
    public void LoseGame(Sprite[] frames, float fps, AudioClip audio, GameObject mutant)
    {
        if (hasLost) return;
        hasLost = true;
        if (PlayerInstance != null)
        {
            SaveManager.Instance.RecordDeath(
                CurrentLevelName(),
                PlayerInstance.transform.position,
                PlayerInstance.transform.eulerAngles.y);
        }
        StartCoroutine(LoseSequence(frames, fps, audio, mutant));
    }

    /// <summary>
    /// Freezes the game and removes player control, waits for the jumpscare
    /// to finish, then shows the lose panel.
    /// </summary>
    /// <param name="frames">the jumpscare frames to play</param>
    /// <param name="fps">playback speed of the jumpscare frames</param>
    /// <param name="audio">the jumpscare sound, skipped along with the frames</param>
    /// <param name="mutant">the mutant to turn toward, then hide</param>
    private IEnumerator LoseSequence(Sprite[] frames, float fps, AudioClip audio, GameObject mutant)
    {
        PlayerInstance.GetComponent<PlayerState>().SetPlayerHasControl(false);
        SetState(GameState.LOST); // also sets timeScale to 0
        AudioManager.Instance.StopMusic();

        if (losePanel != null && losePanel.transform.parent != null)
        {
            Transform staminaTransform = losePanel.transform.parent.Find("StaminaUI");
            staminaTransform?.gameObject.SetActive(false);
        }

        if (!SkipJumpscares)
        {
            yield return TurnPlayerToward(mutant.transform.position);
            mutant.SetActive(false);
            AudioSource jumpscareSource = AudioManager.Instance.PlaySfxAttached(audio, PlayerCamera.transform);
            yield return UIManager.Instance.PlayJumpscare(frames, fps);
            if (jumpscareSource != null) jumpscareSource.Stop();
        }

        AudioManager.Instance.PlayUISFX(flatlineClip);
        if (gameOverScreen != null)
        {
            UIManager.Instance.HideJumpscare();
            yield return gameOverScreen.PlayUntilReviveRequested();
            Task revive = RevivePlayerAsync();
            while (!revive.IsCompleted) yield return null;
            yield return gameOverScreen.PlayEnterClip();
            isReviving = false;
            hasLost = false;
            gameOverScreen.Hide();
            Transform stamina = losePanel.transform.parent?.Find("StaminaUI");
            stamina?.gameObject.SetActive(true);
            SetState(GameState.DEFAULT);
            yield break;
        }

        losePanel.SetActive(true);
        // free the cursor so the lose panel's buttons can be clicked
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private async Task RevivePlayerAsync()
    {
        isReviving = true;
        try
        {
            bool restored = SaveManager.Instance != null
                && SaveManager.Instance.HasCurrentLevelSave()
                && await SaveManager.Instance.LoadGameAsync();
            if (!restored)
                await LoadSceneAsync(CurrentLevelName());
        }
        catch (Exception)
        {
            // Reload if a damaged save could not be restored.
            await LoadSceneAsync(CurrentLevelName());
        }
    }

    /// <summary>
    /// Turns the player to face a point and levels their view.
    /// Uses real time so it still runs while the game is frozen.
    /// </summary>
    /// <param name="target">the world position to face</param>
    private IEnumerator TurnPlayerToward(Vector3 target)
    {
        FirstPersonController controller = PlayerInstance.GetComponent<FirstPersonController>();
        Vector3 toTarget = target - PlayerInstance.transform.position;
        float startYaw = controller.Yaw;
        float startPitch = controller.Pitch;
        float endYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;

        for (float elapsed = 0f; elapsed < loseTurnDuration; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / loseTurnDuration);
            controller.SetLook(Mathf.LerpAngle(startYaw, endYaw, t), Mathf.Lerp(startPitch, 0f, t));
            yield return null;
        }

        controller.SetLook(endYaw, 0f);
    }

    /// <summary>
    /// Plays the correct music clip based on the scene, fading the lobby music in.
    /// </summary>
    /// <param name="sceneName">the scene we're transitioning to</param>
    private void HandleSceneMusic(string sceneName)
    {
        switch (sceneName)
        {
            case "TitleScreen":
                AudioManager.Instance.FadeInMusic(titleMusic, musicFadeInDuration);
                break;
            case "TutorialLevel":
                AudioManager.Instance.FadeInMusic(lobbyMusic, musicFadeInDuration);
                break;

            // The video carries its own sound, so the title music has to stop
            case "IntroCutscene":
                AudioManager.Instance.StopMusic();
                break;

            // Lobby music only carries into LevelOne through the elevator ride (which doesn't
            // come through here). Loading it any other way, e.g. from a save, starts it quiet.
            case "LevelOne":
                AudioManager.Instance.StopMusic();
                break;

            default:
                Debug.LogWarning($"No music assigned for scene: {sceneName}");
                break;
        }
    }

    /// <summary>
    /// Returns the name of the current scene.
    /// </summary>
    public string CurrentLevelName()
    {
        return SceneManager.GetActiveScene().name;
    }


    /// <summary>
    /// To be called by levels when they are done, asking the game to load the next level.
    /// </summary>
    public void NextLevel()
    {
        int next = SceneManager.GetActiveScene().buildIndex + 1;

        if (next < SceneManager.sceneCountInBuildSettings)
            SceneManager.LoadScene(next);
    }

    /// <summary>
    /// Loads a level based on its build index.
    /// </summary>
    public void LoadLevel(int levelNumber)
    {
        if (levelNumber < 0 || levelNumber >= SceneManager.sceneCountInBuildSettings)
        {
            Debug.LogError($"Level index {levelNumber} is out of range.");
            return;
        }

        SceneManager.LoadScene(levelNumber);
    }

    public float GetPlayerStamina()
    {
        if (PlayerInstance == null)
        {
            return 0f;
        }

        StaminaController stamina = PlayerInstance.GetComponent<StaminaController>();
        if (stamina == null)
        {
            return 0f;
        }

        return stamina.currentStamina;
    }

    public float GetStaminaPercentage()
    {
        if (PlayerInstance == null)
        {
            return 1f;
        }

        StaminaController stamina = PlayerInstance.GetComponent<StaminaController>();

        if (stamina == null)
        {
            return 1f;
        }

        return stamina.StaminaPercent;
    }

    private void HandleDebugInput()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || hasLost) return;

        // Uses the serialized Key enum from the Inspector
        if (keyboard[reloadKey].wasPressedThisFrame)
        {
            RestartCurrentScene();
        }
    }

    private void RestartCurrentScene()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

}
