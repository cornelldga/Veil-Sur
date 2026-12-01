using UnityEngine;
using UnityEngine.UI;

public class Settings : UIScreen
{
    [Header("Audio Sliders")]
    [Tooltip("Slider controlling sound effect volume.")]
    [SerializeField] private Slider sfxSlider;
    [Tooltip("Slider controlling music volume.")]
    [SerializeField] private Slider musicSlider;  
    [SerializeField] private Slider sensitivitySlider;
    [SerializeField] private Slider ambienceSlider;
    [SerializeField] private Toggle jumpscareToggle;

    [Header("Accessibility")]
    [SerializeField] private Button smallTextButton;
    [SerializeField] private Button mediumTextButton;
    [SerializeField] private Button largeTextButton;

    public void OnBackPressed()
    {
        UIManager.Instance.Back();
    }

    /// <summary>
    /// Passes the jumpscare toggle's value to GameManager, which lives outside this prefab.
    /// </summary>
    /// <param name="skip">true skips jumpscares</param>
    public void OnJumpscareToggled(bool skip)
    {
        GameManager.Instance.SetSkipJumpscares(skip);
    }

    public override void Show() //override so sliders reflect current values every time this opens
    {
        base.Show();

        GameManager.Instance.RegisterAndScaleAllText();

        sfxSlider.value = AudioManager.Instance.GetSfxVolume();
        musicSlider.value = AudioManager.Instance.GetMusicVolume();
        sensitivitySlider.value = GameManager.Instance.MouseSensitivity;
        ambienceSlider.value = AudioManager.Instance.GetAmbienceVolume();
        jumpscareToggle.SetIsOnWithoutNotify(GameManager.Instance.SkipJumpscares);

        UpdateTextPresetButtons(GameManager.Instance.CurrentTextPreset);
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        sfxSlider.onValueChanged.AddListener(AudioManager.Instance.SetSfxVolume);
        musicSlider.onValueChanged.AddListener(AudioManager.Instance.SetMusicVolume);
        sensitivitySlider.onValueChanged.AddListener(GameManager.Instance.SetMouseSensitivity);
        ambienceSlider.onValueChanged.AddListener(AudioManager.Instance.SetAmbienceVolume);

        if (smallTextButton != null)
            smallTextButton.onClick.AddListener(() => SelectTextPreset(GameManager.TextSizePreset.Small));
        if (mediumTextButton != null)
            mediumTextButton.onClick.AddListener(() => SelectTextPreset(GameManager.TextSizePreset.Medium));
        if (largeTextButton != null)
            largeTextButton.onClick.AddListener(() => SelectTextPreset(GameManager.TextSizePreset.Large));
    }

    private void SelectTextPreset(GameManager.TextSizePreset preset)
    {
        GameManager.Instance.SetTextSizePreset(preset);
        UpdateTextPresetButtons(preset);
    }

    private void UpdateTextPresetButtons(GameManager.TextSizePreset activePreset)
    {
        if (smallTextButton != null) smallTextButton.interactable = activePreset != GameManager.TextSizePreset.Small;
        if (mediumTextButton != null) mediumTextButton.interactable = activePreset != GameManager.TextSizePreset.Medium;
        if (largeTextButton != null) largeTextButton.interactable = activePreset != GameManager.TextSizePreset.Large;
    }

    /// <summary>
    /// resets key bindings to default
    /// </summary>
    public void ResetKeyBindings()
    {
        GameManager.ResetBindings();

        // Update every row's label to show the default key again
        foreach (KeyBinding row in GetComponentsInChildren<KeyBinding>())
            row.RefreshLabel();
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
