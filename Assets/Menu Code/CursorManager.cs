using UnityEngine;

/// <summary>
/// Единое управление курсором:
/// - В главном меню, меню паузы и настройках курсор свободен и виден.
/// - В игровом процессе курсор захвачен и скрыт.
/// </summary>
[DefaultExecutionOrder(-50)]
public class CursorManager : MonoBehaviour
{
    [Header("Настройки")]
    [Tooltip("Захватить курсор при старте (включай на сцене уровня, в главном меню выключи)")]
    public bool lockCursorOnStart = false;

    [Tooltip("Режим захвата курсора во время геймплея")]
    public CursorLockMode lockMode = CursorLockMode.Locked;

    [Tooltip("Показывать курсор, когда он освобождён")]
    public bool visibleWhenUnlocked = true;

    public static CursorManager Instance { get; private set; }

    /// <summary>True, если курсор сейчас освобождён для меню или паузы.</summary>
    public bool IsUnlocked { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        if (lockCursorOnStart)
            LockCursor();
        else
            UnlockCursor();
    }

    private void LateUpdate()
    {
        // Страховка: пока открыто меню или игра стоит на паузе (Time.timeScale == 0),
        // ни один другой скрипт или клик по UI не сможет снова спрятать курсор.
        if (IsUnlocked || Time.timeScale == 0f)
        {
            if (Cursor.lockState != CursorLockMode.None)
                Cursor.lockState = CursorLockMode.None;

            if (!Cursor.visible)
                Cursor.visible = true;
        }
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            return;

        if (IsUnlocked || Time.timeScale == 0f)
            UnlockCursor();
        else
            LockCursor();
    }

    /// <summary>Захватить и спрятать курсор (для геймплея).</summary>
    public void LockCursor()
    {
        IsUnlocked = false;
        Cursor.lockState = lockMode;
        Cursor.visible = false;
    }

    /// <summary>Освободить и показать курсор (для главного меню, паузы и настроек).</summary>
    public void UnlockCursor()
    {
        IsUnlocked = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = visibleWhenUnlocked;
    }
}