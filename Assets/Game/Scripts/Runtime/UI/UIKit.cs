using UnityEngine;
using UnityEngine.UI;

namespace Racing.UI
{
    /// <summary>Builds uGUI pieces from code: canvases, text, panels and bars. Broadcast style: dark bands, bold text.</summary>
    public static class UIKit
    {
        public static readonly Color Band = new(0.05f, 0.05f, 0.06f, 0.78f);
        public static readonly Color Accent = new(1f, 0.62f, 0.12f);
        public static readonly Color Dim = new(0.7f, 0.7f, 0.7f);

        static Font heading, body, builtin;

        /// <summary>
        /// Kenney Vector Future (CC0) for titles, headers, buttons and big numbers. Loaded from a
        /// Resources folder so it ships in WebGL and desktop builds; Unity's built-in font if missing.
        /// </summary>
        public static Font Font => heading != null ? heading : heading = Load("kenvector_future");

        /// <summary>The thin cut of the same face, for body text, hints and small labels.</summary>
        public static Font BodyFont => body != null ? body : body = Load("kenvector_future_thin");

        static Font Builtin => builtin != null ? builtin : builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        static Font Load(string name)
        {
            var loaded = Resources.Load<Font>(name);
            return loaded != null ? loaded : Builtin;
        }

        /// <summary>An overlay canvas, or one drawn in a camera's viewport for split screen.</summary>
        public static Canvas Canvas(string name, Camera camera = null, int order = 0)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            if (camera != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 0.5f;
            }
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }

            canvas.sortingOrder = order;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            float aspect = camera != null ? camera.rect.width * Screen.width / Mathf.Max(1f, camera.rect.height * Screen.height) : 16f / 9f;
            scaler.matchWidthOrHeight = aspect > 1.4f ? 0.15f : 1f;
            return canvas;
        }

        public static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        public static RectTransform Stretch(string name, Transform parent)
        {
            var rect = Rect(name, parent, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        public static Image Panel(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color color)
        {
            var rect = Rect(name, parent, anchor, pivot, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text Label(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size,
            string text, int fontSize, TextAnchor align, Color color, bool bold = false)
        {
            var rect = Rect(name, parent, anchor, pivot, position, size);
            var label = rect.gameObject.AddComponent<Text>();
            // Bold text takes the heavy cut, the rest the thin one. The Kenney face needs no
            // synthetic bold; only the built-in fallback does.
            var face = bold ? Font : BodyFont;
            label.font = face;
            label.text = text;
            label.fontSize = fontSize;
            label.alignment = align;
            label.color = color;
            label.fontStyle = bold && face == Builtin ? FontStyle.Bold : FontStyle.Normal;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            var shadow = rect.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(2f, -2f);
            return label;
        }

        /// <summary>A bar: background plus a fill whose width follows <see cref="SetBar"/>.</summary>
        public static RectTransform Bar(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size, Color fill, out Image fillImage)
        {
            var back = Panel(name, parent, anchor, pivot, position, size, new Color(0f, 0f, 0f, 0.55f));
            var fillRect = Rect("Fill", back.transform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            fillImage = fillRect.gameObject.AddComponent<Image>();
            fillImage.color = fill;
            fillImage.raycastTarget = false;
            return (RectTransform)back.transform;
        }

        public static void SetBar(Image fill, float value)
        {
            var rect = fill.rectTransform;
            rect.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        }

        public static string Time(float seconds)
        {
            if (float.IsInfinity(seconds) || seconds < 0f)
                return "--:--.--";
            int minutes = (int)(seconds / 60f);
            float rest = seconds - minutes * 60f;
            return $"{minutes}:{rest:00.00}";
        }

        public static string Ordinal(int n) => n switch
        {
            1 => "1st",
            2 => "2nd",
            3 => "3rd",
            _ => n + "th",
        };
    }
}
