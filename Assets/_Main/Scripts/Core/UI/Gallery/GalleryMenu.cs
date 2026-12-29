using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class GalleryMenu : MonoBehaviour
{
    [SerializeField, InspectorName("相册面板")] private CanvasGroup root;
    [SerializeField, InspectorName("原有示例图标")] private Sprite[] galleryIcons;
    [SerializeField, InspectorName("相框按钮")] private Button[] galleryPreviewButtons;
    [SerializeField, InspectorName("大图面板")] private CanvasGroup previewPanel;
    [SerializeField, InspectorName("大图返回按钮")] private Button BackButton;
    [SerializeField, InspectorName("大图")] private RawImage image;

    private const int PageSize = 16;
    private readonly Image[] icons = new Image[PageSize];
    private readonly TMP_Text[] marks = new TMP_Text[PageSize];
    private readonly Image[] badges = new Image[PageSize];
    private GalleryCatalog.Entry[] items = Array.Empty<GalleryCatalog.Entry>();
    private GalleryCatalog.Labels labels;
    private Button previous, next, close;
    private TMP_Text count, pageNumber, message;
    private Image statusBar;
    private CanvasGroup grid;
    private GameObject returnFocus;
    private TMP_FontAsset font;
    private int page, selected, preview = -1, actionFrame;
    private bool opened, ready;
    private int PageCount => (items.Length + PageSize - 1) / PageSize;
    private int OnPage => Mathf.Min(PageSize, items.Length - page * PageSize);

    private void Awake()
    {
        Show(root, false);
        Show(previewPanel, false);
        if (!image) image = previewPanel.GetComponentInChildren<RawImage>(true);
        if (!BackButton) BackButton = previewPanel.GetComponentInChildren<Button>(true);
        image.texture = null;
        // The authored sample nests an extra Button with a hard-coded sprite callback.
        // Keep that serialized UnityEvent intact, but route all live clicks through the frames.
        var layout = root.GetComponentInChildren<VerticalLayoutGroup>(true);
        galleryPreviewButtons = layout.GetComponentsInChildren<Button>(true)
            .Where(b => b.transform.parent.GetComponent<HorizontalLayoutGroup>()).ToArray();
        foreach (var frame in galleryPreviewButtons)
            foreach (var nested in frame.GetComponentsInChildren<Button>(true))
                if (nested != frame) nested.gameObject.SetActive(false);
        close = root.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.transform.parent == root.transform);
        if (galleryPreviewButtons.Length != PageSize || !close || !BackButton)
        {
            Debug.LogWarning("The gallery needs 16 frames and both return buttons.");
            enabled = false;
            return;
        }
        grid = layout.gameObject.AddComponent<CanvasGroup>();
        GalleryConfig.Load();
    }

    private static void Show(CanvasGroup group, bool visible)
    {
        group.alpha = visible ? 1 : 0;
        group.interactable = group.blocksRaycasts = visible;
    }

    private static T Create<T>(Transform parent, string name, float x, float y, float width, float height) where T : Component
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.gameObject.layer = parent.gameObject.layer;
        rect.SetParent(parent, false);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
        return rect.gameObject.AddComponent<T>();
    }

    private TMP_Text Label(Transform parent, string name, float x, float y, float width, float size)
    {
        var label = Create<TextMeshProUGUI>(parent, name, x, y, width, size * 1.6f);
        label.raycastTarget = false;
        label.font = font;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.richText = false;
        return label;
    }

    private void Bind(Button button, bool diamond = false)
    {
        var focus = button.gameObject.AddComponent<GalleryFocus>();
        focus.owner = this;
        focus.diamond = diamond;
        button.navigation = new Navigation { mode = Navigation.Mode.Explicit };
        button.transition = Selectable.Transition.ColorTint;
        var colors = ColorBlock.defaultColorBlock;
        colors.selectedColor = new Color(1, 0.68f, 0.28f);
        colors.highlightedColor = new Color(1, 0.85f, 0.6f);
        button.colors = colors;
    }

    private void BindReturn(Button button)
    {
        Bind(button);
        var caption = button.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i != button.image);
        if (!caption) return;
        caption.rectTransform.anchoredPosition = Vector2.zero;
        caption.raycastTarget = false;
        // Keep the former caption's lower edge clickable on the button itself.
        button.image.raycastPadding = new Vector4(0, -10, 0, 0);
    }

    private Button Arrow(int direction)
    {
        bool left = direction < 0;
        var icon = Create<Image>(root.transform, left ? "Previous" : "Next", direction * 900, -115, 98, 110);
        icon.sprite = Resources.Load<Sprite>(left ? "UI/Gallery/film_0000s_0001_左指针" : "UI/Gallery/film_0000s_0000_右指针");
        icon.preserveAspect = true;
        var button = icon.gameObject.AddComponent<Button>();
        button.targetGraphic = icon;
        Bind(button);
        button.onClick.AddListener(() => Step(direction));
        return button;
    }

    private void Build()
    {
        ready = true;
        font = Resources.Load<TMP_FontAsset>("Fonts/SourceHanSansCN-Regular SDF");
        // Fill the letterbox as well, so a wide or tall window cannot click through to New Game.
        var blocker = Create<Image>(root.transform, "Gallery backdrop", 0, 0, 10000, 10000);
        blocker.color = Color.black;
        blocker.transform.SetAsFirstSibling();
        BindReturn(close);
        BindReturn(BackButton);
        for (int i = 0; i < PageSize; i++)
        {
            var frame = galleryPreviewButtons[i];
            Bind(frame, true);
            int slot = i;
            frame.onClick.AddListener(() => OpenSlot(slot));
            var mask = Create<Image>(frame.transform, "Photo mask", 0, 0, 147, 147);
            mask.raycastTarget = false;
            mask.transform.localRotation = Quaternion.Euler(0, 0, 45);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var icon = icons[i] = Create<Image>(mask.transform, "Thumbnail", 0, 0, 210, 210);
            icon.raycastTarget = false;
            icon.transform.localRotation = Quaternion.Euler(0, 0, -45);
            badges[i] = Create<Image>(frame.transform, "Badge", 0, 0, 130, 42);
            badges[i].color = new Color(0.09f, 0.09f, 0.14f, 0.9f);
            badges[i].raycastTarget = false;
            marks[i] = Label(frame.transform, "Status", 0, 0, 152, 24);
        }

        previous = Arrow(-1);
        next = Arrow(1);
        var plate = Create<Image>(root.transform, "Collection", -805, 328, 480, 145);
        plate.color = new Color(0.09f, 0.09f, 0.14f, 0.92f);
        count = Label(plate.transform, "Count", 0, 30, 470, 38);
        pageNumber = Label(plate.transform, "Page", 0, -30, 430, 36);
        statusBar = Create<Image>(root.transform, "Contrast", 0, 0, 1500, 82);
        statusBar.color = new Color(0.09f, 0.09f, 0.14f, 0.95f);
        statusBar.raycastTarget = false;
        message = Label(statusBar.transform, "Message", 0, 0, 1500, 38);
    }

    public void Open()
    {
        if (opened || !isActiveAndEnabled || DIALOGUE.InputRouter.MenuOwnsInput) return;
        if (!ready) Build();
        var catalog = GalleryCatalog.Load();
        if (!catalog) { Debug.LogWarning("Missing GoldfishGallery."); return; }
        labels = LocalizationSettings.SelectedLocale?.Identifier.Code == "zh-Hans" ? catalog.zh : catalog.en;
        bool valid = catalog.TryRead(out items);
        returnFocus = EventSystem.current.currentSelectedGameObject;
        opened = true;
        actionFrame = Time.frameCount;
        Show(root, true);
        Resize();
        // This fixed-size frame does not resize with the canvas. Fit after CanvasScaler runs.
        Canvas.preWillRenderCanvases += Resize;
        LoadPage(0, 0);
        if (!valid) Status(labels.unavailable);
    }

    private void Resize()
    {
        var frame = (RectTransform)transform;
        var size = frame.rect.size;
        var available = ((RectTransform)frame.parent).rect.size;
        if (available.x <= 0 || available.y <= 0 || size.x <= 0 || size.y <= 0) return;
        var scale = Vector3.one * Mathf.Min(available.x / size.x, available.y / size.y);
        if (frame.localScale != scale) frame.localScale = scale;
    }

    private void Status(string text)
    {
        message.text = text;
        statusBar.enabled = message.enabled = !string.IsNullOrEmpty(text);
        var position = new Vector2(0, items.Length == 0 ? -115 : -672);
        statusBar.rectTransform.anchoredPosition = position;
    }

    private void LoadPage(int number, int slot)
    {
        page = number;
        selected = Mathf.Clamp(slot, 0, Mathf.Max(0, OnPage - 1));
        preview = -1;
        image.texture = null;
        Show(previewPanel, false);
        Show(grid, true);
        count.transform.parent.gameObject.SetActive(true);
        close.interactable = true;
        pageNumber.text = $"{(PageCount == 0 ? 0 : page + 1)} / {PageCount}";
        count.text = labels.collected.Replace("{0}", items.Count(e => GalleryConfig.ImageIsUnlocked(e.id)).ToString())
            .Replace("{1}", items.Length.ToString());
        previous.gameObject.SetActive(page > 0);
        next.gameObject.SetActive(page + 1 < PageCount);
        for (int i = 0; i < PageSize; i++)
        {
            var frame = galleryPreviewButtons[i];
            var item = i < OnPage ? items[page * PageSize + i] : null;
            bool unlocked = item != null && GalleryConfig.ImageIsUnlocked(item.id);
            var sprite = unlocked ? item.thumbnail : null;
            icons[i].sprite = sprite;
            icons[i].enabled = sprite != null;
            if (sprite)
            {
                var size = sprite.rect.size;
                icons[i].rectTransform.sizeDelta = size * (210 / Mathf.Min(size.x, size.y));
            }
            frame.interactable = item != null;
            frame.image.enabled = item != null;
            var mark = marks[i];
            bool fresh = unlocked && GalleryConfig.activeConfig.newImages.Contains(item.id);
            badges[i].enabled = fresh;
            mark.text = item == null ? "" : !unlocked ? labels.locked : fresh ? labels.fresh : sprite ? "" : "CG";
            mark.color = fresh ? new Color(1, 0.8f, 0.34f) : Color.white;
        }
        Status(GalleryConfig.Failed ? labels.error : items.Length == 0 ? labels.empty : "");
        Focus(OnPage > 0 ? galleryPreviewButtons[selected] : close);
    }

    private void Focus(Button button)
    {
        EventSystem.current.SetSelectedGameObject(button.gameObject);
    }

    private bool Accept() => opened && actionFrame != Time.frameCount && !DIALOGUE.InputRouter.MenuOwnsInput;

    private void OpenSlot(int slot)
    {
        if (!Accept() || preview >= 0 || slot < 0 || slot >= OnPage) return;
        selected = slot;
        Focus(galleryPreviewButtons[slot]);
        TryPreview(page * PageSize + slot);
    }

    // Serialized sample callback retained for scene compatibility. Never trust a sprite as unlock evidence.
    public void ShowPreviewIamge(Sprite sprite)
    {
        if (sprite && selected < OnPage && icons[selected].sprite == sprite) OpenSlot(selected);
    }

    private bool TryPreview(int index)
    {
        var item = items[index];
        if (!GalleryConfig.ImageIsUnlocked(item.id)) return false;
        var texture = Resources.Load<Texture2D>(item.fullImage);
        if (!texture) { Status(labels.unavailable); return false; }
        actionFrame = Time.frameCount;
        preview = index;
        Show(grid, false);
        count.transform.parent.gameObject.SetActive(false);
        close.interactable = false;
        Show(previewPanel, true);
        image.texture = texture;
        // The authored preview background extends slightly beyond the frame.
        // Fit the artwork to their intersection in panel space, independent of canvas scale.
        var frame = (RectTransform)transform;
        var panel = (RectTransform)previewPanel.transform;
        var min = Vector2.Max(panel.rect.min, panel.InverseTransformPoint(frame.TransformPoint(frame.rect.min)));
        var max = Vector2.Min(panel.rect.max, panel.InverseTransformPoint(frame.TransformPoint(frame.rect.max)));
        var size = max - min;
        var natural = new Vector2(texture.width, texture.height);
        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = Vector2.one * 0.5f;
        rect.anchoredPosition = (min + max) * 0.5f - panel.rect.center;
        rect.sizeDelta = natural * Mathf.Min(size.x / natural.x, size.y / natural.y);
        previous.gameObject.SetActive(FindUnlocked(-1) >= 0);
        next.gameObject.SetActive(FindUnlocked(1) >= 0);
        GalleryConfig.Viewed(item.id);
        Status(GalleryConfig.Failed ? labels.error : "");
        Focus(BackButton);
        return true;
    }

    private int FindUnlocked(int direction)
    {
        for (int i = preview + direction; i >= 0 && i < items.Length; i += direction)
            if (GalleryConfig.ImageIsUnlocked(items[i].id)) return i;
        return -1;
    }

    private void Step(int direction)
    {
        if (!Accept()) return;
        if (preview >= 0)
        {
            for (int i = preview + direction; i >= 0 && i < items.Length; i += direction)
                if (TryPreview(i)) break;
        }
        else if (page + direction >= 0 && page + direction < PageCount)
        {
            actionFrame = Time.frameCount;
            LoadPage(page + direction, 0);
        }
    }

    internal void Move(MoveDirection direction)
    {
        if (!Accept()) return;
        if (direction == MoveDirection.Left || direction == MoveDirection.Right)
        {
            int delta = direction == MoveDirection.Left ? -1 : 1;
            if (preview >= 0 || selected + delta < 0 || selected + delta >= OnPage)
            {
                Step(delta);
                return;
            }
            selected += delta;
        }
        else if (preview < 0 && OnPage > 0)
        {
            var current = galleryPreviewButtons[selected].transform.position;
            float best = float.PositiveInfinity;
            for (int i = 0; i < OnPage; i++)
            {
                var offset = galleryPreviewButtons[i].transform.position - current;
                if ((direction == MoveDirection.Up ? offset.y : -offset.y) <= 0 || offset.sqrMagnitude >= best) continue;
                selected = i;
                best = offset.sqrMagnitude;
            }
        }
        if (preview < 0 && OnPage > 0) Focus(galleryPreviewButtons[selected]);
    }

    private void LateUpdate()
    {
        if (!Accept()) return;
        var target = EventSystem.current.currentSelectedGameObject;
        if (!target || !target.transform.IsChildOf(root.transform))
            Focus(preview >= 0 ? BackButton : OnPage > 0 ? galleryPreviewButtons[selected] : close);
        var keys = Keyboard.current;
        if (keys == null) return;
        if (keys.pageUpKey.wasPressedThisFrame) Step(-1);
        else if (keys.pageDownKey.wasPressedThisFrame) Step(1);
        else if (keys.escapeKey.wasPressedThisFrame) Back();
        else if (keys.spaceKey.wasPressedThisFrame && preview < 0) OpenSlot(selected);
    }

    internal void Back()
    {
        if (preview >= 0) HidePreviewImage();
        else Close();
    }

    public void HidePreviewImage()
    {
        if (!Accept() || preview < 0) return;
        actionFrame = Time.frameCount;
        LoadPage(page, selected);
    }

    public void Close()
    {
        if (!Accept()) return;
        if (preview >= 0) { HidePreviewImage(); return; }
        Hide();
        if (returnFocus && returnFocus.activeInHierarchy) EventSystem.current.SetSelectedGameObject(returnFocus);
        returnFocus = null;
    }

    private void Hide()
    {
        Canvas.preWillRenderCanvases -= Resize;
        opened = false;
        preview = -1;
        Show(previewPanel, false);
        Show(root, false);
        image.texture = null;
        foreach (var icon in icons) if (icon) icon.sprite = null;
    }

    private void OnDisable()
    {
        if (opened) Hide();
    }
}
