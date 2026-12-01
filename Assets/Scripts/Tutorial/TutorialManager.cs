using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Shows a tutorial prompt at a time 
/// </summary>
public class TutorialManager : MonoBehaviour
{
    [Tooltip("Text that displays the current tutorial prompt")]
    [SerializeField] private TMP_Text promptText;

    [Tooltip("background color")]
    [SerializeField] private Color backgroundColor = Color.white;
    [Tooltip("padding")]
    [SerializeField] private Vector4 backgroundPadding = new(16f, 16f, 8f, 8f);
    [Tooltip("highlight color behind key names")]
    [SerializeField] private Color keyHighlightColor = new(0.9f, 0.5f, 0.1f, 1f);

    [Tooltip("Seconds for the prompt to fade in or out")]
    [SerializeField] private float fadeDuration = 0.4f;
    [Tooltip("How far it moves up and down")]
    [SerializeField] private float amplitude = 10f;
    [Tooltip("Speed of movement")]
    [SerializeField] private float moveSpeed = 1f;

    // seconds the player must hold spring for before the sprint step completes.
    private const float SprintHoldDuration = .5f;

    // How long sprint has been held continuously; resets when released.
    private float sprintHeldTime;

    // Built on demand (not stored) so prompts always show the player's current keybinds.
    private const int PromptCount = 23;

    private string GetPrompt(int index)
    {
        PlayerControls c = GameManager.Controls;
        switch (index)
        {
            case 0: return $"Use {KeyName(c.PlayerMovement.Move)} to move.";
            case 1: return $"Hold {KeyName(c.PlayerMovement.Sprint)} to sprint.";
            case 2: return $"Hold {KeyName(c.PlayerMovement.Crouch)} to crouch.";
            case 3: return $"Press {KeyName(c.PlayerMovement.AimCamera)} to aim your camera, and {KeyName(c.PlayerMovement.TakePicture)} to take a photo!";
            case 4: return "Now take a photo of a PLANT in the room!";
            case 5: return "Nice! Take three more photos of objects around the room! 0/3 done!";
            case 6: return "Take three more photos of objects around the room! 1/3 done!";
            case 7: return "Take three more photos of objects around the room! 2/3 done!";
            case 8: return "Nice! Try to take one more photo, your storage is full!";
            case 9: return $"Press {KeyName(c.General.Notebook)} to open your notebook.";
            case 10: return "Double click on images in your notebook to look at them larger.";
            case 11: return "Drag your plant photo onto its question to connect it.";
            case 12: return "Drag a photo onto the trash icon to delete it. Now you can take more!";
            case 13: return "Close your notebook.";
            case 14: return $"Press {KeyName(c.PlayerMovement.Interact)} to interact with objects that have the interact icon. <rotate=30><sprite index=0 tint=1></rotate> Try the PLANT!";
            case 15: return $"You can also look at a document and press {KeyName(c.PlayerMovement.Interact)} to read it.";
            case 16: return $"Documents can't be photographed, they must be scanned. {KeyName(c.PlayerMovement.TakePicture)} while reading one to scan it into your notebook.";
            case 17: return "Open your notebook again.";
            case 18: return "You scanned the document! Drag it onto the document question to fill its answer slot.";
            case 19: return "Click upload to check how many of your links are correct.";
            case 20: return "New questions appeared! Click the arrow to turn to the next page of your notebook.";
            case 21: return "Close your notebook.";
            // Maybe in the above ^ prompt we'll include a picture of the interact icon.
            // Pause isn't an input action (GameManager reads the ESC key directly), so it can't be looked up like the others.
            case 22: return $"You can always pause by pressing <mark={KeyMarkHex} padding=\"6,6,1,1\">ESC</mark> and change keybinds in settings.";

            default: return "";
        }
    }

    private string KeyMarkHex => "#" + ColorUtility.ToHtmlStringRGBA(keyHighlightColor);
    private string BackgroundMarkHex => "#" + ColorUtility.ToHtmlStringRGBA(backgroundColor);

    /// <summary>
    /// whole prompt with background color and padding
    /// </summary>
    private string WrapWithBackground(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return $"<mark={BackgroundMarkHex} padding=\"{backgroundPadding.x},{backgroundPadding.y},{backgroundPadding.z},{backgroundPadding.w}\">{text}</mark>";
    }

    /// <summary>
    /// Readable name of the key(s) currently bound to an action, from the shared (rebindable) controls.
    /// </summary>
    private string KeyName(InputAction action)
    {
        var parts = new List<string>();

        for (int i = 0; i < action.bindings.Count; i++)
        {
            InputBinding b = action.bindings[i];
            if (b.isComposite) continue;
            if (string.IsNullOrEmpty(b.effectivePath)) continue;

            parts.Add(b.effectivePath switch
            {
                "<Mouse>/leftButton" => "Left click",
                "<Mouse>/rightButton" => "Right click",
                "<Mouse>/middleButton" => "Middle click",
                _ => InputControlPath.ToHumanReadableString(b.effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice)
            });
        }

        // Several bindings on one action (e.g. duplicate defaults) shouldn't repeat the same name.
        parts = parts.Distinct().ToList();
        // Highlight the whole key list (separators included) with the key-highlight color (TMP rich text).
        string keys = parts.Count == 0 ? "[unbound]" : string.Join(parts.Count == 4 ? "/" : " or ", parts);
        return $"<mark={KeyMarkHex} padding=\"6,6,1,1\">{keys}</mark>";
    }

    private int step;
    private const string PlantSubjectId = "Plant"; 
    private int photoCountAtStepStart;
    private PlayerControls controls;
    private RectTransform promptRect;
    private Vector2 basePosition;
    private bool hasSeenDialogue;
    private bool tutorialStarted;
    private bool uploadClicked;
    private PlayerState playerState;

    [Tooltip("y position the tutorial prompt moves to when notebook open")]
    [SerializeField] private float notebookOpenY = 350f;

    /// <summary>
    /// how other scripts can reach the tutorial (null in levels without one)
    /// </summary>
    public static TutorialManager Instance { get; private set; }

    /// <summary>
    /// fades out the current prompt and skips the rest of the tutorial, e.g. when the level ends
    /// </summary>
    public void Hide()
    {
        step = PromptCount;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// Current prompt index, for saving.
    /// </summary>
    public int Step => step;

    /// <summary>
    /// True once the opening dialogue has finished and prompts are showing, for saving.
    /// </summary>
    public bool TutorialStarted => tutorialStarted;

    /// <summary>
    /// Restores tutorial progress from a save.
    /// </summary>
    public void RestoreProgress(int savedStep, bool started)
    {
        step = Mathf.Clamp(savedStep, 0, PromptCount);
        tutorialStarted = started;
        // The opening dialogue already started (or was skipped because it was saved as played),
        // so the tutorial begins as soon as no dialogue is showing.
        hasSeenDialogue = true;
        photoCountAtStepStart = PhotoStorage.Instance.GetTotalOwnedPhotoCount();
        promptText.text = "";
        promptText.alpha = 0f;
    }

    private void Awake()
    {
        Instance = this;
        // Shared instance, so the player's rebinds apply. Other scripts own its enable/disable state.
        controls = GameManager.Controls;
        // The prompt is display-only; don't let it swallow clicks meant for UI underneath it (e.g. the notebook's page arrow).
        promptText.raycastTarget = false;
        promptRect = promptText.rectTransform;
        basePosition = promptRect.anchoredPosition;
    }

    private void Start()
    {
        playerState = GameManager.PlayerInstance.GetComponent<PlayerState>();
        promptText.text = "";
        promptText.alpha = 0f;
    }

    private void Update()
    {
        if (!tutorialStarted)
        {
            if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
            {
                hasSeenDialogue = true;
                return;
            }
            else if (hasSeenDialogue)
            {
                tutorialStarted = true;
                photoCountAtStepStart = PhotoStorage.Instance.GetTotalOwnedPhotoCount();
            }
            else
            {
                return;
            }
        }

        UpdatePromptFade();
        MoveUpandDown();

        // if photos were discarded since the step began, count from the lower total so the next photo still registers.
        if (IsTakePhotoStep())
            photoCountAtStepStart = Mathf.Min(photoCountAtStepStart, PhotoStorage.Instance.GetTotalOwnedPhotoCount());

        if (step < PromptCount && IsStepComplete())
        {
            step++;
            uploadClicked = false;
            photoCountAtStepStart = PhotoStorage.Instance.GetTotalOwnedPhotoCount();
            if (step == PromptCount && DialogueManager.Instance != null)
                DialogueManager.Instance.StartDialogue("leave-room");
        }
    }

    private void OnEnable()
    {
        UploadScript.Uploaded += OnUploaded;
    }

    private void OnDisable()
    {
        UploadScript.Uploaded -= OnUploaded;
    }

    /// <summary>
    /// remembers that the player clicked upload during the current step
    /// </summary>
    private void OnUploaded()
    {
        uploadClicked = true;
    }

    /// <summary>
    /// true once every visible question slot in the notebook has a photo, which is what enables upload
    /// </summary>
    private static bool AllQuestionSlotsFilled()
    {
        if (UIManager.Instance.Notebook == null) return false;

        bool hasQuestions = false;
        foreach (var slot in UIManager.Instance.Notebook.QuestionSlots)
        {
            if (slot == null || !slot.isActiveAndEnabled || slot.Definition == null) continue;
            hasQuestions = true;
            if (!slot.AllPhotoSlotsFilled) return false;
        }
        return hasQuestions && UIManager.Instance.Notebook.QuestionSlots.Any(slot =>
            slot != null && slot.isActiveAndEnabled && slot.Definition != null &&
            slot.Photo != null && slot.Photo.HasSubject(Photo.DocumentScanSubjectId) && slot.Definition.CheckAnswer());
    }

    /// <summary>
    /// true while the current step is finished by taking a new photo instead of deleting or filling storage
    /// </summary>
    private bool IsTakePhotoStep()
    {
        return (step >= 3 && step <= 7) || step == 15;
    }

    private bool IsStepComplete()
    {
        GameManager.GameState state = GameManager.Instance.state;

        switch (step)
        {
            case 0: return controls.PlayerMovement.Move.ReadValue<Vector2>() != Vector2.zero;
            case 1:
                sprintHeldTime = controls.PlayerMovement.Sprint.IsPressed() ? sprintHeldTime + Time.unscaledDeltaTime : 0f;
                return sprintHeldTime >= SprintHoldDuration;
            case 2: return controls.PlayerMovement.Crouch.IsPressed();
            case 3: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() > photoCountAtStepStart;
            case 4: return PhotoStorage.Instance.Photos.Any(p => p != null && p.HasSubject(PlantSubjectId));
            case 5: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() > photoCountAtStepStart; //1
            case 6: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() > photoCountAtStepStart; //2
            case 7: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() > photoCountAtStepStart; //3
            case 8: return controls.PlayerMovement.TakePicture.WasPerformedThisFrame() && PhotoStorage.Instance.IsPhotoStorageFull();
            case 9: return state == GameManager.GameState.NOTEBOOK;
            case 10: return UIManager.Instance.Notebook != null && UIManager.Instance.Notebook.IsPhotoPreviewOpen;
            case 11: return UIManager.Instance.Notebook != null && UIManager.Instance.Notebook.QuestionSlots.Any(q => q.Photo != null);
            case 12: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() < photoCountAtStepStart;
            case 13: return state != GameManager.GameState.NOTEBOOK;
            case 14: return controls.PlayerMovement.Interact.WasPerformedThisFrame() && UIManager.Instance.interact.gameObject.activeSelf &&
                playerState.GetLookTarget() is PlantInteraction;
            case 15: return playerState.GetDocOpen();
            case 16: return playerState.GetDocOpen() && PhotoStorage.Instance.Photos.Any(photo =>
                photo != null && photo.HasSubject(Photo.DocumentScanSubjectId) && photo.HasSubject(playerState.GetOpenDocSubjectId()));
            case 17: return state == GameManager.GameState.NOTEBOOK;
            case 18: return AllQuestionSlotsFilled();
            case 19: return uploadClicked;
            // closing the notebook also moves on, so the player can't get stuck if no second page has questions yet
            case 20: return state != GameManager.GameState.NOTEBOOK ||
                (UIManager.Instance.Notebook != null && UIManager.Instance.Notebook.CurrentPageIndex > 0);
            case 21: return state != GameManager.GameState.NOTEBOOK;
            case 22: return state == GameManager.GameState.PAUSED; // ESC pauses the game
            default: return false;
        }
    }

    /// <summary>
    /// moves to next prompt
    /// </summary>
    private void UpdatePromptFade()
    {
        string wantedText = step < PromptCount ? WrapWithBackground(GetPrompt(step)) : "";
        float fadeStep = Time.unscaledDeltaTime / fadeDuration;

        if (promptText.text != wantedText)
        {
            promptText.alpha = Mathf.MoveTowards(promptText.alpha, 0f, fadeStep);
            if (promptText.alpha == 0f)
            {
                promptText.text = wantedText;
            }
        }
        else
        {
            float target = wantedText == "" ? 0f : 1f;
            promptText.alpha = Mathf.MoveTowards(promptText.alpha, target, fadeStep);
        }
    }

    /// <summary>
    /// Move prompt up and down 
    /// </summary>
    private void MoveUpandDown()
    {
        bool notebookOpen = GameManager.Instance.state == GameManager.GameState.NOTEBOOK;
        // Opening the notebook moves it to the top of the canvas (NotebookController), which would cover the prompt, so stay above it.
        if (notebookOpen && transform.parent != null && transform.GetSiblingIndex() != transform.parent.childCount - 1)
            transform.SetAsLastSibling();
        float y = notebookOpen ? notebookOpenY : basePosition.y;
        float offset = Mathf.Sin(Time.unscaledTime * moveSpeed * Mathf.PI * 2f) * amplitude;
        promptRect.anchoredPosition = new Vector2(basePosition.x, y) + new Vector2(0f, offset);
    }

}
