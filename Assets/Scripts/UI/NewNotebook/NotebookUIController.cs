using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Binds editor-authored question data to the notebook's configured UI slots.</summary>
public class NotebookUIController : SoundEvent
{
    public class NotebookPage
    {
        public QuestionDefinition[] startQuestions = System.Array.Empty<QuestionDefinition>();
        public QuestionNote[] questionSlots = System.Array.Empty<QuestionNote>();
        internal readonly List<GameObject> layouts = new();
        internal readonly Queue<QuestionDefinition> pendingQuestions = new();
        internal bool uploaded;
    }

    [Tooltip("Photo tab belonging to this notebook prefab.")]
    [SerializeField] private PhotoTabScript photoTab;
    [Tooltip("Parent under which each level's page layouts are created.")]
    [SerializeField] private RectTransform pageParent;
    private NotebookPage[] pages = { new() };
    [Header("Photo Preview")]
    [SerializeField] private GameObject photoPreview;
    [SerializeField] private RawImage photoPreviewImage;
    [SerializeField] private TextMeshProUGUI numberCorrectText;
    [Header("Incorrect Answer Feedback")]
    [SerializeField, Min(0f)] private float incorrectShakeDuration = 0.2f;
    [SerializeField, Min(0f)] private float incorrectAlertRadius = 30f;
    [Tooltip("Maximum horizontal offset in UI units.")]
    [SerializeField, Min(0f)] private float incorrectShakeMagnitude = 6f;
    [SerializeField] private RectTransform shakeTarget;

    [Header("Upload SFX")]
    [SerializeField] private AudioClip correctClip;
    [SerializeField] private AudioClip errorClip;

    public void PlayUploadResult(bool correct)
    {
        AudioClip clip = correct ? correctClip : errorClip;
        AudioManager.Instance.PlaySfxAtPosition(clip, Camera.main.transform.position);
    }
    private Coroutine shakeCoroutine;
    private Vector2 shakeOrigin;
    private readonly Dictionary<QuestionDefinition, NotebookPage> questionPages = new();
    private readonly HashSet<PuzzleInteractable> puzzles = new();
    private int newlyUnlockedCount;

    [Header("Developer Stuff")]
    [Tooltip("When enabled, the notebook will always allow uploads and whether questions are correct.")]
    public bool developerMode = false;

    public PhotoTabScript PhotoTab => photoTab;
    public int CurrentPageIndex { get; private set; }
    public int PageCount => pages.Length;
    public IReadOnlyList<QuestionDefinition> StartQuestions => pages[CurrentPageIndex].startQuestions;
    public IReadOnlyList<QuestionNote> QuestionSlots => pages[CurrentPageIndex].questionSlots;
    public bool AllCurrentQuestionsCorrect => QuestionSlots.Any(slot => slot != null && slot.Definition != null) &&
        QuestionSlots.Where(slot => slot != null && slot.Definition != null).All(slot => slot.IsCorrect);
    public event System.Action PageChanged;

    public void PreviousPage() { ShowPage(CurrentPageIndex - 1); }
    public void NextPage() { ShowPage(CurrentPageIndex + 1); }

    private void ShowPage(int index)
    {
        if (index < 0 || index >= pages.Length) return;

        StopShake();
        ClosePhotoPreview();
        CurrentPageIndex = index;
        for (int i = 0; i < pages.Length; i++)
        {
            foreach (var layout in pages[i].layouts)
                layout.SetActive(i == index);
            foreach (var slot in pages[i].questionSlots)
                if (slot != null) slot.gameObject.SetActive(i == index && slot.Definition != null);
        }
        RefreshPageFeedback();
        PageChanged?.Invoke();
    }

    /// <summary>Marks the current page as uploaded so RefreshPageFeedback shows its result.</summary>
    internal void MarkCurrentPageUploaded() { pages[CurrentPageIndex].uploaded = true; }

    /// <summary>Shows whether the current page's links are correct, or nothing until that page has been uploaded.</summary>
    internal void RefreshPageFeedback()
    {
        if (!pages[CurrentPageIndex].uploaded)
        {
            numberCorrectText.text = "";
            return;
        }
        numberCorrectText.text = AllCurrentQuestionsCorrect ? "ALL LINKS CORRECT" : "LINKS INCORRECT";
    }
    /// <summary>True while the enlarged photo preview is showing.</summary>
    public bool IsPhotoPreviewOpen => photoPreview != null && photoPreview.activeSelf;

    public void ShowPhotoPreview(Photo photo)
    {
        if (photo == null || photo.ImageTexture == null) return;

        photoPreviewImage.GetComponent<PhotoPreviewZoom>().ResetZoom();

        photoPreviewImage.texture = photo.ImageTexture;
        photoPreviewImage.GetComponent<AspectRatioFitter>().aspectRatio =
            (float)photo.ImageTexture.width / photo.ImageTexture.height;
        photoPreview.transform.SetAsLastSibling();
        photoPreview.SetActive(true);
    }

    public void ClosePhotoPreview()
    {
        photoPreviewImage.GetComponent<PhotoPreviewZoom>().ResetZoom();
        photoPreview.SetActive(false);
        photoPreviewImage.texture = null;
    }

    private void OnDisable()
    {
        StopShake();
        if (photoPreview != null) ClosePhotoPreview();
    }

    public void ShakeIncorrectAnswer()
    {
        StopShake();
        RegisterSoundEvent(GameManager.PlayerInstance.transform.position, incorrectAlertRadius, "Player");
        if (!isActiveAndEnabled || incorrectShakeDuration <= 0f || incorrectShakeMagnitude <= 0f || shakeTarget == null) return;

        shakeOrigin = shakeTarget.anchoredPosition;
        shakeCoroutine = StartCoroutine(ShakeNotebook());
    }

    private IEnumerator ShakeNotebook()
    {
        for (float elapsed = 0f; elapsed < incorrectShakeDuration; elapsed += Time.unscaledDeltaTime)
        {
            float progress = elapsed / incorrectShakeDuration;
            float offset = Mathf.Sin(progress * Mathf.PI * 6f) * incorrectShakeMagnitude * (1f - progress);
            shakeTarget.anchoredPosition = shakeOrigin + Vector2.right * offset;
            yield return null;
        }

        shakeTarget.anchoredPosition = shakeOrigin;
        shakeCoroutine = null;
    }

    private void StopShake()
    {
        if (shakeCoroutine == null) return;

        StopCoroutine(shakeCoroutine);
        shakeCoroutine = null;
        if (shakeTarget != null) shakeTarget.anchoredPosition = shakeOrigin;
    }

   public void Load(LevelQuestions level)
    {
        ClearLevel();

        pages = new NotebookPage[Mathf.Max(1, level.PageCount)];
        for (int i = 0; i < pages.Length; i++)
        {
            var page = pages[i] = new NotebookPage();
            page.startQuestions = level.GetStartQuestions(i);

            var slots = new List<QuestionNote>();
            foreach (var prefab in level.GetLayouts(i))
            {
                if (prefab == null) continue;
                var layout = Instantiate(prefab, pageParent, false);
                page.layouts.Add(layout);
                slots.AddRange(layout.GetComponentsInChildren<QuestionNote>(true));
            }
            page.questionSlots = slots.ToArray();
        }

        Initialize(level.StartingPuzzles);
    }

    private void ClearLevel()
    {
        StopShake();
        UnsubscribeAll();

        foreach (var page in pages)
        {
            foreach (var slot in page.questionSlots)
                if (slot != null) slot.Unbind();
            foreach (var layout in page.layouts)
            {
                if (layout == null) continue;
                layout.SetActive(false);
                Destroy(layout);
            }
        }

        questionPages.Clear();
        puzzles.Clear();
        newlyUnlockedCount = 0;
        CurrentPageIndex = 0;
    }

    private void Initialize(IReadOnlyList<PuzzleInteractable> startingPuzzles)
    {
        RegisterPrerequisites(startingPuzzles);

        foreach (var page in pages)
        {
            foreach (var slot in page.questionSlots)
            {
                if (slot == null) continue;
                slot.Unbind();
                slot.gameObject.SetActive(false);
            }

            // A  question that other questions unlock waits before being shown
            foreach (var question in page.startQuestions)
                if (!question.HasPrerequisites || question.CanUnlock) page.pendingQuestions.Enqueue(question);
            ShowPendingQuestions(page);
        }
        ShowPage(0);
    }

    private void RegisterPrerequisites(IReadOnlyList<PuzzleInteractable> startingPuzzles)
    {
        var visited = new HashSet<QuestionDefinition>();
        // Explicit starting-page assignments take precedence over inherited ownership.
        foreach (var page in pages)
            foreach (var question in page.startQuestions)
                questionPages.TryAdd(question, page);

        var questionsToVisit = new Stack<QuestionDefinition>(pages.SelectMany(page => page.startQuestions).Reverse());
        foreach (var puzzle in startingPuzzles)
            if (puzzle != null) RegisterPuzzle(puzzle, pages[0]);

        while (questionsToVisit.Count > 0)
        {
            var question = questionsToVisit.Pop();
            if (!visited.Add(question)) continue;
            var page = questionPages[question];

            foreach (var futureQuestion in question.FutureQuestions)
            {
                futureQuestion.RegisterPrerequisite(question);
                questionPages.TryAdd(futureQuestion, page);
                questionsToVisit.Push(futureQuestion);
            }

            foreach (var puzzle in question.FuturePuzzles)
            {
                puzzle.IncreaseQuestionsRemaining();
                RegisterPuzzle(puzzle, page);
            }
        }

        void RegisterPuzzle(PuzzleInteractable puzzle, NotebookPage page)
        {
            if (!puzzles.Add(puzzle)) return;

            puzzle.Interacted += OnPuzzleInteracted;
            foreach (var futureQuestion in puzzle.FutureQuestions)
            {
                futureQuestion.RegisterPrerequisite(puzzle);
                questionPages.TryAdd(futureQuestion, page);
                questionsToVisit.Push(futureQuestion);
            }
        }
    }

    private void OnDestroy() { UnsubscribeAll(); }

    private void UnsubscribeAll()
    {
        foreach (var slot in pages.SelectMany(page => page.questionSlots))
            if (slot != null && slot.Definition != null) slot.Definition.Solved -= OnQuestionSolved;
        foreach (var puzzle in puzzles)
            if (puzzle != null) puzzle.Interacted -= OnPuzzleInteracted;
    }

    private void OnQuestionSolved(QuestionDefinition question)
    {
        question.Solved -= OnQuestionSolved;
        QueueFollowups(question, CurrentPageIndex);
        ShowPendingQuestions();
        RefreshPageFeedback();
    }

    private void QueueFollowups(QuestionDefinition solved, int page, bool notify = true)
    {
        foreach (var question in solved.FutureQuestions)
        {
            var targetPage = solved.Placement == QuestionDefinition.PagePlacement.CurrentPage && page >= 0 && page < pages.Length
                ? pages[page] : questionPages[question];
            QueueUnlockedQuestion(question, targetPage, notify);
        }
    }

    internal void RestoreFollowups(QuestionDefinition question, int page)
    {
        QueueFollowups(question, page, notify: false);
        ShowPendingQuestions();
    }

    private void ShowPendingQuestions()
    {
        foreach (var page in pages) ShowPendingQuestions(page);
    }

    private void ShowPendingQuestions(NotebookPage page)
    {
        // A question waiting for one visual size must not block other sizes.
        int pendingCount = page.pendingQuestions.Count;
        for (int i = 0; i < pendingCount; i++)
        {
            var question = page.pendingQuestions.Dequeue();
            if (!ShowQuestion(question)) page.pendingQuestions.Enqueue(question);
        }
    }

    private void OnPuzzleInteracted(PuzzleInteractable puzzle)
    {
        foreach (var futureQuestion in puzzle.FutureQuestions)
            QueueUnlockedQuestion(futureQuestion, questionPages[futureQuestion]);
        ShowPendingQuestions();
        NotifyQuestionsUnlocked();
    }

    private void QueueUnlockedQuestion(QuestionDefinition question, NotebookPage page, bool notify = true)
    {
        if (question.IsCorrect || !question.CanUnlock) return;
        if (pages.Any(candidate => candidate.pendingQuestions.Contains(question) ||
            candidate.questionSlots.Any(slot => slot != null && slot.Definition == question))) return;

        questionPages[question] = page;
        page.pendingQuestions.Enqueue(question);
        if (notify) newlyUnlockedCount++;
    }

    /// <summary>Shows one notification for all questions unlocked by an upload or interaction.</summary>
    internal void NotifyQuestionsUnlocked()
    {
        if (newlyUnlockedCount == 0) return;

        int count = newlyUnlockedCount;
        newlyUnlockedCount = 0;
        if (DialogueManager.Instance != null)
            DialogueManager.Instance.ShowMessage($"{count} question{(count == 1 ? "" : "s")} unlocked in notebook");
    }

    /// <summary>Index of the page a question is shown or waiting on, or -1 if it isn't unlocked in the notebook.</summary>
    public int UnlockedPage(QuestionDefinition question)
    {
        for (int i = 0; i < pages.Length; i++)
            if (pages[i].pendingQuestions.Contains(question) ||
                pages[i].questionSlots.Any(slot => slot != null && slot.Definition == question))
                return i;
        return -1;
    }

    /// <summary>Unlocks a question onto a page when loading a save, skipping its prerequisite checks.</summary>
    public void RestoreUnlocked(QuestionDefinition question, int page)
    {
        if (question == null || page < 0 || page >= pages.Length || UnlockedPage(question) >= 0) return;

        questionPages[question] = pages[page];
        if (question.IsCorrect)
        {
            ShowQuestion(question, restoreSolved: true);
            return;
        }

        pages[page].pendingQuestions.Enqueue(question);
        ShowPendingQuestions(pages[page]);
    }

    internal void HideSolvedQuestion(QuestionDefinition question)
    {
        var slot = pages.SelectMany(page => page.questionSlots).FirstOrDefault(view => view != null && view.Definition == question);
        if (slot == null) return;

        question.Solved -= OnQuestionSolved;
        slot.Unbind();
        slot.gameObject.SetActive(false);
    }

    /// <summary>Reveals an empty matching view first, then reuses a solved matching view.</summary>
    /// <param name="question">Question to show on the page it belongs to.</param>
    /// <returns>False if that page has no free or solved visual with the required slot count; otherwise true.</returns>
    public bool ShowQuestion(QuestionDefinition question, bool restoreSolved = false)
    {
        var page = questionPages[question];
        var questionSlots = page.questionSlots;
        if ((!restoreSolved && question.IsCorrect) || questionSlots.Any(view => view != null && view.Definition == question)) return true;

        var slot = questionSlots.FirstOrDefault(view => view != null && view.SlotCount == question.SlotCount && view.Definition == null);
        if (slot == null && !restoreSolved)
            slot = questionSlots.FirstOrDefault(view => view != null && view.SlotCount == question.SlotCount && view.IsCorrect);
        if (slot == null) return false;

        if (!question.IsCorrect) question.Solved += OnQuestionSolved;
        slot.Bind(question);
        slot.gameObject.SetActive(true);
        numberCorrectText.text = "";
        page.uploaded = false;
        slot.gameObject.SetActive(page == pages[CurrentPageIndex]);
        RefreshPageFeedback();
        
        return true;
    }
}
