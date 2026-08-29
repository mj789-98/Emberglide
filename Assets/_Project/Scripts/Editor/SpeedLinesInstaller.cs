using System.IO;
using Emberglide.Dragon;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Attaches <see cref="DragonSpeedLines"/> to the scene's rendering camera and then PROVES it
    /// landed by reading the saved scene file back off disk.
    ///
    /// The read-back is the whole point. A previous attempt added the component, printed its
    /// serialised values, and reported success -- and the component was not in the .unity file
    /// afterwards, so play mode loaded a scene without it and nothing ever appeared. An in-memory
    /// object that looks right proves nothing; only the bytes on disk do.
    ///
    /// It targets the camera that actually RENDERS. Lake_Playtest also has a "DragonCamera" object
    /// which holds the rig scripts and no Camera component at all, so "the dragon's camera" is the
    /// wrong thing to search for by name.
    /// </summary>
    public static class SpeedLinesInstaller
    {
        private const string kMenu = "Emberglide/Dragon/Install Speed Lines";

        [MenuItem(kMenu)]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[SpeedLines] Stop play mode first -- changes made during play are discarded on exit.");
                return;
            }

            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.GetActiveScene();
            Camera cam = FindRenderingCamera();

            if (cam == null)
            {
                Debug.LogError($"[SpeedLines] No enabled Camera found in '{scene.name}'.");
                return;
            }

            var lines = cam.GetComponent<DragonSpeedLines>();

            if (lines == null)
            {
                lines = Undo.AddComponent<DragonSpeedLines>(cam.gameObject);
                Debug.Log($"[SpeedLines] Added to '{cam.name}'.", cam);
            }
            else
            {
                Debug.Log($"[SpeedLines] Already on '{cam.name}'; re-saving.", cam);
            }

            EditorUtility.SetDirty(lines);
            EditorUtility.SetDirty(cam.gameObject);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Verify(scene.path, cam.name);
        }

        /// <summary>
        /// The enabled camera with the highest depth -- the one whose output the player sees.
        /// A disabled camera left over from an imported demo scene is not it.
        /// </summary>
        private static Camera FindRenderingCamera()
        {
            Camera best = null;

            foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if (!cam.enabled || !cam.gameObject.activeInHierarchy || cam.targetTexture != null)
                {
                    continue;
                }

                if (best == null || cam.depth > best.depth ||
                    (Mathf.Approximately(cam.depth, best.depth) && cam.CompareTag("MainCamera")))
                {
                    best = cam;
                }
            }

            return best;
        }

        /// <summary>Reads the saved scene text and counts the component's script GUID in it.</summary>
        private static void Verify(string scenePath, string cameraName)
        {
            MonoScript script = AssetDatabase.FindAssets("t:MonoScript DragonSpeedLines").Length == 0
                ? null
                : AssetDatabase.LoadAssetAtPath<MonoScript>(
                    AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:MonoScript DragonSpeedLines")[0]));

            if (script == null)
            {
                Debug.LogError("[SpeedLines] Could not resolve the DragonSpeedLines script asset; cannot verify.");
                return;
            }

            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
            string full = Path.GetFullPath(scenePath);

            if (!File.Exists(full))
            {
                Debug.LogError($"[SpeedLines] Scene file not found on disk: {full}");
                return;
            }

            int hits = 0;

            foreach (string line in File.ReadLines(full))
            {
                if (line.Contains(guid))
                {
                    hits++;
                }
            }

            if (hits == 0)
            {
                Debug.LogError($"[SpeedLines] SAVE DID NOT PERSIST. guid {guid} appears 0 times in "
                               + $"{scenePath}. The component is not in the file, so play mode will "
                               + "load the scene without it.");
            }
            else
            {
                Debug.Log($"[SpeedLines] Verified on disk: guid {guid} appears {hits}x in {scenePath}, "
                          + $"attached to '{cameraName}'. Enter play mode and look for "
                          + "'[SpeedLines] Awake' in the console.");
            }
        }
    }
}
