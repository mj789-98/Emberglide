using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Consolidates the Kenney Nature Kit (CC0) onto a single shared material set.
    ///
    /// As imported, the kit produces 688 embedded material instances across just 23 unique
    /// names — "grass" alone exists 129 times. Unity cannot batch or instance across distinct
    /// material objects, so the island would cost hundreds of draw calls against the §4 budget
    /// of 120. Remapping every model onto 23 shared, instancing-enabled materials is the
    /// difference between this kit being usable on a phone and not.
    ///
    /// The models carry no textures — colour lives in the material — which is ideal for mobile:
    /// no texture memory, and one material per colour batches the whole island.
    /// </summary>
    public static class KenneyKitImporter
    {
        private const string kKitRoot = "Assets/_Project/Art/Environment/KenneyNatureKit";
        private const string kModelFolder = kKitRoot + "/Models";
        private const string kMaterialFolder = kKitRoot + "/Materials";

        [MenuItem("Emberglide/Phase 2/Consolidate Kenney Kit Materials", priority = 50)]
        public static void Consolidate()
        {
            DragonStageDataFactory.EnsureFolder(kMaterialFolder);

            string[] modelGuids = AssetDatabase.FindAssets("t:GameObject", new[] { kModelFolder });
            if (modelGuids.Length == 0)
            {
                Debug.LogError($"No models found under {kModelFolder}.");
                return;
            }

            Dictionary<string, Material> shared = CollectSharedMaterials(modelGuids);
            int remapped = RemapModels(modelGuids, shared);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"Emberglide: consolidated {modelGuids.Length} Kenney models onto " +
                      $"{shared.Count} shared materials ({remapped} remaps applied).");
        }

        /// <summary>
        /// Builds one project material per unique embedded material name, copying the colour
        /// the kit author chose so the models still look as intended.
        /// </summary>
        private static Dictionary<string, Material> CollectSharedMaterials(string[] modelGuids)
        {
            var shared = new Dictionary<string, Material>();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            foreach (string guid in modelGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);

                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is not Material source || shared.ContainsKey(source.name))
                    {
                        continue;
                    }

                    shared[source.name] = CreateSharedMaterial(source, shader);
                }
            }

            return shared;
        }

        private static Material CreateSharedMaterial(Material source, Shader shader)
        {
            string path = $"{kMaterialFolder}/{source.name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                return existing;
            }

            Color colour = ReadColour(source);

            var material = new Material(shader)
            {
                name = source.name,
                // Without this the whole point of sharing materials is lost.
                enableInstancing = true
            };

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", colour);
            }

            material.color = colour;

            // Stylised, matte look — and cheap. Specular highlights on 114-triangle foliage
            // buy nothing and cost fill rate.
            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0.05f);
            }

            if (material.HasProperty("_SpecularHighlights"))
            {
                material.SetFloat("_SpecularHighlights", 0f);
            }

            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Color ReadColour(Material source)
        {
            if (source.HasProperty("_BaseColor"))
            {
                return source.GetColor("_BaseColor");
            }

            if (source.HasProperty("_Color"))
            {
                return source.GetColor("_Color");
            }

            return Color.grey;
        }

        private static int RemapModels(string[] modelGuids, Dictionary<string, Material> shared)
        {
            int remapped = 0;

            try
            {
                AssetDatabase.StartAssetEditing();

                for (int i = 0; i < modelGuids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
                    if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                    {
                        continue;
                    }

                    EditorUtility.DisplayProgressBar("Consolidating Kenney kit", path,
                        i / (float)modelGuids.Length);

                    bool changed = false;

                    foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                    {
                        if (asset is not Material embedded ||
                            !shared.TryGetValue(embedded.name, out Material target))
                        {
                            continue;
                        }

                        importer.AddRemap(
                            new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name),
                            target);

                        changed = true;
                        remapped++;
                    }

                    // Mobile hygiene: these are static props with no rig and no animation.
                    importer.importCameras = false;
                    importer.importLights = false;
                    importer.importAnimation = false;
                    importer.animationType = ModelImporterAnimationType.None;
                    importer.meshCompression = ModelImporterMeshCompression.Medium;
                    importer.optimizeMeshVertices = true;
                    importer.optimizeMeshPolygons = true;
                    importer.materialLocation = ModelImporterMaterialLocation.External;

                    if (changed)
                    {
                        importer.SaveAndReimport();
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                AssetDatabase.StopAssetEditing();
            }

            return remapped;
        }
    }
}
