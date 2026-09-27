using Emberglide.Dragon;
using Emberglide.UI;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Builds the Cinemachine camera rig and removes the hand-rolled one.
    ///
    /// GDD decision 20 chose a hand-rolled spring arm over Cinemachine. That is reversed: the
    /// orbit maths was the part that kept going wrong, and Cinemachine's is solved. What stays
    /// ours is only what the GDD asks for and Cinemachine has no opinion about -- auto-recentre
    /// and speed-driven FOV, both in DragonCameraLook.
    /// </summary>
    public static class DragonCameraBuilder
    {
        private const string kRigName = "DragonCamera";

        [MenuItem("Emberglide/Phase 1/Build Cinemachine Camera", priority = 35)]
        public static void Build()
        {
            var dragon = Object.FindFirstObjectByType<DragonController>();
            if (dragon == null)
            {
                Debug.LogError("No DragonController in the open scene. Open Island_2km.");
                return;
            }

            Camera main = Camera.main;
            if (main == null)
            {
                Debug.LogError("No camera tagged MainCamera in the open scene.");
                return;
            }

            Undo.RegisterFullObjectHierarchyUndo(main.gameObject, "Build Cinemachine camera");

            // The brain is what lets a Cinemachine camera drive the real one.
            if (main.GetComponent<CinemachineBrain>() == null)
            {
                Undo.AddComponent<CinemachineBrain>(main.gameObject);
            }

            // The hand-rolled camera and the brain would both write the same transform.
            int removed = 0;
            foreach (MonoBehaviour mb in main.GetComponents<MonoBehaviour>())
            {
                if (mb != null && mb.GetType().Name == "DragonSpringArmCamera")
                {
                    Undo.DestroyObjectImmediate(mb);
                    removed++;
                }
            }

            GameObject rigObject = GameObject.Find(kRigName);
            if (rigObject == null)
            {
                rigObject = new GameObject(kRigName);
                Undo.RegisterCreatedObjectUndo(rigObject, "Dragon camera rig");
            }

            var cam = Ensure<CinemachineCamera>(rigObject);
            var orbit = Ensure<CinemachineOrbitalFollow>(rigObject);
            var composer = Ensure<CinemachineRotationComposer>(rigObject);
            var deoccluder = Ensure<CinemachineDeoccluder>(rigObject);
            var look = Ensure<DragonCameraLook>(rigObject);

            cam.Follow = dragon.transform;
            cam.LookAt = dragon.transform;

            float boom = dragon.Stage != null ? dragon.Stage.CameraBoomLength : 6f;

            // Sphere, not ThreeRing. ThreeRing interpolates its radius between the top and
            // bottom rings, so sweeping the orbit changes the distance -- which is the exact
            // complaint the hand-rolled camera drew. A sphere holds Radius constant.
            orbit.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.Sphere;
            orbit.Radius = boom;
            // Aim above the dragon, not at it. Third-person flight cameras (Panzer Dragoon,
            // Century, the HTTYD games) all sit the mount in the lower part of the frame so
            // the horizon and the ground ahead stay visible; raising the orbit centre is what
            // produces that, and it scales with the boom so every growth stage matches.
            orbit.TargetOffset = new Vector3(0f, boom * 0.22f, 0f);

            // WITHOUT this the camera never turns with the dragon. TrackerSettings defaults to
            // BindingMode.WorldSpace, which pins the orbit frame to world axes: the camera
            // tracks the dragon's POSITION but keeps whatever compass bearing it started on, so
            // turning the dragon just slides it sideways across the frame.
            //
            // LockToTargetWithWorldUp binds the orbit to the target's local frame "with the
            // tilt and roll zeroed out", which is the precise behaviour this needs. Yaw is
            // followed, so the camera swings round behind as the dragon turns. Tilt and roll are
            // discarded, so neither a hard bank in flight nor the body lying down onto a slope
            // cants the horizon -- the fault that sank the hand-rolled camera.
            //
            // Not LockToTarget or LockToTargetNoRoll: both keep some of the dragon's pitch, and
            // this dragon pitches hard in a dive.
            TrackerSettings tracker = orbit.TrackerSettings;
            tracker.BindingMode = BindingMode.LockToTargetWithWorldUp;
            orbit.TrackerSettings = tracker;

            orbit.HorizontalAxis.Value = 0f;
            orbit.HorizontalAxis.Center = 0f;
            orbit.HorizontalAxis.Range = new Vector2(-180f, 180f);
            orbit.HorizontalAxis.Wrap = true;

            // Elevation. 12 degrees, not the 18 this started at. The genre sits the camera
            // BEHIND the mount and only slightly above it -- at 18 degrees you are looking down
            // onto the dragon's back, which buries the horizon and hides the line of flight.
            // Twelve keeps the wings readable while leaving the sky ahead in shot.
            orbit.VerticalAxis.Value = 12f;
            orbit.VerticalAxis.Center = 12f;
            orbit.VerticalAxis.Range = new Vector2(-40f, 70f);
            orbit.VerticalAxis.Wrap = false;

            // Recentring lives in DragonCameraLook, which writes these axes directly. Leaving
            // Cinemachine's own recentring on would mean two writers for one field.
            orbit.HorizontalAxis.Recentering.Enabled = false;
            orbit.VerticalAxis.Recentering.Enabled = false;

            // Keep the dragon off the exact centre so there is more sky than ground in frame.
            ScreenComposerSettings composition = composer.Composition;
            composition.ScreenPosition = new Vector2(0f, -0.1f);
            composer.Composition = composition;

            // Never let the boom see through the island, but do not collide with the dragon
            // itself or with the scenery layers -- clipping the camera on every tree is worse
            // than clipping through one.
            deoccluder.CollideAgainst = BuildOcclusionMask();
            deoccluder.AvoidObstacles.Enabled = true;

            // PreserveCameraDistance, not the default PullCameraForward. Pulling forward is
            // what made the old camera lunge in and out as the orbit swept past the hillside;
            // measured here it still dropped the boom from 6.42m to 3.41m at one bearing.
            // Preserving distance moves the camera around the obstruction instead of towards
            // the dragon, which is what keeps an orbit feeling like an orbit.
            deoccluder.AvoidObstacles.Strategy =
                CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PreserveCameraDistance;

            var lookArea = Object.FindFirstObjectByType<FreeLookArea>();
            var so = new SerializedObject(look);
            so.FindProperty("_dragon").objectReferenceValue = dragon;
            so.FindProperty("_lookInputSource").objectReferenceValue = lookArea;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(rigObject);
            EditorUtility.SetDirty(main.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(dragon.gameObject.scene);

            Debug.Log($"Emberglide: Cinemachine rig built. Radius {boom}m, sphere orbit, "
                      + $"removed {removed} hand-rolled camera component(s). "
                      + $"Look input: {(lookArea != null ? lookArea.name : "NONE FOUND - free look will not respond")}.");
        }

        /// <summary>Everything solid, minus the dragon and the scenery the camera may clip.</summary>
        private static LayerMask BuildOcclusionMask()
        {
            int mask = ~0;

            foreach (string layer in new[] { "Dragon", "Thermal", "Scenery", "SceneryDetail", "Ignore Raycast", "Water", "UI" })
            {
                int index = LayerMask.NameToLayer(layer);

                if (index >= 0)
                {
                    mask &= ~(1 << index);
                }
            }

            return mask;
        }

        private static T Ensure<T>(GameObject go) where T : Component
        {
            T existing = go.GetComponent<T>();
            return existing != null ? existing : Undo.AddComponent<T>(go);
        }
    }
}
