using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

public class SaveManager : MonoBehaviour
{
    [System.Serializable]
    public class PhotoSaveData
    {
        public string fileName;
        public string subjectId;
        public int slot;
        public string photoId;
        public string Id => string.IsNullOrEmpty(photoId) ? fileName : photoId;
    }

    [System.Serializable]
    public class QuestionSaveData
    {
        public string questionId;
        public bool isCorrect;
        // notebook page the question is unlocked on, -1 if it isn't unlocked
        public int unlockedPage = -1;
        public List<PhotoSaveData> photos = new();
        public PhotoSaveData photo; // Legacy saves stored only the first slot here.
    }

    [Serializable]
    private class DeathNotebook
    {
        public List<QuestionSaveData> questions = new();
    }

    [System.Serializable]
    public class PuzzleSaveData
    {
        public string puzzleId;
        public bool hasBeenInteractedWith;
    }

    [System.Serializable]
    public class DeathMarkerSaveData
    {
        public string sceneName;
        public Vector3 position;
        public float yaw;
    }

    [System.Serializable]
    public class SaveData
    {
        public string sceneName;
        public Vector3 playerPosition;
        public Quaternion playerRotation = Quaternion.identity;
        public float cameraVerticalLook;
        public List<PhotoSaveData> photos = new();
        public List<QuestionSaveData> questions = new();
        public List<PuzzleSaveData> puzzles = new();
        public bool tutorialStarted;
        public int tutorialStep;
        public List<string> playedDialogue = new();
        public List<DeathMarkerSaveData> deathMarkers = new();
    }
    string savePath;
    private bool loadingCheckpoint;
    private static string PhotoFolder => Path.Combine(Application.persistentDataPath, "Photos");

    public static SaveManager Instance;
    [Header("Death Markers")]
    [SerializeField] private GameObject deathMarkerPrefab;
    [SerializeField, Min(1)] private int maxMarkersPerLevel = 2;

    // oldest first. Lives in memory so loading a save never rolls it back
    private List<DeathMarkerSaveData> deathMarkers = new();
    private void Awake()
    {
        // GameManager destroys duplicate copies of its prefab, so don't let one take over Instance
        if (Instance != null && Instance != this)
            return;

        controls = new PlayerControls();
        Instance = this;
        savePath = Application.persistentDataPath + "/save.json";
        //uncomment to see where the save file went
        //print(savePath);
        if (File.Exists(savePath))
        {
            SaveData saved = JsonUtility.FromJson<SaveData>(File.ReadAllText(savePath));
            if (saved != null && saved.deathMarkers != null)
                deathMarkers = saved.deathMarkers;
        }
    }

    /// <summary>
    /// Saves the game to the file name chosen by the player
    /// </summary>
    public void SaveGame()
    {
        SaveData data = new SaveData();

        data.sceneName = GameManager.Instance.CurrentLevelName();

        GameObject player = GameManager.PlayerInstance;
        if (player != null)
        {
            data.playerPosition = player.transform.position;
            data.playerRotation = player.transform.rotation;

            FirstPersonController fpc = player.GetComponent<FirstPersonController>();
            if (fpc != null) data.cameraVerticalLook = fpc.VerticalLook;
        }

        string photoFolder = PhotoFolder;

        if (!Directory.Exists(photoFolder))
            Directory.CreateDirectory(photoFolder);

        // Only clear checkpoint images. The death notebook has its own subfolders.
        foreach (string file in Directory.GetFiles(photoFolder))
            File.Delete(file);

        for (int i = 0; i < PhotoStorage.Instance.Photos.Count; i++)
        {
            PhotoSaveData savePhoto = SavePhoto(PhotoStorage.Instance.Photos[i], photoFolder, $"photo_{i}.png", i);
            if (savePhoto != null)
                data.photos.Add(savePhoto);
        }

        // Save question progress and keep solved answers' photos in their original slots.
        if (LevelQuestions.Current != null)
        {
            foreach (QuestionDefinition question in LevelQuestions.Current.AllQuestions())
                data.questions.Add(SaveQuestion(question, $"question_{data.questions.Count}"));

            foreach (PuzzleInteractable puzzle in LevelQuestions.Current.AllPuzzles())
            {
                data.puzzles.Add(new PuzzleSaveData
                {
                    puzzleId = SaveId(puzzle),
                    hasBeenInteractedWith = puzzle.HasBeenInteractedWith
                });
            }
        }

        if (TutorialManager.Instance != null)
        {
            data.tutorialStarted = TutorialManager.Instance.TutorialStarted;
            data.tutorialStep = TutorialManager.Instance.Step;
        }

        if (DialogueManager.Instance != null)
            data.playedDialogue = DialogueManager.Instance.GetPlayedSections();

        data.deathMarkers = new List<DeathMarkerSaveData>(deathMarkers);
        string json = JsonUtility.ToJson(data, true);
        File.WriteAllText(savePath, json);
    }

    /// <summary>
    /// Loads the game from the current save file. If no save exists, creates a new one
    /// </summary>
    public async void LoadGame()
    {
        // The death overlay owns loading while the game is lost.
        if (GameManager.Instance.state == GameManager.GameState.LOST) return;
        await LoadGameAsync();
    }

    public async Task<bool> LoadGameAsync()
    {
        if (loadingCheckpoint || !File.Exists(savePath))
        {
            return false;
        }
        string json = File.ReadAllText(savePath);

        SaveData data = JsonUtility.FromJson<SaveData>(json);
        // saves from before scenes were saved by name have no sceneName
        if (data == null || string.IsNullOrEmpty(data.sceneName))
        {
            Debug.LogWarning("Save file is missing a scene name, ignoring it.");
            return false;
        }

        loadingCheckpoint = true;
        try
        {
            if (!await GameManager.Instance.LoadSceneAsync(data.sceneName))
                return false;

            GameObject player = GameManager.PlayerInstance;
            player.SetActive(false);
            player.transform.position = data.playerPosition;
            player.transform.rotation = data.playerRotation;
            player.SetActive(true);

            FirstPersonController fpc = player.GetComponent<FirstPersonController>();
            if (fpc != null) fpc.SetVerticalLook(data.cameraVerticalLook);

            // Wait for the notebook bindings and dialogue to initialize in Start.
            await Awaitable.NextFrameAsync();
            LoadPuzzleProgress(data);
            RestoreNotebook(data);

            if (DialogueManager.Instance != null)
                DialogueManager.Instance.RestorePlayedSections(data.playedDialogue);

            if (TutorialManager.Instance != null)
                TutorialManager.Instance.RestoreProgress(data.tutorialStep, data.tutorialStarted);
            return true;
        }
        finally
        {
            loadingCheckpoint = false;
        }
    }

    internal async void RestoreNotebookOnSceneStart(LevelQuestions level)
    {
        if (loadingCheckpoint) return;

        await Awaitable.NextFrameAsync();
        if (!loadingCheckpoint && level != null && LevelQuestions.Current == level)
            RestoreNotebook(new SaveData { sceneName = level.gameObject.scene.name });
    }

    private void RestoreNotebook(SaveData data)
    {
        try
        {
            MergeDeathNotebook(data);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Couldn't read solved answers for '{data.sceneName}': {exception.Message}");
        }

        if (data.questions.Count == 0 && data.photos.Count == 0) return;
        LoadPhotos(data);
        LoadQuestionProgress(data);
    }

    private void LoadPhotos(SaveData data)
    {
        string photoFolder = PhotoFolder;

        // question photos first: each one passes through storage and is moved out to its question,
        // so they never take up the storage slots the stored photos need
        LoadQuestionPhotos(data, photoFolder);

        foreach (PhotoSaveData savePhoto in data.photos)
        {
            Photo photo = LoadPhoto(savePhoto, photoFolder);
            if (photo != null && !PhotoStorage.Instance.AddPhoto(photo))
                DestroyPhoto(photo);
        }
    }

    private void LoadQuestionPhotos(SaveData data, string photoFolder)
    {
        if (data.questions.Count == 0)
            return;

        if (LevelQuestions.Current == null)
        {
            Debug.LogWarning("No LevelQuestions in the loaded level, skipping question photos.");
            return;
        }

        Dictionary<string, QuestionDefinition> questions = FindQuestions();

        foreach (QuestionSaveData saveQuestion in data.questions)
        {
            if (!saveQuestion.isCorrect) continue;
            if (!questions.TryGetValue(saveQuestion.questionId, out QuestionDefinition question))
            {
                Debug.LogWarning($"Saved question '{saveQuestion.questionId}' no longer exists, skipping it.");
                continue;
            }

            if (saveQuestion.photos == null || saveQuestion.photos.Count == 0)
            {
                RestoreQuestionPhoto(saveQuestion.photo, photoFolder, question, 0);
                continue;
            }

            foreach (PhotoSaveData savePhoto in saveQuestion.photos)
                if (savePhoto != null)
                    RestoreQuestionPhoto(savePhoto, photoFolder, question, savePhoto.slot);
        }
    }

    private void RestoreQuestionPhoto(PhotoSaveData savePhoto, string photoFolder, QuestionDefinition question, int slot)
    {
        if (slot < 0 || slot >= question.SlotCount || question.GetPhoto(slot) != null)
            return;

        Photo photo = LoadPhoto(savePhoto, photoFolder);
        if (photo == null)
            return;

        PhotoStorage storage = PhotoStorage.Instance;
        if (storage.AddPhoto(photo) && storage.MoveToQuestion(photo, question, slot))
            return;

        Debug.LogWarning($"Couldn't restore photo slot {slot} for question '{SaveId(question)}'.");
        if (!storage.RemovePhoto(photo))
            DestroyPhoto(photo);
    }

    private void LoadQuestionProgress(SaveData data)
    {
        if (data.questions.Count == 0 || LevelQuestions.Current == null)
            return;

        NotebookUIController notebook = UIManager.Instance != null ? UIManager.Instance.Notebook : null;
        Dictionary<string, QuestionDefinition> questions = FindQuestions();

        // Mark the answers before showing questions that depend on them.
        foreach (QuestionSaveData saveQuestion in data.questions)
            if (saveQuestion.isCorrect && questions.TryGetValue(saveQuestion.questionId, out QuestionDefinition question))
            {
                question.RestoreSolved();
                if (saveQuestion.unlockedPage < 0)
                    notebook?.HideSolvedQuestion(question);
            }

        if (notebook == null)
            return;

        foreach (QuestionSaveData saveQuestion in data.questions.OrderBy(question => question.isCorrect))
            if (saveQuestion.unlockedPage >= 0 && questions.TryGetValue(saveQuestion.questionId, out QuestionDefinition question))
                notebook.RestoreUnlocked(question, saveQuestion.unlockedPage);

        foreach (QuestionSaveData saveQuestion in data.questions)
            if (saveQuestion.isCorrect && questions.TryGetValue(saveQuestion.questionId, out QuestionDefinition question))
                notebook.RestoreFollowups(question, saveQuestion.unlockedPage);

        notebook.RefreshPageFeedback();
    }

    private void LoadPuzzleProgress(SaveData data)
    {
        if (data.puzzles.Count == 0 || LevelQuestions.Current == null)
            return;

        Dictionary<string, PuzzleInteractable> puzzles = FindById(LevelQuestions.Current.AllPuzzles());

        foreach (PuzzleSaveData savePuzzle in data.puzzles)
        {
            if (!puzzles.TryGetValue(savePuzzle.puzzleId, out PuzzleInteractable puzzle))
            {
                Debug.LogWarning($"Saved puzzle '{savePuzzle.puzzleId}' no longer exists, skipping it.");
                continue;
            }

            if (savePuzzle.hasBeenInteractedWith)
                puzzle.RestoreInteracted();
        }
    }

    private Dictionary<string, QuestionDefinition> FindQuestions()
    {
        return FindById(LevelQuestions.Current.AllQuestions());
    }

    private static Dictionary<string, T> FindById<T>(IEnumerable<T> objects) where T : Component
    {
        var byId = new Dictionary<string, T>();
        foreach (T obj in objects)
            if (!byId.TryAdd(SaveId(obj), obj))
                Debug.LogWarning($"Two objects share the save id '{SaveId(obj)}', give them different names.");
        return byId;
    }

    /// <summary>Hierarchy path of an object in the level, used to find it again when loading a save.</summary>
    private static string SaveId(Component component)
    {
        string path = component.name;
        for (Transform parent = component.transform.parent; parent != null; parent = parent.parent)
            path = parent.name + "/" + path;
        return path;
    }

    private QuestionSaveData SaveQuestion(QuestionDefinition question, string filePrefix)
    {
        var saved = new QuestionSaveData
        {
            questionId = SaveId(question),
            isCorrect = question.IsCorrect,
            unlockedPage = UIManager.Instance?.Notebook?.UnlockedPage(question) ?? -1
        };
        if (!saved.isCorrect) return saved;

        for (int slot = 0; slot < question.SlotCount; slot++)
        {
            PhotoSaveData photo = SavePhoto(question.GetPhoto(slot), PhotoFolder, $"{filePrefix}_{slot}.png", slot);
            if (photo != null) saved.photos.Add(photo);
        }
        return saved;
    }

    /// <summary>Writes a photo's image to the photo folder. Returns null if there is nothing to save.</summary>
    private PhotoSaveData SavePhoto(Photo photo, string photoFolder, string fileName, int slot)
    {
        if (photo == null)
            return null;

        Texture2D tex = photo.ImageTexture as Texture2D;

        if (tex == null)
            return null;

        File.WriteAllBytes(Path.Combine(photoFolder, fileName), tex.EncodeToPNG());

        return new PhotoSaveData
        {
            fileName = fileName,
            subjectId = photo.SubjectId(),
            slot = slot,
            photoId = photo.SaveId
        };
    }

    /// <summary>Creates a Photo from a saved image. Returns null if the image is missing.</summary>
    private Photo LoadPhoto(PhotoSaveData savePhoto, string photoFolder)
    {
        if (savePhoto == null || string.IsNullOrEmpty(savePhoto.fileName))
            return null;

        string path = Path.Combine(photoFolder, savePhoto.fileName);

        if (!File.Exists(path))
            return null;

        Texture2D tex = new Texture2D(2, 2);
        tex.LoadImage(File.ReadAllBytes(path));

        Photo photo = new GameObject("Photo").AddComponent<Photo>();
        photo.SaveId = savePhoto.Id;
        photo.SetImage(tex);
        photo.SetSubject(savePhoto.subjectId);
        return photo;
    }

    private void DestroyPhoto(Photo photo)
    {
        Destroy(photo.ImageTexture);
        Destroy(photo.gameObject);
    }

    //NOTE: this is all temporary code until GameManager has UI for loading. Just having a temporary binding until
    private PlayerControls controls;

    private void OnEnable()
    {
        if (Instance != this) return; // duplicate about to be destroyed
        controls.General.Enable();
        controls.General.Load.performed += OnLoad;
    }

    private void OnDisable()
    {
        if (Instance != this) return;
        controls.General.Disable();
        controls.General.Load.performed -= OnLoad;
    }

    private void OnLoad(InputAction.CallbackContext ctx)
    {
        LoadGame();
    }

    /// <summary>
    /// Returns true if there is already a save for the current level.
    /// </summary>
    public bool HasCurrentLevelSave()
    {
        if (!File.Exists(savePath))
            return false;

        string json = File.ReadAllText(savePath);
        SaveData data = JsonUtility.FromJson<SaveData>(json);

        if (data == null)
            return false;

        return data.sceneName == GameManager.Instance.CurrentLevelName();
    }

    /// <summary>
    /// Remembers a death in the given level, dropping that level's oldest marker if over the cap.
    /// Also patches the existing save file, because the load that follows a death
    /// restores the pre-death snapshot and would otherwise lose the marker.
    /// </summary>
    public void RecordDeath(string sceneName, Vector3 position, float yaw)
    {
        deathMarkers.Add(new DeathMarkerSaveData { sceneName = sceneName, position = position, yaw = yaw });

        while (deathMarkers.FindAll(m => m.sceneName == sceneName).Count > maxMarkersPerLevel)
            deathMarkers.RemoveAt(deathMarkers.FindIndex(m => m.sceneName == sceneName));

        try
        {
            SaveDeathNotebook(sceneName);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Couldn't save solved answers for '{sceneName}': {exception.Message}");
        }

        if (!File.Exists(savePath)) return;
        SaveData data = JsonUtility.FromJson<SaveData>(File.ReadAllText(savePath));
        if (data == null) return;
        data.deathMarkers = new List<DeathMarkerSaveData>(deathMarkers);
        File.WriteAllText(savePath, JsonUtility.ToJson(data, true));
    }

    private static string DeathNotebookFolder(string sceneName) => Path.Combine("Notebook", Uri.EscapeDataString(sceneName));

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Tools/Veil-Sur/Reset Current Level Save")]
    private static void ResetCurrentLevelSave()
    {
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        string checkpoint = Path.Combine(Application.persistentDataPath, "save.json");
        string notebook = Path.Combine(PhotoFolder, DeathNotebookFolder(sceneName));

        if (!UnityEditor.EditorUtility.DisplayDialog("Reset Level Save",
            $"Delete the checkpoint, death markers, and saved notebook for {sceneName}?", "Reset", "Cancel"))
            return;

        if (File.Exists(checkpoint))
        {
            SaveData saved = JsonUtility.FromJson<SaveData>(File.ReadAllText(checkpoint));
            if (saved != null)
            {
                saved.deathMarkers?.RemoveAll(marker => marker.sceneName == sceneName);
                if (saved.sceneName == sceneName)
                    saved = new SaveData { deathMarkers = saved.deathMarkers };

                File.WriteAllText(checkpoint, JsonUtility.ToJson(saved, true));
            }
        }

        if (Directory.Exists(notebook)) Directory.Delete(notebook, recursive: true);
    }

    [UnityEditor.MenuItem("Tools/Veil-Sur/Reset Current Level Save", true)]
    private static bool CanResetCurrentLevelSave() => !UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode &&
        !string.IsNullOrEmpty(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
#endif

    private static DeathNotebook ReadDeathNotebook(string path) => File.Exists(path)
        ? JsonUtility.FromJson<DeathNotebook>(File.ReadAllText(path)) ?? new DeathNotebook()
        : new DeathNotebook();

    private void SaveDeathNotebook(string sceneName)
    {
        if (LevelQuestions.Current == null) return;
        var solved = LevelQuestions.Current.AllQuestions().Where(question => question.IsCorrect).ToList();
        if (solved.Count == 0) return;

        string folder = DeathNotebookFolder(sceneName);
        Directory.CreateDirectory(Path.Combine(PhotoFolder, folder));
        string path = Path.Combine(PhotoFolder, folder, "questions.json");
        DeathNotebook notebook = ReadDeathNotebook(path);
        foreach (QuestionDefinition question in solved)
        {
            string id = SaveId(question);
            QuestionSaveData saved = notebook.questions.Find(entry => entry.questionId == id);
            if (saved == null)
                notebook.questions.Add(SaveQuestion(question, Path.Combine(folder, $"question_{notebook.questions.Count}")));
            else if (UIManager.Instance?.Notebook != null)
                saved.unlockedPage = UIManager.Instance.Notebook.UnlockedPage(question);
        }

        string pendingPath = path + ".tmp";
        File.WriteAllText(pendingPath, JsonUtility.ToJson(notebook, true));
        if (File.Exists(path)) File.Replace(pendingPath, path, null);
        else File.Move(pendingPath, path);
    }

    private void MergeDeathNotebook(SaveData data)
    {
        string path = Path.Combine(PhotoFolder, DeathNotebookFolder(data.sceneName), "questions.json");
        foreach (QuestionSaveData saved in ReadDeathNotebook(path).questions)
        {
            int index = data.questions.FindIndex(question => question.questionId == saved.questionId);
            if (index >= 0) data.questions[index] = saved;
            else data.questions.Add(saved);

            // A photo moved from checkpoint storage to a solved answer belongs in that answer.
            data.photos.RemoveAll(photo => saved.photos.Any(evidence => evidence.Id == photo.Id));
        }
    }

    /// <summary>Places a marker prefab at every recorded death in the given scene.</summary>
    public void SpawnDeathMarkers(string sceneName)
    {
        if (deathMarkerPrefab == null) return;

        foreach (DeathMarkerSaveData m in deathMarkers)
            if (m.sceneName == sceneName)
                Instantiate(deathMarkerPrefab, m.position, Quaternion.Euler(0f, m.yaw, 0f));
    }
}
