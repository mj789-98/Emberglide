using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Moves the playable rig — dragon, camera, touch UI, lift volumes — out of the grey-box
    /// scene and into the dressed forest scene duplicated from the Polytope demo.
    ///
    /// Done as a menu command rather than an eval because moving objects between scenes takes
    /// longer than the CLI's 5 s main-thread window, and a half-completed migration would
    /// leave the rig split across two scenes.
    /// </summary>
    public static class SceneMigrator
    {
        private const string kSourceScene = "Assets/_Project/Scenes/Greybox_Island.unity";
        private const string kTargetScene = "Assets/_Project/Scenes/Island_Forest.unity";

        // Everything that makes the game playable. Deliberately excludes the grey-box terrain
        // and the 4 km sea plane, which the forest scene replaces at its own scale.
        private static readonly string[] kMigrate =
        {
            "Dragon", "Main Camera", "TouchControls", "EventSystem", "Thermals"
        };

        // The demo ships a first-person player and its own camera; both fight the dragon rig.
        private static readonly string[] kRemoveFromTarget =
        {
            "Player", "Main Camera"
        };

        [MenuItem("Emberglide/Phase 2/Migrate Rig Into Forest Scene", priority = 70)]
        public static void Migrate()
        {
            if (!EditorUtility.DisplayDialog(
                    "Migrate playable rig",
                    $"Move the dragon, camera, touch controls and lift volumes from\n\n{kSourceScene}\n\ninto\n\n{kTargetScene}\n\nThe target scene's demo Player will be removed. Continue?",
                    "Migrate", "Cancel"))
            {
                return;
            }

            MigrateWithoutPrompt();
        }

        /// <summary>The same migration without the modal, so the Unity CLI can drive it.</summary>
        public static void MigrateWithoutPrompt()
        {
            Scene target = EditorSceneManager.OpenScene(kTargetScene, OpenSceneMode.Single);
            if (!target.IsValid())
            {
                Debug.LogError($"Could not open {kTargetScene}.");
                return;
            }

            // Clear the demo's own player rig first, so the dragon's camera is unambiguous.
            int removed = 0;
            foreach (string name in kRemoveFromTarget)
            {
                foreach (GameObject go in FindRoots(target, name))
                {
                    Object.DestroyImmediate(go);
                    removed++;
                }
            }

            Scene source = EditorSceneManager.OpenScene(kSourceScene, OpenSceneMode.Additive);
            if (!source.IsValid())
            {
                Debug.LogError($"Could not open {kSourceScene} additively.");
                return;
            }

            int moved = 0;
            var toMove = new List<GameObject>();

            foreach (string name in kMigrate)
            {
                toMove.AddRange(FindRoots(source, name));
            }

            foreach (GameObject go in toMove)
            {
                SceneManager.MoveGameObjectToScene(go, target);
                moved++;
            }

            EditorSceneManager.CloseScene(source, true);

            EditorSceneManager.MarkSceneDirty(target);
            EditorSceneManager.SaveScene(target);

            Debug.Log($"Emberglide: migrated {moved} root objects into the forest scene, " +
                      $"removed {removed} demo player objects. Check the dragon's spawn height.");
        }

        private static List<GameObject> FindRoots(Scene scene, string name)
        {
            var found = new List<GameObject>();

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name)
                {
                    found.Add(root);
                }
            }

            return found;
        }
    }
}
