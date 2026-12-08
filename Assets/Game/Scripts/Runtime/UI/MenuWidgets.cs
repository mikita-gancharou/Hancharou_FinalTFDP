using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Racing.UI
{
    /// <summary>
    /// Menu input from the UI action map: navigate with key repeat, submit, cancel. Works on the
    /// project-wide actions (any device) or a player's own copy (their device only). Reads
    /// unscaled time so it works while the game is paused. The mouse comes along: any mouse for
    /// the project-wide actions, only a mouse the player owns for their own copy.
    /// </summary>
    public sealed class MenuInput
    {
        const float RepeatDelay = 0.35f;
        const float RepeatRate = 0.12f;

        readonly InputAction navigate, submit, cancel;
        readonly Queue<(Vector2Int direction, float time)> taps = new();
        readonly Mouse ownMouse;
        readonly bool anyMouse;
        Vector2Int held;
        float repeatAt;

        public MenuInput(InputActionAsset actions)
        {
            var asset = actions != null ? actions : InputSystem.actions;
            var map = asset.FindActionMap("UI", true);
            navigate = map.FindAction("Navigate", true);
            submit = map.FindAction("Submit", true);
            cancel = map.FindAction("Cancel", true);
            // Every press counts, even one that starts and ends between two frames and so never
            // shows in ReadValue.
            navigate.performed += context =>
            {
                var direction = Direction(context.ReadValue<Vector2>());
                if (direction != Vector2Int.zero && direction != held && taps.Count < 4)
                    taps.Enqueue((direction, Time.unscaledTime));
            };

            // A copy limited to some devices answers to a mouse among them, if any.
            var devices = asset.devices;
            if (devices.HasValue)
            {
                foreach (var device in devices.Value)
                    if (device is Mouse mouse)
                        ownMouse = mouse;
            }
            else
            {
                anyMouse = true;
            }

            map.Enable();
        }

        /// <summary>The mouse this menu answers to, or null.</summary>
        public Mouse MouseDevice => anyMouse ? Mouse.current : ownMouse;

        public bool Submit => submit.WasPressedThisFrame();

        /// <summary>Esc / B, or a right click.</summary>
        public bool Cancel
        {
            get
            {
                if (cancel.WasPressedThisFrame())
                    return true;
                var mouse = MouseDevice;
                return mouse != null && mouse.rightButton.wasPressedThisFrame;
            }
        }

        static Vector2Int Direction(Vector2 v)
        {
            if (Mathf.Abs(v.x) > 0.5f && Mathf.Abs(v.x) >= Mathf.Abs(v.y)) return new Vector2Int(v.x > 0f ? 1 : -1, 0);
            if (Mathf.Abs(v.y) > 0.5f) return new Vector2Int(0, v.y > 0f ? 1 : -1);
            return Vector2Int.zero;
        }

        /// <summary>A step on press, then repeated while held.</summary>
        public Vector2Int Step()
        {
            float now = Time.unscaledTime;
            while (taps.Count > 0)
            {
                var (direction, time) = taps.Dequeue();
                if (now - time > 0.3f)
                    continue; // pressed while another screen was reading
                held = direction;
                repeatAt = now + RepeatDelay;
                return direction;
            }

            Vector2Int d = Direction(navigate.ReadValue<Vector2>());
            if (d != held)
            {
                held = d;
                repeatAt = now + RepeatDelay;
                return d;
            }

            if (d != Vector2Int.zero && now >= repeatAt)
            {
                repeatAt = now + RepeatRate;
                return d;
            }

            return Vector2Int.zero;
        }
    }

    /// <summary>
    /// A vertical menu: buttons and left/right options, one always selected, so a pad never loses
    /// focus. The mouse selects by hovering, a left click activates, and a click on the left or
    /// right half of an option's value steps it back or forward (on its name, forward).
    /// </summary>
    public sealed class MenuList
    {
        public sealed class Item
        {
            public string label;
            public string[] options;
            public int value;
            public Action submit;
            public Action<int> changed;
            public bool enabled = true;

            /// <summary>The whole row: what the mouse hits.</summary>
            public RectTransform row;

            public Text text;
            public Text valueText, back, forward;
        }

        const float Indent = 18f;
        const float ArrowPad = 10f;
        static readonly Color Disabled = new(0.45f, 0.45f, 0.45f);

        readonly List<Item> items = new();
        readonly RectTransform root;
        readonly Image bar;
        readonly int fontSize;
        readonly float spacing;
        readonly float width;
        readonly TextAnchor align;
        Canvas canvas;
        int selected;

        public Color highlight = UIKit.Accent;
        public Color normal = Color.white;
        public bool Active = true;

        /// <summary>Where an option's value starts, as a fraction of the row from the left. Set before adding options.</summary>
        public float valueColumn = 0.5f;

        public int Selected => selected;
        public IReadOnlyList<Item> Items => items;

        public MenuList(Transform parent, Vector2 anchor, Vector2 position, float width, int fontSize = 30, float spacing = 46f, TextAnchor align = TextAnchor.MiddleLeft)
        {
            root = UIKit.Rect("Menu", parent, anchor, new Vector2(0.5f, 1f), position, new Vector2(width, 10f));
            this.fontSize = fontSize;
            this.spacing = spacing;
            this.width = width;
            this.align = align;

            // The selection bar, first so it draws behind the rows.
            bar = UIKit.Panel("Highlight", root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(width, spacing - 6f), Color.clear);
            UIKit.Panel("Edge", bar.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(5f, spacing - 6f), UIKit.Accent);
        }

        public Item Button(string label, Action submit) => Add(new Item { label = label, submit = submit });

        public Item Option(string label, string[] options, int value, Action<int> changed) =>
            Add(new Item { label = label, options = options, value = Mathf.Clamp(value, 0, options.Length - 1), changed = changed });

        Item Add(Item item)
        {
            item.row = UIKit.Rect(item.label, root, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -items.Count * spacing), new Vector2(width, spacing));
            bool option = item.options != null;
            var labelAlign = option ? TextAnchor.MiddleLeft : align;
            bool left = labelAlign == TextAnchor.MiddleLeft;
            item.text = Cell("Label", item.row, 0f, option ? valueColumn : 1f, left ? Indent : 0f, 0f, labelAlign);
            if (option)
            {
                item.valueText = Cell("Value", item.row, valueColumn, 1f, 0f, ArrowPad, TextAnchor.MiddleCenter);
                item.back = Cell("Back", item.row, valueColumn, 1f, 0f, ArrowPad, TextAnchor.MiddleLeft);
                item.forward = Cell("Forward", item.row, valueColumn, 1f, 0f, ArrowPad, TextAnchor.MiddleRight);
                item.back.text = "<";
                item.forward.text = ">";
            }

            items.Add(item);
            Refresh();
            return item;
        }

        /// <summary>A label spanning a horizontal slice of the row, from <paramref name="from"/> to <paramref name="to"/>.</summary>
        Text Cell(string name, RectTransform row, float from, float to, float padLeft, float padRight, TextAnchor textAlign)
        {
            var text = UIKit.Label(name, row, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, "", fontSize, textAlign, normal, true);
            var rect = text.rectTransform;
            rect.anchorMin = new Vector2(from, 0f);
            rect.anchorMax = new Vector2(to, 1f);
            rect.offsetMin = new Vector2(padLeft, 0f);
            rect.offsetMax = new Vector2(-padRight, 0f);
            return text;
        }

        public void Select(int index)
        {
            selected = Mathf.Clamp(index, 0, items.Count - 1);
            Refresh();
        }

        public void Handle(MenuInput input)
        {
            if (!Active || items.Count == 0)
                return;
            MenuCursor.Keep();
            int before = selected;
            var step = input.Step();
            if (step.y != 0)
            {
                for (int k = 0; k < items.Count; k++)
                {
                    selected = (selected - step.y + items.Count) % items.Count;
                    if (items[selected].enabled) break;
                }
            }

            var item = items[selected];
            if (step.x != 0 && item.options != null && item.enabled)
                Change(item, step.x);

            if (input.Submit && item.enabled)
                Activate(item);
            else
                Point(input.MouseDevice);

            if (selected != before)
                Audio.MenuSound.Move();
            Refresh();
        }

        void Activate(Item item)
        {
            if (item.submit != null)
            {
                Playtest.Telemetry.Event("menu_pick", ("item", item.label));
                Audio.MenuSound.Accept();
                item.submit();
            }
            else if (item.options != null)
            {
                Change(item, 1);
            }
        }

        void Change(Item item, int step)
        {
            item.value = (item.value + step + item.options.Length) % item.options.Length;
            Playtest.Telemetry.Event("menu_option", ("item", item.label), ("value", item.options[item.value]));
            Audio.MenuSound.Change();
            item.changed?.Invoke(item.value);
        }

        /// <summary>Hover selects (only when the mouse moves, so it never fights the keys); a left click activates.</summary>
        void Point(Mouse mouse)
        {
            if (mouse == null)
                return;
            Vector2 point = mouse.position.ReadValue();
            var camera = EventCamera();
            int hover = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].enabled && RectTransformUtility.RectangleContainsScreenPoint(items[i].row, point, camera))
                {
                    hover = i;
                    break;
                }
            }

            if (hover < 0)
                return;
            if (mouse.delta.ReadValue().sqrMagnitude > 0f)
                selected = hover;
            if (!mouse.leftButton.wasPressedThisFrame)
                return;

            selected = hover;
            var item = items[hover];
            if (item.options != null && item.submit == null)
                Change(item, Side(item, point, camera));
            else
                Activate(item);
        }

        /// <summary>-1 on the left half of an option's value (the "&lt;"), otherwise +1.</summary>
        int Side(Item item, Vector2 point, Camera camera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(item.row, point, camera, out var local))
                return 1;
            var rect = item.row.rect;
            float t = Mathf.InverseLerp(rect.xMin, rect.xMax, local.x);
            return t >= valueColumn && t < (valueColumn + 1f) * 0.5f ? -1 : 1;
        }

        /// <summary>Null for an overlay canvas, the canvas camera otherwise.</summary>
        Camera EventCamera()
        {
            if (canvas == null)
            {
                canvas = root.GetComponentInParent<Canvas>();
                if (canvas == null)
                    return null;
                canvas = canvas.rootCanvas;
            }

            return canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        }

        public void Refresh()
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                bool on = i == selected && Active;
                var color = !item.enabled ? Disabled : on ? highlight : normal;
                item.text.text = item.label;
                item.text.color = color;
                if (item.valueText != null)
                {
                    item.valueText.text = item.options[item.value];
                    item.valueText.color = color;
                    var arrows = !item.enabled ? Disabled : on ? highlight : UIKit.Dim;
                    item.back.color = arrows;
                    item.forward.color = arrows;
                }
            }

            bool shown = Active && items.Count > 0 && items[selected].enabled;
            bar.enabled = shown;
            bar.transform.GetChild(0).gameObject.SetActive(shown);
            bar.color = new Color(highlight.r, highlight.g, highlight.b, 0.16f);
            bar.rectTransform.anchoredPosition = new Vector2(0f, -selected * spacing - 3f);
        }
    }
}
