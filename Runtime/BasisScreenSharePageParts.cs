using System;
using Basis.BasisUI;
using Basis.BasisUI.Styling;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>What the screen sharing page is put together from.</summary>
internal static class BasisScreenSharePageParts
{
    public const float SmallText = 20f, RowText = 22f;

    public static UiStylePalette Palette => UiStyleSettings.GetActivePalette();

    public static PanelElementDescriptor AddCard(RectTransform parent)
    {
        PanelElementDescriptor card = PanelElementDescriptor.CreateNew(PanelElementDescriptor.ElementStyles.Group, parent);
        if (card.Header != null)
        {
            card.Header.gameObject.SetActive(false);
        }
        return card;
    }

    /// <summary>A section whose rows are made when it opens.</summary>
    public static PanelSectionToggle AddSection(RectTransform page, string titleKey, bool open, Action<RectTransform> rows, out PanelElementDescriptor box)
    {
        PanelSectionToggle section = PanelSectionToggle.CreateNewEntry(page);
        PanelElementDescriptor card = PanelSectionToggleHelpers.CreateCollapsibleContentGroup(section, page, BasisLocalization.Get(titleKey), false);
        PanelSectionToggleHelpers.DeferRows(section, card, rows);
        PanelSectionToggleHelpers.FinalizeCollapsibleGroup(section, card, open, _ => Relayout(card.ContentParent, page));
        box = card;
        return section;
    }

    public static void Relayout(Transform from, RectTransform page)
    {
        RectTransform start = from as RectTransform;
        while (start != null && start != page && !start.gameObject.activeInHierarchy)
        {
            start = start.parent as RectTransform;
        }
        if (start != null)
        {
            PanelElementDescriptor.RebuildLayoutChain(start, page);
        }
    }

    public static RectTransform AddRect(Transform parent, string name)
    {
        GameObject made = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
        made.transform.SetParent(parent, false);
        return (RectTransform)made.transform;
    }

    public static RectTransform AddLine(Transform parent, string name, float height, float spacing)
    {
        RectTransform rect = AddRect(parent, name);
        rect.sizeDelta = new Vector2(0f, height);
        LayoutElement layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = height;
        HorizontalLayoutGroup line = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
        line.spacing = spacing;
        line.childAlignment = TextAnchor.MiddleLeft;
        line.childControlWidth = line.childControlHeight = true;
        line.childForceExpandWidth = line.childForceExpandHeight = false;
        return rect;
    }

    /// <summary>Texts below each other, in the width the rest of the line leaves.</summary>
    public static RectTransform AddWords(RectTransform line)
    {
        RectTransform words = AddRect(line, "Words");
        VerticalLayoutGroup stack = words.gameObject.AddComponent<VerticalLayoutGroup>();
        stack.childControlWidth = stack.childControlHeight = stack.childForceExpandWidth = true;
        stack.childForceExpandHeight = false;
        stack.spacing = 4f;
        LayoutElement layout = words.gameObject.AddComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = 0f;
        layout.flexibleWidth = 1f;
        return words;
    }

    public static void Fix(Component part, float width, float height)
    {
        if (!part.TryGetComponent(out LayoutElement layout))
        {
            layout = part.gameObject.AddComponent<LayoutElement>();
        }
        layout.minWidth = layout.preferredWidth = width;
        layout.minHeight = layout.preferredHeight = height;
        layout.flexibleWidth = layout.flexibleHeight = 0f;
    }

    public static void Fill(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    public static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    public static Image AddShape(Transform parent, string name, float radius, PanelElementDescriptor like)
    {
        Image image = AddRect(parent, name).gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        if (like.TryGetComponent(out Image shape))
        {
            image.material = shape.material;
            image.sprite = shape.sprite;
            image.type = Image.Type.Sliced;
            // The menu's round picture has corners of 50 units.
            image.pixelsPerUnitMultiplier = 50f / radius;
        }
        return image;
    }

    public static Image AddIcon(Transform parent, string address, Color color)
    {
        Image image = AddRect(parent, "Icon").gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.preserveAspect = true;
        image.material = BasisWaveformGraphic.ResolveOverlayMaterial();
        image.sprite = AddressableAssets.GetSprite(address);
        image.color = color;
        return image;
    }

    /// <summary>The dark place a picture is shown in, with an icon for as long as there is none.</summary>
    public static BasisScreenSharePicture AddPicture(RectTransform well, string icon, float iconSize, Material material, out Image shownIcon)
    {
        shownIcon = AddIcon(well, icon, Faded(Color.white, 0.6f));
        Place(shownIcon.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(iconSize, iconSize));
        BasisScreenSharePicture picture = AddRect(well, "Picture").gameObject.AddComponent<BasisScreenSharePicture>();
        Fill(picture.rectTransform);
        picture.raycastTarget = false;
        picture.material = material;
        picture.enabled = false;
        return picture;
    }

    public static Image AddWell(Transform parent, PanelElementDescriptor like)
    {
        Image well = AddShape(parent, "Well", 10f, like);
        well.color = new Color(0.03f, 0.02f, 0.06f, 0.45f);
        return well;
    }

    public static Color Faded(Color color, float alpha)
    {
        color.a *= alpha;
        return color;
    }

    public static TextMeshProUGUI AddLabel(Transform parent, string name, TextMeshProUGUI like, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI label = AddRect(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
        label.raycastTarget = false;
        // Names of windows and players are shown as they are written.
        label.richText = false;
        label.parseCtrlCharacters = false;
        label.font = like.font;
        label.fontSharedMaterial = like.fontSharedMaterial;
        label.fontStyle = like.fontStyle;
        label.color = like.color;
        label.fontSize = size;
        label.alignment = alignment;
        FitOneLine(label, size * 0.7f, size);
        return label;
    }

    public static void FitOneLine(TextMeshProUGUI label, float smallest, float largest)
    {
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.enableAutoSizing = true;
        label.fontSizeMin = smallest;
        label.fontSizeMax = largest;
    }

    public static PanelButton AddButton(RectTransform line, string style, float width, float height, float textSize)
    {
        PanelButton button = PanelButton.CreateNew(style, line);
        Fix(button, width, height);
        TextMeshProUGUI label = button.Descriptor.TitleLabel;
        label.margin = new Vector4(14f, 2f, 14f, 2f);
        FitOneLine(label, textSize * 0.6f, textSize);
        return button;
    }

    public static void Set(TextMeshProUGUI label, string text)
    {
        bool shown = !string.IsNullOrEmpty(text);
        if (label.gameObject.activeSelf != shown)
        {
            label.gameObject.SetActive(shown);
        }
        if (shown && label.text != text)
        {
            label.SetText(text);
        }
    }

    public static bool Show(Component part, bool shown)
    {
        if (part == null || part.gameObject.activeSelf == shown)
        {
            return false;
        }
        part.gameObject.SetActive(shown);
        return true;
    }

    public static void Remove(GameObject made)
    {
        made.SetActive(false);
        UnityEngine.Object.Destroy(made);
    }
}
