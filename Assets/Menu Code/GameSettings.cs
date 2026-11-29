using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Управление настройками игры с отложенным применением:
/// любые изменения применяются и сохраняются только после нажатия кнопки Apply.
/// </summary>
public class GameSettings : MonoBehaviour
{
    public const string SensXKey = "MouseSensitivityX";
    public const string SensYKey = "MouseSensitivityY";
    public const string FovKey = "CameraFOV";
    public const string FpsKey = "TargetFPS";
    public const string ScreenModeKey = "ScreenMode";
    public const string ScreenWidthKey = "ScreenWidth";
    public const string ScreenHeightKey = "ScreenHeight";

    public const float MinSensitivity = 0.1f;
    public const float MaxSensitivity = 10f;
    public const float DefaultSensitivity = 1.0f;

    public const float MinFov = 50f;
    public const float MaxFov = 100f;
    public const float DefaultFov = 60f;

    public const int DefaultFpsIndex = 1; // 0 = 30 FPS, 1 = 60 FPS, 2 = 120 FPS, 3 = 180 FPS, 4 = Unlimited
    public const int DefaultScreenModeIndex = 0; // 0 = Fullscreen, 1 = Exclusive, 2 = Windowed

    [Header("Горизонтальная чувствительность (X)")]
    public Slider horizontalSensSlider;
    public InputField horizontalSensInput;

    [Header("Вертикальная чувствительность (Y)")]
    public Slider verticalSensSlider;
    public InputField verticalSensInput;

    [Header("Угол обзора (FOV: 50 – 100)")]
    public Slider fovSlider;
    public InputField fovInput;

    [Header("Настройки экрана")]
    public Dropdown screenModeDropdown;
    public Dropdown resolutionDropdown;

    [Header("Лимит FPS")]
    public Dropdown fpsDropdown;
    public Text currentFpsText;

    [Header("Кнопки управления и подтверждение")]
    public Button applyButton;
    public Text applyButtonLabel;
    public GameObject resetConfirmPanel;

    private static readonly int[] FpsValues = { 30, 60, 120, 180, -1 };
    private static readonly FullScreenMode[] ScreenModes =
    {
        FullScreenMode.FullScreenWindow,
        FullScreenMode.ExclusiveFullScreen,
        FullScreenMode.Windowed
    };

    private static List<Vector2Int> cachedResolutions;

    // Черновые (неприменённые) значения до нажатия Apply
    private float pendingSensX;
    private float pendingSensY;
    private float pendingFov;
    private int pendingFpsIndex;
    private int pendingScreenModeIndex;
    private int pendingResolutionIndex;
    private bool hasUnsavedChanges;

    private float fpsTimer;
    private int fpsFrames;
    private int lastMeasuredFps;
    private bool listenersBound;

    public bool IsResetConfirmOpen => resetConfirmPanel != null && resetConfirmPanel.activeSelf;
    public bool HasUnsavedChanges => hasUnsavedChanges;

    /// <summary>
    /// Применяет уже сохранённые настройки при старте сцены.
    /// </summary>
    public static void ApplySavedSettings()
    {
        float savedX = Mathf.Clamp(PlayerPrefs.GetFloat(SensXKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        float savedY = Mathf.Clamp(PlayerPrefs.GetFloat(SensYKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        float savedFov = Mathf.Clamp(PlayerPrefs.GetFloat(FovKey, DefaultFov), MinFov, MaxFov);
        int savedFpsIndex = Mathf.Clamp(PlayerPrefs.GetInt(FpsKey, DefaultFpsIndex), 0, FpsValues.Length - 1);

        ApplySensitivityToCamera(savedX, savedY);
        ApplyFovToCamera(savedFov);
        ApplyFpsValue(savedFpsIndex);
        ApplySavedDisplaySettings();
    }

    private void Awake()
    {
        ApplySavedSettings();
    }

    private void Start()
    {
        BindUI();
    }

    private void OnEnable()
    {
        if (resetConfirmPanel != null)
            resetConfirmPanel.SetActive(false);

        LoadSavedToPending();
        fpsTimer = 0f;
        fpsFrames = 0;
    }

    private void OnDisable()
    {
        if (resetConfirmPanel != null)
            resetConfirmPanel.SetActive(false);

        hasUnsavedChanges = false;
    }

    public void BindUI()
    {
        EnsureResolutionsCached();

        if (!listenersBound)
        {
            if (horizontalSensSlider != null)
            {
                horizontalSensSlider.minValue = MinSensitivity;
                horizontalSensSlider.maxValue = MaxSensitivity;
                horizontalSensSlider.onValueChanged.AddListener(OnHorizontalSliderChanged);
            }

            if (horizontalSensInput != null)
            {
                horizontalSensInput.contentType = InputField.ContentType.Standard;
                horizontalSensInput.onEndEdit.AddListener(OnHorizontalInputSubmitted);
            }

            if (verticalSensSlider != null)
            {
                verticalSensSlider.minValue = MinSensitivity;
                verticalSensSlider.maxValue = MaxSensitivity;
                verticalSensSlider.onValueChanged.AddListener(OnVerticalSliderChanged);
            }

            if (verticalSensInput != null)
            {
                verticalSensInput.contentType = InputField.ContentType.Standard;
                verticalSensInput.onEndEdit.AddListener(OnVerticalInputSubmitted);
            }

            if (fovSlider != null)
            {
                fovSlider.minValue = MinFov;
                fovSlider.maxValue = MaxFov;
                fovSlider.wholeNumbers = true;
                fovSlider.onValueChanged.AddListener(OnFovSliderChanged);
            }

            if (fovInput != null)
            {
                fovInput.contentType = InputField.ContentType.IntegerNumber;
                fovInput.onEndEdit.AddListener(OnFovInputSubmitted);
            }

            if (screenModeDropdown != null)
                screenModeDropdown.onValueChanged.AddListener(OnScreenModeChanged);

            if (resolutionDropdown != null)
                resolutionDropdown.onValueChanged.AddListener(OnResolutionChanged);

            if (fpsDropdown != null)
                fpsDropdown.onValueChanged.AddListener(OnFpsDropdownChanged);

            listenersBound = true;
        }

        if (screenModeDropdown != null && screenModeDropdown.options.Count != ScreenModes.Length)
        {
            screenModeDropdown.options = new List<Dropdown.OptionData>
            {
                new Dropdown.OptionData("Fullscreen"),
                new Dropdown.OptionData("Exclusive"),
                new Dropdown.OptionData("Windowed")
            };
        }

        if (resolutionDropdown != null)
        {
            var resOptions = new List<Dropdown.OptionData>(cachedResolutions.Count);
            for (int i = 0; i < cachedResolutions.Count; i++)
            {
                Vector2Int r = cachedResolutions[i];
                resOptions.Add(new Dropdown.OptionData($"{r.x} x {r.y}"));
            }
            resolutionDropdown.options = resOptions;
        }

        if (fpsDropdown != null && fpsDropdown.options.Count != FpsValues.Length)
        {
            fpsDropdown.options = new List<Dropdown.OptionData>
            {
                new Dropdown.OptionData("30 FPS"),
                new Dropdown.OptionData("60 FPS"),
                new Dropdown.OptionData("120 FPS"),
                new Dropdown.OptionData("180 FPS"),
                new Dropdown.OptionData("Unlimited")
            };
        }

        LoadSavedToPending();
    }

    /// <summary>
    /// Загружает сохранённые значения из PlayerPrefs в черновик и обновляет UI без применения.
    /// </summary>
    public void LoadSavedToPending()
    {
        EnsureResolutionsCached();

        pendingSensX = Mathf.Clamp(PlayerPrefs.GetFloat(SensXKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        pendingSensY = Mathf.Clamp(PlayerPrefs.GetFloat(SensYKey, DefaultSensitivity), MinSensitivity, MaxSensitivity);
        pendingFov = Mathf.Clamp(PlayerPrefs.GetFloat(FovKey, DefaultFov), MinFov, MaxFov);
        pendingFpsIndex = Mathf.Clamp(PlayerPrefs.GetInt(FpsKey, DefaultFpsIndex), 0, FpsValues.Length - 1);
        pendingScreenModeIndex = Mathf.Clamp(PlayerPrefs.GetInt(ScreenModeKey, DefaultScreenModeIndex), 0, ScreenModes.Length - 1);
        pendingResolutionIndex = GetSavedResolutionIndex();

        SyncUIFromPending();
        SetDirty(false);
        UpdateFpsLabel();
    }

    private void SyncUIFromPending()
    {
        if (horizontalSensSlider != null)
            horizontalSensSlider.SetValueWithoutNotify(pendingSensX);
        if (horizontalSensInput != null)
            horizontalSensInput.SetTextWithoutNotify(FormatFloat(pendingSensX));

        if (verticalSensSlider != null)
            verticalSensSlider.SetValueWithoutNotify(pendingSensY);
        if (verticalSensInput != null)
            verticalSensInput.SetTextWithoutNotify(FormatFloat(pendingSensY));

        if (fovSlider != null)
            fovSlider.SetValueWithoutNotify(pendingFov);
        if (fovInput != null)
            fovInput.SetTextWithoutNotify(Mathf.RoundToInt(pendingFov).ToString(CultureInfo.InvariantCulture));

        if (screenModeDropdown != null)
        {
            screenModeDropdown.SetValueWithoutNotify(pendingScreenModeIndex);
            screenModeDropdown.RefreshShownValue();
        }

        if (resolutionDropdown != null && cachedResolutions.Count > 0)
        {
            resolutionDropdown.SetValueWithoutNotify(pendingResolutionIndex);
            resolutionDropdown.RefreshShownValue();
        }

        if (fpsDropdown != null)
        {
            fpsDropdown.SetValueWithoutNotify(pendingFpsIndex);
            fpsDropdown.RefreshShownValue();
        }
    }

    private void SetDirty(bool dirty)
    {
        hasUnsavedChanges = dirty;

        if (applyButton != null)
            applyButton.interactable = dirty;

        if (applyButtonLabel != null)
            applyButtonLabel.text = dirty ? "Apply *" : "Apply";
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;

        fpsTimer += dt;
        fpsFrames++;

        if (fpsTimer >= 0.35f)
        {
            lastMeasuredFps = Mathf.RoundToInt(fpsFrames / fpsTimer);
            fpsTimer = 0f;
            fpsFrames = 0;
            UpdateFpsLabel();
        }
    }

    // --- Обработчики UI (меняют только черновик, без немедленного применения) ---

    public void OnHorizontalSliderChanged(float value)
    {
        pendingSensX = Mathf.Round(Mathf.Clamp(value, MinSensitivity, MaxSensitivity) * 100f) / 100f;
        if (horizontalSensInput != null)
            horizontalSensInput.SetTextWithoutNotify(FormatFloat(pendingSensX));

        SetDirty(true);
    }

    public void OnHorizontalInputSubmitted(string rawText)
    {
        pendingSensX = ParseClampedFloat(rawText, pendingSensX, MinSensitivity, MaxSensitivity);

        if (horizontalSensSlider != null)
            horizontalSensSlider.SetValueWithoutNotify(pendingSensX);
        if (horizontalSensInput != null)
            horizontalSensInput.SetTextWithoutNotify(FormatFloat(pendingSensX));

        SetDirty(true);
    }

    public void OnVerticalSliderChanged(float value)
    {
        pendingSensY = Mathf.Round(Mathf.Clamp(value, MinSensitivity, MaxSensitivity) * 100f) / 100f;
        if (verticalSensInput != null)
            verticalSensInput.SetTextWithoutNotify(FormatFloat(pendingSensY));

        SetDirty(true);
    }

    public void OnVerticalInputSubmitted(string rawText)
    {
        pendingSensY = ParseClampedFloat(rawText, pendingSensY, MinSensitivity, MaxSensitivity);

        if (verticalSensSlider != null)
            verticalSensSlider.SetValueWithoutNotify(pendingSensY);
        if (verticalSensInput != null)
            verticalSensInput.SetTextWithoutNotify(FormatFloat(pendingSensY));

        SetDirty(true);
    }

    public void OnFovSliderChanged(float value)
    {
        pendingFov = Mathf.Round(Mathf.Clamp(value, MinFov, MaxFov));
        if (fovInput != null)
            fovInput.SetTextWithoutNotify(Mathf.RoundToInt(pendingFov).ToString(CultureInfo.InvariantCulture));

        SetDirty(true);
    }

    public void OnFovInputSubmitted(string rawText)
    {
        pendingFov = Mathf.Round(ParseClampedFloat(rawText, pendingFov, MinFov, MaxFov));

        if (fovSlider != null)
            fovSlider.SetValueWithoutNotify(pendingFov);
        if (fovInput != null)
            fovInput.SetTextWithoutNotify(Mathf.RoundToInt(pendingFov).ToString(CultureInfo.InvariantCulture));

        SetDirty(true);
    }

    public void OnScreenModeChanged(int index)
    {
        pendingScreenModeIndex = Mathf.Clamp(index, 0, ScreenModes.Length - 1);
        SetDirty(true);
    }

    public void OnResolutionChanged(int index)
    {
        EnsureResolutionsCached();
        if (cachedResolutions.Count == 0) return;

        pendingResolutionIndex = Mathf.Clamp(index, 0, cachedResolutions.Count - 1);
        SetDirty(true);
    }

    public void OnFpsDropdownChanged(int index)
    {
        pendingFpsIndex = Mathf.Clamp(index, 0, FpsValues.Length - 1);
        SetDirty(true);
    }

    // --- Применение по кнопке Apply ---

    public void ApplyChanges()
    {
        EnsureResolutionsCached();

        // Фиксируем актуальный текст из полей ввода, если игрок нажал Apply не снимая фокус с поля
        if (horizontalSensInput != null)
            pendingSensX = ParseClampedFloat(horizontalSensInput.text, pendingSensX, MinSensitivity, MaxSensitivity);
        if (verticalSensInput != null)
            pendingSensY = ParseClampedFloat(verticalSensInput.text, pendingSensY, MinSensitivity, MaxSensitivity);
        if (fovInput != null)
            pendingFov = Mathf.Round(ParseClampedFloat(fovInput.text, pendingFov, MinFov, MaxFov));

        SyncUIFromPending();

        PlayerPrefs.SetFloat(SensXKey, pendingSensX);
        PlayerPrefs.SetFloat(SensYKey, pendingSensY);
        PlayerPrefs.SetFloat(FovKey, pendingFov);
        PlayerPrefs.SetInt(FpsKey, pendingFpsIndex);
        PlayerPrefs.SetInt(ScreenModeKey, pendingScreenModeIndex);

        if (cachedResolutions.Count > 0)
        {
            Vector2Int res = cachedResolutions[Mathf.Clamp(pendingResolutionIndex, 0, cachedResolutions.Count - 1)];
            PlayerPrefs.SetInt(ScreenWidthKey, res.x);
            PlayerPrefs.SetInt(ScreenHeightKey, res.y);
        }

        PlayerPrefs.Save();

        ApplySensitivityToCamera(pendingSensX, pendingSensY);
        ApplyFovToCamera(pendingFov);
        ApplyFpsValue(pendingFpsIndex);
        ApplyDisplaySettings(pendingScreenModeIndex, pendingResolutionIndex);

        UpdateFpsLabel();
        SetDirty(false);
    }

    public void DiscardPendingChanges()
    {
        LoadSavedToPending();
    }

    // --- Сброс с подтверждением ---

    public void RequestReset()
    {
        if (resetConfirmPanel != null)
            resetConfirmPanel.SetActive(true);
        else
            ConfirmResetToDefaults();
    }

    public void CancelReset()
    {
        if (resetConfirmPanel != null)
            resetConfirmPanel.SetActive(false);
    }

    public void ConfirmResetToDefaults()
    {
        EnsureResolutionsCached();

        pendingSensX = DefaultSensitivity;
        pendingSensY = DefaultSensitivity;
        pendingFov = DefaultFov;
        pendingFpsIndex = DefaultFpsIndex;
        pendingScreenModeIndex = DefaultScreenModeIndex;
        pendingResolutionIndex = cachedResolutions.Count > 0 ? cachedResolutions.Count - 1 : 0;

        SyncUIFromPending();

        if (resetConfirmPanel != null)
            resetConfirmPanel.SetActive(false);

        ApplyChanges();
    }

    // --- Применение к движку и камере ---

    private static void ApplySensitivityToCamera(float sensX, float sensY)
    {
        OrbitCamera cam = FindAnyObjectByType<OrbitCamera>(FindObjectsInactive.Include);
        if (cam != null)
        {
            cam.SetSensitivityX(sensX);
            cam.SetSensitivityY(sensY);
        }
    }

    private static void ApplyFovToCamera(float fov)
    {
        float clampedFov = Mathf.Clamp(fov, MinFov, MaxFov);
        OrbitCamera orbitCam = FindAnyObjectByType<OrbitCamera>(FindObjectsInactive.Include);
        if (orbitCam != null)
        {
            orbitCam.SetFov(clampedFov);
            return;
        }

        if (Camera.main != null)
            Camera.main.fieldOfView = clampedFov;
    }

    private static void ApplyFpsValue(int index)
    {
        if (index < 0 || index >= FpsValues.Length) return;

        int targetFps = FpsValues[index];
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = targetFps;
    }

    private static void ApplySavedDisplaySettings()
    {
        EnsureResolutionsCached();
        int modeIndex = Mathf.Clamp(PlayerPrefs.GetInt(ScreenModeKey, DefaultScreenModeIndex), 0, ScreenModes.Length - 1);
        int resIndex = GetSavedResolutionIndex();
        ApplyDisplaySettings(modeIndex, resIndex);
    }

    private static void ApplyDisplaySettings(int modeIndex, int resIndex)
    {
        EnsureResolutionsCached();
        FullScreenMode mode = ScreenModes[Mathf.Clamp(modeIndex, 0, ScreenModes.Length - 1)];

        if (cachedResolutions.Count > 0)
        {
            Vector2Int res = cachedResolutions[Mathf.Clamp(resIndex, 0, cachedResolutions.Count - 1)];
            Screen.SetResolution(res.x, res.y, mode);
        }
        else
        {
            Screen.fullScreenMode = mode;
        }
    }

    private static void EnsureResolutionsCached()
    {
        if (cachedResolutions != null && cachedResolutions.Count > 0)
            return;

        cachedResolutions = new List<Vector2Int>();
        Resolution[] all = Screen.resolutions;

        for (int i = 0; i < all.Length; i++)
        {
            Vector2Int candidate = new Vector2Int(all[i].width, all[i].height);
            if (!cachedResolutions.Contains(candidate))
                cachedResolutions.Add(candidate);
        }

        if (cachedResolutions.Count == 0)
        {
            cachedResolutions.Add(new Vector2Int(1280, 720));
            cachedResolutions.Add(new Vector2Int(1920, 1080));
            Vector2Int current = new Vector2Int(Screen.width, Screen.height);
            if (!cachedResolutions.Contains(current))
                cachedResolutions.Add(current);
        }

        cachedResolutions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
    }

    private static int GetSavedResolutionIndex()
    {
        EnsureResolutionsCached();
        if (cachedResolutions.Count == 0) return 0;

        int targetW = PlayerPrefs.GetInt(ScreenWidthKey, Screen.width);
        int targetH = PlayerPrefs.GetInt(ScreenHeightKey, Screen.height);

        for (int i = 0; i < cachedResolutions.Count; i++)
        {
            if (cachedResolutions[i].x == targetW && cachedResolutions[i].y == targetH)
                return i;
        }

        return cachedResolutions.Count - 1;
    }

    private void UpdateFpsLabel()
    {
        if (currentFpsText == null) return;

        int target = Application.targetFrameRate;
        string targetStr = target <= 0 ? "Unlimited" : target + " FPS";
        string measuredStr = lastMeasuredFps > 0 ? lastMeasuredFps + " FPS" : "...";
        currentFpsText.text = $"Current: {measuredStr}   |   Target: {targetStr}";
    }

    private static float ParseClampedFloat(string raw, float fallback, float min, float max)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;

        string normalized = raw.Trim().Replace(',', '.');
        if (float.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out float val))
            return Mathf.Round(Mathf.Clamp(val, min, max) * 100f) / 100f;

        return fallback;
    }

    private static string FormatFloat(float value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}