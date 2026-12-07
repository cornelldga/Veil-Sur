using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Shows a tutorial prompt at a time 
/// </summary>
public class TutorialManager : MonoBehaviour
{

    // Optional background panel Image behind the tutorial prompt
    private Image backgroundImage;
    // Optional CanvasGroup on the prompt container so background and text fade together
    private CanvasGroup containerCanvasGroup;
    [Tooltip("Background panel color")]
    [SerializeField] private Color backgroundColor = new(0.06f, 0.06f, 0.08f, 0.88f);
    [Tooltip("Highlight color behind key names")]
    [SerializeField] private Color keyHighlightColor = new(0.9f, 0.5f, 0.1f, 0.45f);

    [Tooltip("Seconds for the prompt to fade in or out")]
    [SerializeField] private float fadeDuration = 0.4f;
    [Tooltip("How far it moves up and down")]
    [SerializeField] private float amplitude = 10f;
    [Tooltip("Speed of movement")]
    [SerializeField] private float moveSpeed = 1f;

    // seconds the player must hold sprint for before the sprint step completes.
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
            case 3: return $"Press {KeyName(c.PlayerMovement.Interact)} to interact with objects that have the interact icon. <rotate=30><sprite index=0 tint=1></rotate> Try the PLANT!";
            case 4: return $"Press {KeyName(c.PlayerMovement.AimCamera)} to aim your camera, and {KeyName(c.PlayerMovement.TakePicture)} to take a photo!";
            case 5: return "Now take a photo of a PLANT in the room!";
            case 6: return "Nice! Take three more photos of objects around the room! 0/3 done!";
            case 7: return "Take three more photos of objects around the room! 1/3 done!";
            case 8: return "Take three more photos of objects around the room! 2/3 done!";
            case 9: return "Nice! Try to take one more photo, your storage is full!";
            case 10: return $"Press {KeyName(c.General.Notebook)} to open your notebook.";
            case 11: return "Double click on images in your notebook to look at them larger. You can also zoom in!";
            case 12: return "Drag your plant photo onto its question to connect it.";
            case 13: return "Drag a photo onto the trash icon to delete it. Now you can take more!";
            case 14: return $"Close your notebook with {KeyName(c.General.Notebook)}.";
            case 15: return $"You can also look at a document and press {KeyName(c.PlayerMovement.Interact)} to read it.";
            case 16: return $"Documents can't be photographed, they must be scanned. {KeyName(c.PlayerMovement.TakePicture)} while reading one to scan it into your notebook.";
            case 17: return $"Open your notebook again with {KeyName(c.General.Notebook)}.";
            case 18: return "You scanned the document! Drag it onto the document question to fill its answer slot.";
            case 19: return "Click upload to check how many of your links are correct.";
            case 20: return "New questions appeared! Click the arrow to turn to the next page of your notebook.";
            case 21: return $"Close your notebook with {KeyName(c.General.Notebook)}.";
            // Pause isn't an input action (GameManager reads the ESC key directly), so it can't be looked up like the others.
            case 22: return $"You can always pause by pressing <mark={KeyMarkHex} padding=\"6,6,1,1\">ESC</mark> and change keybinds in settings.";

            default: return "";
        }
    }

    private string KeyMarkHex => "#" + ColorUtility.ToHtmlStringRGBA(keyHighlightColor);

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
    private RectTransform containerRect;
    private Vector2 basePosition;
    private bool hasSeenDialogue;
    private bool tutorialStarted;
    private bool uploadClicked;
    private PlayerState playerState;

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
        if (Instance == this)
        {
            Instance = null;

            if (UIManager.Instance != null)
            {
                UIManager.Instance.tutorialText.text = "";
                SetPromptAlpha(0f);
                if (containerRect != null) containerRect.anchoredPosition = basePosition;
            }
        }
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
        hasSeenDialogue = true;
        photoCountAtStepStart = PhotoStorage.Instance.GetTotalOwnedPhotoCount();
        UIManager.Instance.tutorialText.text = "";
        SetPromptAlpha(0f);
    }

    private void Awake()
    {
        Instance = this;
        controls = GameManager.Controls;
    }

    private void Start()
    {
        playerState = GameManager.PlayerInstance.GetComponent<PlayerState>();

        backgroundImage = UIManager.Instance.tutorialBackground;
        containerCanvasGroup = UIManager.Instance.tutorialCanvasGroup;

        if (backgroundImage != null)
        {
            backgroundImage.color = backgroundColor;
            backgroundImage.raycastTarget = false;
        }

        if (containerCanvasGroup != null)
        {
            containerCanvasGroup.blocksRaycasts = false;
            containerCanvasGroup.interactable = false;
        }

        // Move the container RectTransform if a background Image is assigned; otherwise move tutorialText.
        containerRect = backgroundImage != null
            ? backgroundImage.rectTransform
            : UIManager.Instance.tutorialText.rectTransform;
        basePosition = containerRect.anchoredPosition;

        UIManager.Instance.tutorialBackground.gameObject.SetActive(true);
        UIManager.Instance.tutorialText.gameObject.SetActive(true);
        // Make sure the text is on; alpha 0 keeps it invisible until a prompt shows
        UIManager.Instance.tutorialText.text = "";
        SetPromptAlpha(0f);

        GameManager.Instance.RegisterText(UIManager.Instance.tutorialText);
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

    private void OnUploaded()
    {
        uploadClicked = true;
    }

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
            case 3: return controls.PlayerMovement.Interact.WasPerformedThisFrame() && UIManager.Instance.interact.gameObject.activeSelf &&
                playerState.GetLookTarget() is PlantInteraction;
            case 4: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() >= 1;
            case 5: return PhotoStorage.Instance.Photos.Any(p => p != null && p.HasSubject(PlantSubjectId));
            case 6: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() >= 3; //1
            case 7: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() >= 4; //2
            case 8: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() >= 5; //3
            case 9: return controls.PlayerMovement.TakePicture.WasPerformedThisFrame() && PhotoStorage.Instance.IsPhotoStorageFull();
            case 10: return state == GameManager.GameState.NOTEBOOK;
            case 11: return UIManager.Instance.Notebook != null && UIManager.Instance.Notebook.IsPhotoPreviewOpen;
            case 12: return UIManager.Instance.Notebook != null && UIManager.Instance.Notebook.QuestionSlots.Any(q => q.Photo != null);
            case 13: return PhotoStorage.Instance.GetTotalOwnedPhotoCount() < photoCountAtStepStart;
            case 14: return state != GameManager.GameState.NOTEBOOK;
            case 15: return playerState.GetDocOpen();
            case 16: return playerState.GetDocOpen() && PhotoStorage.Instance.Photos.Any(photo =>
                photo != null && photo.HasSubject(Photo.DocumentScanSubjectId) && photo.HasSubject(playerState.GetOpenDocSubjectId()));
            case 17: return state == GameManager.GameState.NOTEBOOK;
            case 18: return AllQuestionSlotsFilled();
            case 19: return uploadClicked;
            case 20: return state != GameManager.GameState.NOTEBOOK ||
                (UIManager.Instance.Notebook != null && UIManager.Instance.Notebook.CurrentPageIndex > 0);
            case 21: return state != GameManager.GameState.NOTEBOOK;
            case 22: return state == GameManager.GameState.PAUSED;
            default: return false;
        }
    }

    private void SetPromptAlpha(float alpha)
    {
        if (containerCanvasGroup != null)
        {
            containerCanvasGroup.alpha = alpha;
            UIManager.Instance.tutorialText.alpha = 1f;
        }
        else
        {
            UIManager.Instance.tutorialText.alpha = alpha;
        }
    }

    private float GetPromptAlpha()
    {
        return containerCanvasGroup != null ? containerCanvasGroup.alpha : UIManager.Instance.tutorialText.alpha;
    }

    /// <summary>
    /// moves to next prompt
    /// </summary>
    private void UpdatePromptFade()
    {
        string wantedText = step < PromptCount ? GetPrompt(step) : "";
        float fadeStep = Time.unscaledDeltaTime / fadeDuration;
        float currentAlpha = GetPromptAlpha();

        if (UIManager.Instance.tutorialText.text != wantedText)
        {
            SetPromptAlpha(Mathf.MoveTowards(currentAlpha, 0f, fadeStep));
            if (GetPromptAlpha() == 0f)
            {
                UIManager.Instance.tutorialText.text = wantedText;
            }
        }
        else
        {
            float target = wantedText == "" ? 0f : 1f;
            SetPromptAlpha(Mathf.MoveTowards(currentAlpha, target, fadeStep));
        }
    }

    /// <summary>
    /// Move prompt up and down 
    /// </summary>
    private void MoveUpandDown()
    {
        bool notebookOpen = GameManager.Instance.state == GameManager.GameState.NOTEBOOK;
        if (notebookOpen && transform.parent != null && transform.GetSiblingIndex() != transform.parent.childCount - 1)
            transform.SetAsLastSibling();
        float offset = Mathf.Sin(Time.unscaledTime * moveSpeed * Mathf.PI * 2f) * amplitude;
        containerRect.anchoredPosition = new Vector2(basePosition.x, basePosition.y) + new Vector2(0f, offset);
    }

}
