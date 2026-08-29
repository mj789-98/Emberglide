using Emberglide.Dragon;
using Emberglide.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Adds readiness gauges to the FIRE and ROAR touch buttons (GDD 5.2, 5.4, 14).
    ///
    /// Attaches to the buttons the touch layout already built rather than rebuilding them, so
    /// the thumb positions judged on device in Phase 1 are untouched.
    ///
    /// FLAP KEEPS ITS SIDE BAR. Flap is held for seconds at a time and wants a continuous
    /// precise read; fire and roar are glance-and-go. Same reason grab gets nothing here — it
    /// is a contextual state, not a meter, and a ring around it would imply a resource that
    /// does not exist.
    /// </summary>
    public static class VerbButtonIndicatorBuilder
    {
        private const string kGaugeName = "Gauge";

        [MenuItem("Emberglide/Phase 3/Build Verb Button Gauges", priority = 85)]
        public static void Build()
        {
            var dragon = Object.FindFirstObjectByType<DragonController>();

            if (dragon == null)
            {
                Debug.LogError("[VerbGauges] No DragonController in the open scene.");
                return;
            }

            // A ring rather than a filled disc: the gauge has to sit around the button's label
            // without competing with it.
            Sprite ring = PlaceholderArt.RingSprite("Placeholder_ButtonRing", 0.74f, 0.96f);

            if (ring == null)
            {
                Debug.LogError("[VerbGauges] Ring sprite could not be created.");
                return;
            }

            int built = 0;
            built += TryBuild(dragon, "Btn_Fire", VerbMeter.Fire, ring) ? 1 : 0;
            built += TryBuild(dragon, "Btn_Roar", VerbMeter.Roar, ring) ? 1 : 0;

            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(dragon.gameObject.scene);

            Debug.Log($"[VerbGauges] Built {built} of 2. Arc spans ~198 degrees from the left "
                      + "over the top, leaving the bottom-right clear for the thumb. Fire shows "
                      + $"a tick at the {Dragon.Verbs.DragonBreath.RefireRatio:P0} relight point "
                      + "while locked out; roar fills back over its cooldown.");
        }

        private static bool TryBuild(DragonController dragon, string buttonName, VerbMeter verb, Sprite ring)
        {
            GameObject button = GameObject.Find(buttonName);

            if (button == null)
            {
                Debug.LogWarning($"[VerbGauges] '{buttonName}' not found. Run "
                                 + "Emberglide/Phase 1/Rebuild Touch Controls first.");
                return false;
            }

            Undo.RegisterFullObjectHierarchyUndo(button, "Build verb gauge");

            Transform stale = button.transform.Find(kGaugeName);

            if (stale != null)
            {
                Undo.DestroyObjectImmediate(stale.gameObject);
            }

            RectTransform gauge = MakeRect(kGaugeName, button.transform);

            // Behind the label, in front of the button face. The label is what the thumb aims
            // at; the gauge must never make it harder to read.
            gauge.SetSiblingIndex(0);

            var group = gauge.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;   // the gauge must never eat a press meant for the button

            Image track = MakeArc("Track", gauge, ring, new Color(0f, 0f, 0f, 0.35f));
            Image fill = MakeArc("Fill", gauge, ring, Color.white);

            RectTransform tick = null;

            if (verb == VerbMeter.Fire)
            {
                // Centre-anchored, not stretched: the indicator places this by trigonometry
                // around the button's centre, which needs anchoredPosition to mean an offset
                // from the middle rather than an inset from four edges.
                tick = MakeRect("Tick", gauge);
                tick.anchorMin = new Vector2(0.5f, 0.5f);
                tick.anchorMax = new Vector2(0.5f, 0.5f);
                tick.pivot = new Vector2(0.5f, 0.5f);
                tick.sizeDelta = new Vector2(4f, 14f);
                var tickImage = tick.gameObject.AddComponent<Image>();
                tickImage.color = new Color(1f, 1f, 1f, 0.85f);
                tickImage.raycastTarget = false;
            }

            var indicator = button.GetComponent<VerbButtonIndicator>()
                            ?? Undo.AddComponent<VerbButtonIndicator>(button);

            var so = new SerializedObject(indicator);
            so.FindProperty("_dragon").objectReferenceValue = dragon;
            so.FindProperty("_verb").enumValueIndex = (int)verb;
            so.FindProperty("_track").objectReferenceValue = track;
            so.FindProperty("_fill").objectReferenceValue = fill;
            so.FindProperty("_thresholdTick").objectReferenceValue = tick;
            so.FindProperty("_buttonImage").objectReferenceValue = button.GetComponent<Image>();
            so.FindProperty("_group").objectReferenceValue = group;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(indicator);
            return true;
        }

        /// <summary>
        /// One arc of the gauge. Radial360 from the LEFT origin sweeping clockwise starts at
        /// 9 o'clock and runs over the top, which is the half of the button a right thumb
        /// never covers in landscape.
        /// </summary>
        private static Image MakeArc(string name, Transform parent, Sprite ring, Color colour)
        {
            RectTransform rect = MakeRect(name, parent);

            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = ring;
            image.color = colour;
            image.raycastTarget = false;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Left;
            image.fillClockwise = true;
            image.fillAmount = 0f;

            return image;
        }

        /// <summary>A rect stretched to its parent, so the gauge tracks the button's size.</summary>
        private static RectTransform MakeRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "Verb gauge part");

            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;

            return rect;
        }
    }
}
