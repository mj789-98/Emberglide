using Emberglide.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.OnScreen;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Builds the GDD 14 landscape control layer: a virtual stick under the left thumb and
    /// Flap / Fire / Roar / Grab under the right.
    ///
    /// The controls point at gamepad control paths, which the Input System's on-screen
    /// components simulate. <see cref="Emberglide.Dragon.DragonInput"/> already binds those
    /// paths, so touch input arrives through exactly the same actions as a keyboard or pad —
    /// no branching, and no second input code path to keep in sync.
    /// </summary>
    public static class TouchControlsBuilder
    {
        // Designed against a 1920x1080 landscape reference. Both clusters sit low and
        // outboard, where thumbs actually rest when a phone is held in two hands.
        private static readonly Vector2 kReferenceResolution = new Vector2(1920f, 1080f);

        private const float kStickAreaSize = 380f;
        private const float kStickHandleSize = 150f;
        private const float kStickMargin = 260f;

        [MenuItem("Emberglide/Phase 1/Rebuild Touch Controls", priority = 30)]
        public static void RebuildInOpenScene()
        {
            GameObject existing = GameObject.Find("TouchControls");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            Build();
            Debug.Log("Emberglide: touch controls rebuilt in the open scene.");
        }

        public static GameObject Build()
        {
            EnsureEventSystem();

            var root = new GameObject("TouchControls",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(TouchControlsRoot));

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = kReferenceResolution;
            // Match on height: landscape phones vary far more in width than in height, and
            // anchoring to height keeps the thumb clusters a constant physical size.
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            var rootSo = new SerializedObject(root.GetComponent<TouchControlsRoot>());
            rootSo.FindProperty("_canvas").objectReferenceValue = canvas;
            rootSo.ApplyModifiedPropertiesWithoutUndo();

            // Order matters: the look surface is created first so it sits behind the buttons
            // in the hierarchy. uGUI raycasts topmost-first, so a press on FLAP goes to FLAP
            // and only empty right-hand space becomes a camera drag.
            BuildFreeLookArea(root.transform);
            BuildStick(root.transform);
            BuildButtons(root.transform);

            return root;
        }

        /// <summary>
        /// Invisible drag surface over the right half of the screen (GDD 14). Transparent but
        /// still a raycast target — an Image with zero alpha receives pointer events, which is
        /// exactly what an invisible gesture area needs.
        /// </summary>
        private static void BuildFreeLookArea(Transform parent)
        {
            var go = new GameObject("FreeLookArea", typeof(RectTransform));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);

            // Right half, full height.
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image surface = go.AddComponent<Image>();
            surface.color = new Color(0f, 0f, 0f, 0f);
            surface.raycastTarget = true;

            go.AddComponent<FreeLookArea>();
        }

        private static void BuildStick(Transform parent)
        {
            RectTransform area = CreateRect("StickArea", parent, new Vector2(0f, 0f),
                new Vector2(kStickMargin, kStickMargin), new Vector2(kStickAreaSize, kStickAreaSize));

            Image ring = area.gameObject.AddComponent<Image>();
            ring.sprite = BuiltinSprite("UI/Skin/Knob.psd");
            ring.color = new Color(1f, 1f, 1f, 0.14f);
            // The whole ring is the touch target, not just the handle — with a dynamic origin
            // the stick appears wherever the thumb lands, which is far more forgiving on glass.
            ring.raycastTarget = true;

            RectTransform handle = CreateRect("StickHandle", area, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(kStickHandleSize, kStickHandleSize));

            Image knob = handle.gameObject.AddComponent<Image>();
            knob.sprite = BuiltinSprite("UI/Skin/Knob.psd");
            knob.color = new Color(1f, 0.86f, 0.72f, 0.75f);
            knob.raycastTarget = true;

            OnScreenStick stick = handle.gameObject.AddComponent<OnScreenStick>();
            var so = new SerializedObject(stick);
            so.FindProperty("m_ControlPath").stringValue = "<Gamepad>/leftStick";
            so.FindProperty("m_MovementRange").floatValue = (kStickAreaSize - kStickHandleSize) * 0.5f;
            so.FindProperty("m_Behaviour").enumValueIndex = (int)OnScreenStick.Behaviour.ExactPositionWithDynamicOrigin;
            so.FindProperty("m_DynamicOriginRange").floatValue = kStickAreaSize * 0.5f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildButtons(Transform parent)
        {
            // Flap is the most-used button, so it gets the largest target and the spot the
            // thumb rests on naturally (lowest and most outboard).
            AddButton(parent, "Btn_Flap", "FLAP", "<Gamepad>/buttonSouth",
                new Vector2(-250f, 205f), 190f, new Color(0.95f, 0.55f, 0.18f));

            AddButton(parent, "Btn_Fire", "FIRE", "<Gamepad>/rightTrigger",
                new Vector2(-470f, 205f), 155f, new Color(0.85f, 0.26f, 0.2f));

            AddButton(parent, "Btn_Grab", "GRAB", "<Gamepad>/buttonEast",
                new Vector2(-250f, 415f), 155f, new Color(0.2f, 0.62f, 0.6f));

            AddButton(parent, "Btn_Roar", "ROAR", "<Gamepad>/buttonNorth",
                new Vector2(-470f, 415f), 155f, new Color(0.5f, 0.35f, 0.68f));
        }

        private static void AddButton(Transform parent, string name, string label, string controlPath,
            Vector2 anchoredPosition, float size, Color colour)
        {
            RectTransform rect = CreateRect(name, parent, new Vector2(1f, 0f),
                anchoredPosition, new Vector2(size, size));

            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = BuiltinSprite("UI/Skin/Knob.psd");
            image.color = new Color(colour.r, colour.g, colour.b, 0.55f);
            image.raycastTarget = true;

            OnScreenButton button = rect.gameObject.AddComponent<OnScreenButton>();
            var so = new SerializedObject(button);
            so.FindProperty("m_ControlPath").stringValue = controlPath;
            so.ApplyModifiedPropertiesWithoutUndo();

            RectTransform textRect = CreateRect("Label", rect, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(size, size * 0.4f));

            var text = textRect.gameObject.AddComponent<TextMeshProUGUI>();
            text.text = label;
            text.alignment = TextAlignmentOptions.Center;
            text.fontSize = size * 0.22f;
            text.color = new Color(1f, 1f, 1f, 0.92f);
            text.raycastTarget = false;
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 anchor,
            Vector2 anchoredPosition, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return rect;
        }

        private static Sprite BuiltinSprite(string path)
        {
            return AssetDatabase.GetBuiltinExtraResource<Sprite>(path);
        }

        /// <summary>
        /// On-screen controls are driven by pointer events, which need an EventSystem using
        /// the Input System module — the legacy StandaloneInputModule silently does nothing
        /// in a project configured for the new input backend.
        /// </summary>
        private static void EnsureEventSystem()
        {
            EventSystem existing = Object.FindFirstObjectByType<EventSystem>();
            if (existing != null)
            {
                return;
            }

            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.name = "EventSystem";
        }
    }
}
