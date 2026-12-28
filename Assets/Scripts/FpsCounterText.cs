using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(TMP_Text))]
public sealed class FpsCounterText : MonoBehaviour
{
    [SerializeField] private TMP_Text targetText;
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.25f;
    [SerializeField] private string prefix = "FPS: ";

    private int _frames;
    private float _elapsedTime;
    private int _lastFps = -1;
    private string _format;
    private static FpsCounterText overlayCounter;
    private const string VisibilityKey = "ShowFPS";

    // Keep a single overlay across scene changes, independent of the menu's planet camera.
    internal static void CreateOverlay(Transform owner)
    {
        var overlay = new GameObject("FPS overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        overlay.transform.SetParent(owner, false);
        var canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 310;
        var scaler = overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.matchWidthOrHeight = .5f;

        var label = new GameObject("FPS", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        var rect = label.rectTransform;
        rect.SetParent(overlay.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-16, -6);
        rect.sizeDelta = new Vector2(130, 25);
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.Right;
        label.fontSize = 18;
        label.outlineColor = new Color32(5, 16, 29, 230);
        label.outlineWidth = .2f;
        label.enabled = PlayerPrefs.GetInt(VisibilityKey, 1) != 0;
        overlayCounter = label.gameObject.AddComponent<FpsCounterText>();
    }

    private void Awake()
    {
        ResolveReferences();
        _format = prefix + "{0}";
    }

    // SampleScene also contains a legacy counter and can be opened directly.
    private void Start()
    {
        if (overlayCounter != null && overlayCounter != this)
        {
            targetText.enabled = false;
            enabled = false;
        }
    }

    private void OnValidate()
    {
        refreshInterval = Mathf.Max(0.05f, refreshInterval);
        ResolveReferences();
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
        {
            targetText.enabled = !targetText.enabled;
            PlayerPrefs.SetInt(VisibilityKey, targetText.enabled ? 1 : 0);
            _frames = 0;
            _elapsedTime = 0f;
        }
        if (!targetText.enabled) return;

        _frames++;
        _elapsedTime += Time.unscaledDeltaTime;

        if (_elapsedTime < refreshInterval)
        {
            return;
        }

        var fps = Mathf.RoundToInt(_frames / _elapsedTime);
        if (fps != _lastFps)
        {
            targetText.SetText(_format, fps);
            _lastFps = fps;
        }
        _frames = 0;
        _elapsedTime = 0f;
    }

    private void ResolveReferences()
    {
        if (targetText == null)
        {
            targetText = GetComponent<TMP_Text>();
        }
    }
}
