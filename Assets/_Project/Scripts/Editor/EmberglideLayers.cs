using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Ensures the project layers GDD 11.1 requires. The dragon needs its own layer so
    /// ground probes and camera collision casts do not hit the dragon's own collider —
    /// without it, the dragon reads as permanently grounded.
    /// </summary>
    public static class EmberglideLayers
    {
        public const string DragonLayerName = "Dragon";
        public const string ThermalLayerName = "Thermal";

        [MenuItem("Emberglide/Phase 1/Ensure Layers", priority = 5)]
        public static void EnsureAll()
        {
            EnsureLayer(DragonLayerName);
            EnsureLayer(ThermalLayerName);
        }

        public static int DragonLayer => LayerMask.NameToLayer(DragonLayerName);
        public static int ThermalLayer => LayerMask.NameToLayer(ThermalLayerName);

        /// <summary>Everything the world is made of — used for ground probes and camera collision.</summary>
        public static LayerMask WorldMask
        {
            get
            {
                int mask = ~0;
                if (DragonLayer >= 0)
                {
                    mask &= ~(1 << DragonLayer);
                }

                if (ThermalLayer >= 0)
                {
                    mask &= ~(1 << ThermalLayer);
                }

                return mask;
            }
        }

        public static void EnsureLayer(string layerName)
        {
            if (LayerMask.NameToLayer(layerName) >= 0)
            {
                return;
            }

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogError("Emberglide: could not open TagManager.asset to add layers.");
                return;
            }

            var tagManager = new SerializedObject(assets[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");

            // 0-7 are Unity's built-ins and must not be touched.
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(slot.stringValue))
                {
                    slot.stringValue = layerName;
                    tagManager.ApplyModifiedPropertiesWithoutUndo();
                    AssetDatabase.SaveAssets();
                    Debug.Log($"Emberglide: added layer '{layerName}' in slot {i}.");
                    return;
                }
            }

            Debug.LogError($"Emberglide: no free user layer available for '{layerName}'.");
        }
    }
}
