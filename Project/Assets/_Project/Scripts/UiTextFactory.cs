#nullable enable

using TMPro;
using UnityEngine;

namespace com.heynow.project {
    /// <summary>
    /// Shared factory for runtime TextMeshProUGUI elements.
    /// Defaults to <see cref="TextOverflowModes.Truncate"/> rather than Ellipsis so
    /// fonts without a dedicated bold typeface (such as LiberationSans SDF) never
    /// emit missing-ellipsis Console warnings.
    /// </summary>
    public static class UiTextFactory {
        public static TextMeshProUGUI CreateText(
            Transform parent,
            string name,
            float fontSize,
            Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            FontStyles style = FontStyles.Normal,
            string text = "",
            TextOverflowModes overflow = TextOverflowModes.Truncate,
            TextWrappingModes wrapping = TextWrappingModes.Normal) {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.fontStyle = style;
            tmp.overflowMode = overflow;
            tmp.textWrappingMode = wrapping;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
