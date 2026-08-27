using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Emberglide.Dragon;
using Emberglide.Dragon.Verbs;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Puts the sourced dragon model onto the rig and builds the Animator that drives it.
    ///
    /// The pack (Malbers Little Dragons) ships its prefabs with a complete creature controller
    /// attached -- Animal, MalbersInput, StepsManager and friends. That is a second flight model
    /// competing for the same Rigidbody, so every one of those components is stripped here and
    /// DragonAnimation drives the Animator instead. What is kept is exactly the part we lacked:
    /// the mesh, the rig, and the clips.
    /// </summary>
    public static class DragonModelBuilder
    {
        private const string kAnimatorFolder = "Assets/_Project/Art/Dragon";
        private const string kAnimatorPath = kAnimatorFolder + "/DragonAnimator.controller";

        private const string kSourcePrefab =
            "Assets/Malbers Animations/Dragons/1 - Little Tiger Dragon/Little Dragon Tiger (Legacy)/Prefabs/PolyArt/TigerDrago PolyArt.prefab";

        private const string kAirClips =
            "Assets/Malbers Animations/Dragons/Common/Animations/TD_Air In Place.FBX";

        private const string kPackRoot = "Assets/Malbers Animations/Dragons";

        /// <summary>
        /// The pack's own controller. Matched by type NAME rather than by type, so this file
        /// compiles whether or not the pack is present in the project.
        /// </summary>
        private static readonly HashSet<string> kStrip = new HashSet<string>
        {
            "Animal", "MAnimal", "MalbersInput", "MInput", "MaterialChanger", "LookAt",
            "BlinkEyes", "EffectManager", "AnimatorEventSounds", "StepsManager",
            "UnityEventRaiser", "Rigidbody", "AudioSource", "AnimalAIControl",
            "Stats", "ModeManager"
        };

        // Animator state -> clip, all from the pack's In Place set so nothing carries root motion.
        private static readonly string[][] kFlight =
        {
            new[] { DragonAnimation.StateGlide, "Fly Glide" },
            new[] { DragonAnimation.StateFlap, "Fly Forward" },
            new[] { DragonAnimation.StateDive, "Fly Down Forward" },
            new[] { DragonAnimation.StateSoar, "Fly UP Forward" },
            new[] { DragonAnimation.StateStunned, "Fly Hit and Fall" },
        };

        // Animator state -> clip -> the FBX that holds it.
        private static readonly string[][] kGround =
        {
            new[] { DragonAnimation.StatePerched, "Idle", "TD_Idles" },
            new[] { DragonAnimation.StateGroundIdle, "Idle", "TD_Idles" },
            new[] { DragonAnimation.StateGroundTurn, "Turn Left", "TD_Turn" },
            new[] { DragonAnimation.StateGroundWalk, "Walk", "TD_Walk" },
            new[] { DragonAnimation.StateGroundRun, "Run", "TD_Run" },
        };

        [MenuItem("Emberglide/Phase 3/Attach Dragon Model", priority = 80)]
        public static void Attach()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(kSourcePrefab);
            if (source == null)
            {
                Debug.LogError("Dragon source prefab not found at " + kSourcePrefab);
                return;
            }

            var controller = Object.FindFirstObjectByType<DragonController>();
            if (controller == null)
            {
                Debug.LogError("No DragonController in the open scene. Open Island_2km and run this again.");
                return;
            }

            AnimatorController animator = BuildAnimator();
            if (animator == null)
            {
                return;
            }

            Undo.RegisterFullObjectHierarchyUndo(controller.gameObject, "Attach dragon model");

            // The greybox goes, but the Model transform it hung under stays: ApplyStage writes
            // stage scale onto it, so it has to keep its identity and its assignment.
            Transform modelRoot = controller.transform.Find("Model");
            if (modelRoot == null)
            {
                var holder = new GameObject("Model");
                Undo.RegisterCreatedObjectUndo(holder, "Model root");
                holder.transform.SetParent(controller.transform, false);
                modelRoot = holder.transform;
            }

            for (int i = modelRoot.childCount - 1; i >= 0; i--)
            {
                Undo.DestroyObjectImmediate(modelRoot.GetChild(i).gameObject);
            }

            var rig = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            rig.name = "DragonRig";
            rig.transform.SetParent(modelRoot, false);
            rig.transform.localPosition = Vector3.zero;
            rig.transform.localRotation = Quaternion.identity;
            rig.transform.localScale = Vector3.one;

            int stripped = StripSourceController(rig);
            int colliders = StripRigColliders(rig);
            SetLayerRecursive(rig, controller.gameObject.layer);

            // Sizing lives HERE, on the rig, not on Model. ApplyStage overwrites Model's scale
            // outright with the stage scale, so a base scale up there would be lost the first
            // time a stage was applied. Nesting keeps both: the rig holds "what 1x means", and
            // Model holds "which stage".
            float measured = MeasureLength(rig);
            float target = 2f; // GDD 6.1: Hatchling is 2m nose to tail, and Hatchling scale is 1.
            float baseScale = measured > 0.01f ? target / measured : 1f;
            rig.transform.localScale = Vector3.one * baseScale;

            var anim = rig.GetComponent<Animator>();
            if (anim == null)
            {
                anim = rig.AddComponent<Animator>();
            }

            anim.runtimeAnimatorController = animator;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            // The pack's clips carry AnimationEvents aimed at components stripped above. Unity
            // resolves those against the Animator's OWN GameObject, so the receiver has to live
            // here on the rig rather than up on the Dragon root with the rest of our scripts.
            if (rig.GetComponent<DragonAnimationEvents>() == null)
            {
                rig.AddComponent<DragonAnimationEvents>();
            }

            CreateTalonAnchor(rig);

            var driver = controller.GetComponent<DragonAnimation>();
            if (driver == null)
            {
                driver = Undo.AddComponent<DragonAnimation>(controller.gameObject);
            }

            var driverSo = new SerializedObject(driver);
            driverSo.FindProperty("_controller").objectReferenceValue = controller;
            driverSo.FindProperty("_animator").objectReferenceValue = anim;
            driverSo.ApplyModifiedPropertiesWithoutUndo();

            var controllerSo = new SerializedObject(controller);
            controllerSo.FindProperty("_modelRoot").objectReferenceValue = modelRoot;
            controllerSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(controller.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(controller.gameObject.scene);

            Debug.Log("Emberglide: dragon model attached. Measured " + measured.ToString("F2") + "m, scaled "
                      + baseScale.ToString("F2") + "x to the " + target + "m Hatchling of GDD 6.1. Stripped "
                      + stripped + " component(s) of the pack's own controller and " + colliders
                      + " collider(s). Talon anchors: "
                      + string.Join(", ", FindAnchors(rig)));
        }

        /// <summary>
        /// Creates the point cargo hangs from (GDD 5.3), which GDD 12.3 recorded as blocked
        /// until a rig with a talon bone existed. It does now: L Foot, R Foot, L/R Hand and
        /// Finger0 all came with the pack.
        ///
        /// Placed at the MIDPOINT of the two feet rather than on one of them, and dropped a
        /// little below. A raptor carries under its body between both talons; parenting to a
        /// single foot would swing the load with that leg's walk cycle, which looks wrong the
        /// moment the dragon lands while holding something.
        ///
        /// Parented to the pelvis, not to a foot, for the same reason -- the load should follow
        /// the body, not the stride.
        /// </summary>
        private static void CreateTalonAnchor(GameObject rig)
        {
            Transform left = FindBone(rig, "L Foot");
            Transform right = FindBone(rig, "R Foot");
            Transform parent = FindBone(rig, "Pelvis") ?? rig.transform;

            Transform existing = FindBone(rig, DragonCarry.kAnchorName);

            if (existing != null)
            {
                Object.DestroyImmediate(existing.gameObject);
            }

            var anchorObject = new GameObject(DragonCarry.kAnchorName);
            anchorObject.transform.SetParent(parent, false);

            if (left != null && right != null)
            {
                Vector3 between = (left.position + right.position) * 0.5f;
                anchorObject.transform.position = between - (rig.transform.up * 0.15f);
            }
            else
            {
                anchorObject.transform.localPosition = Vector3.zero;
            }

            anchorObject.transform.localRotation = Quaternion.identity;
        }

        private static Transform FindBone(GameObject rig, string name)
        {
            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>Removes the pack's competing controller from the rig.</summary>
        private static int StripSourceController(GameObject rig)
        {
            int removed = 0;

            // Two passes, and the order is not cosmetic. Malbers' Animal declares
            // [RequireComponent(typeof(Rigidbody))], so removing the Rigidbody while Animal is
            // still attached is refused outright -- Unity logs "Can't remove Rigidbody because
            // Animal (Script) depends on it" and leaves it behind. Scripts first, then the
            // engine components nothing is holding on to any more.
            foreach (Component c in rig.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform || c is Rigidbody || c is AudioSource)
                {
                    continue;
                }

                // Namespace, not just the name list. The first pass at this stripped the eleven
                // components it knew by name and left fourteen behind on child bones -- Pivots,
                // StepTrigger, AttackTrigger, FireBreath -- all of which are inert without the
                // Animal brain that drives them. Matching the namespace catches the whole
                // family, including any the pack adds later.
                System.Type type = c.GetType();
                bool fromPack = type.Namespace != null && type.Namespace.Contains("Malbers");

                if (fromPack || kStrip.Contains(type.Name))
                {
                    Object.DestroyImmediate(c, true);
                    removed++;
                }
            }

            foreach (Component c in rig.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c is Transform)
                {
                    continue;
                }

                if (c is Rigidbody || c is AudioSource)
                {
                    Object.DestroyImmediate(c, true);
                    removed++;
                }
            }

            return removed;
        }

        /// <summary>
        /// Removes every collider inside the rig, and it is not optional.
        ///
        /// The pack ships solid CapsuleColliders on Spine, Spine1 and Head, on its own "Animal"
        /// layer. DragonMotor's ground probe casts against EmberglideLayers.WorldMask, which
        /// excludes Dragon and Thermal and nothing else -- so those colliders are in the mask,
        /// and the dragon's own ribcage answers its own "am I on the ground?" cast. That is
        /// precisely the failure GDD 11.1 records as the reason the Dragon layer exists:
        /// "without it, the dragon reads as permanently grounded".
        ///
        /// The CapsuleCollider on the Dragon root is the collision shape. Nothing inside the
        /// rig should have one. The trigger colliders (bite, paws, tail, footsteps) go too --
        /// they are inert without the pack's Animal, and their GameObjects survive as anchors.
        /// </summary>
        private static int StripRigColliders(GameObject rig)
        {
            int removed = 0;

            foreach (Collider c in rig.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c, true);
                removed++;
            }

            return removed;
        }

        /// <summary>
        /// Puts the whole rig on the dragon's layer. Belt and braces against the above: even if
        /// a collider is added back by hand later, WorldMask will not see it.
        /// </summary>
        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;

            foreach (Transform child in go.transform)
            {
                SetLayerRecursive(child.gameObject, layer);
            }
        }

        /// <summary>
        /// Nose-to-tail length in the rig's OWN space, measured from the meshes.
        ///
        /// Not Renderer.bounds: that is world space, so it multiplies in every scale above the
        /// rig in the hierarchy. Model already carries a stage scale, and reading world bounds
        /// through it measured this 1.4m dragon at 127m -- which then "corrected" it to 0.02x.
        /// Mesh bounds are authored-space and immune to that.
        /// </summary>
        private static float MeasureLength(GameObject rig)
        {
            var meshes = new List<Mesh>();
            var owners = new List<Transform>();

            foreach (SkinnedMeshRenderer r in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.sharedMesh != null)
                {
                    meshes.Add(r.sharedMesh);
                    owners.Add(r.transform);
                }
            }

            foreach (MeshFilter f in rig.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh != null)
                {
                    meshes.Add(f.sharedMesh);
                    owners.Add(f.transform);
                }
            }

            if (meshes.Count == 0)
            {
                return 0f;
            }

            bool started = false;
            var total = new Bounds();

            for (int i = 0; i < meshes.Count; i++)
            {
                Bounds mb = meshes[i].bounds;

                // Corners of the mesh box, expressed in the rig's local space.
                for (int c = 0; c < 8; c++)
                {
                    var corner = new Vector3(
                        (c & 1) == 0 ? mb.min.x : mb.max.x,
                        (c & 2) == 0 ? mb.min.y : mb.max.y,
                        (c & 4) == 0 ? mb.min.z : mb.max.z);

                    Vector3 local = rig.transform.InverseTransformPoint(owners[i].TransformPoint(corner));

                    if (!started)
                    {
                        total = new Bounds(local, Vector3.zero);
                        started = true;
                    }
                    else
                    {
                        total.Encapsulate(local);
                    }
                }
            }

            return Mathf.Max(total.size.x, Mathf.Max(total.size.y, total.size.z));
        }

        /// <summary>Bones DragonCarry could hang cargo from (GDD 5.3).</summary>
        private static List<string> FindAnchors(GameObject rig)
        {
            var found = new List<string>();

            foreach (Transform t in rig.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();

                if (n.Contains("hand") || n.Contains("foot") || n.Contains("finger"))
                {
                    found.Add(t.name);
                }
            }

            return found;
        }

        /// <summary>
        /// One state per flight state, and no transitions between them. DragonAnimation
        /// crossfades by name, which keeps the graph readable and the blend time in one place --
        /// a transition web across ten states is forty-odd edges to tune and to get wrong.
        /// </summary>
        private static AnimatorController BuildAnimator()
        {
            var clips = new Dictionary<string, AnimationClip>();

            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(kAirClips))
            {
                var c = o as AnimationClip;

                if (c != null && !c.name.StartsWith("__"))
                {
                    clips[c.name] = c;
                }
            }

            if (clips.Count == 0)
            {
                Debug.LogError("No clips found in " + kAirClips + ". Is the dragon pack imported?");
                return null;
            }

            DragonStageDataFactory.EnsureFolder(kAnimatorFolder);

            // DeleteAsset queues the removal. Creating the controller at the same path in the
            // same frame races it: the deferred delete can land AFTER the create and take the
            // freshly added states with it, leaving a controller with a Base Layer and nothing
            // else. That produced an empty controller once already, and the only symptom was
            // "Animator.GotoState: State could not be found" every frame at runtime.
            // Refresh forces the delete to settle before anything is built.
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(kAnimatorPath) != null)
            {
                AssetDatabase.DeleteAsset(kAnimatorPath);
                AssetDatabase.Refresh();
            }

            AnimatorController ac = AnimatorController.CreateAnimatorControllerAtPath(kAnimatorPath);
            AnimatorStateMachine sm = ac.layers[0].stateMachine;

            var missing = new List<string>();
            AnimatorState idle = null;

            foreach (string[] row in kFlight)
            {
                AnimationClip clip;
                clips.TryGetValue(row[1], out clip);
                AddState(sm, ac, row[0], clip, missing, row[1]);
            }

            foreach (string[] row in kGround)
            {
                AnimatorState s = AddState(sm, ac, row[0], FindGroundClip(row[2], row[1]), missing, row[1]);

                if (row[0] == DragonAnimation.StateGroundIdle)
                {
                    idle = s;
                }
            }

            // The dragon starts on the ground, so the entry state should be GroundIdle rather
            // than whichever state happened to be added first.
            if (idle != null)
            {
                sm.defaultState = idle;
            }
            else if (sm.states.Length > 0)
            {
                sm.defaultState = sm.states[0].state;
            }

            EditorUtility.SetDirty(sm);
            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();

            if (missing.Count > 0)
            {
                Debug.LogWarning("Animator built with missing clips: " + string.Join(", ", missing));
            }

            // Read it back FROM DISK. An in-memory object that looks right proves nothing about
            // what was serialised -- checking the live object is how the empty controller got
            // reported as a success the first time.
            AssetDatabase.ImportAsset(kAnimatorPath, ImportAssetOptions.ForceSynchronousImport);
            var onDisk = AssetDatabase.LoadAssetAtPath<AnimatorController>(kAnimatorPath);

            int persisted = onDisk == null || onDisk.layers.Length == 0
                ? 0
                : onDisk.layers[0].stateMachine.states.Length;

            int wanted = kFlight.Length + kGround.Length;

            if (persisted != wanted)
            {
                Debug.LogError($"Animator did NOT persist: {persisted} of {wanted} states survived the save "
                               + $"({kAnimatorPath}). The controller is unusable and the dragon will freeze.");
                return null;
            }

            Debug.Log($"Emberglide: animator built and verified on disk -- {persisted} states, "
                      + $"default '{(onDisk.layers[0].stateMachine.defaultState != null ? onDisk.layers[0].stateMachine.defaultState.name : "<none>")}'.");

            return onDisk;
        }

        private static AnimatorState AddState(AnimatorStateMachine sm, AnimatorController owner,
                                              string name, AnimationClip clip,
                                              List<string> missing, string wanted)
        {
            AnimatorState s = sm.AddState(name);
            s.motion = clip;

            // writeDefaultValues true, not false. There are no transitions here -- every change
            // is a CrossFadeInFixedTime by name -- so with it off, any bone a clip does not
            // author keeps whatever the previous clip left it at, and the pose bleeds between
            // states. The pack's clips are full-body, so writing defaults costs nothing.
            s.writeDefaultValues = true;

            // AddState already parents the state to the controller asset itself. IsSubAsset
            // cannot detect that: it reports false for these states even when they already
            // live in the controller's file, and AddObjectToAsset on an already-homed state
            // throws "Adding asset to object failed". IsPersistent is the test that matches
            // reality -- only a state with no asset home at all needs the manual add.
            if (owner != null && !EditorUtility.IsPersistent(s) && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(owner)))
            {
                s.hideFlags = HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(s, owner);
            }

            if (clip == null)
            {
                missing.Add(name + " (" + wanted + ")");
            }

            return s;
        }

        private static AnimationClip FindGroundClip(string fbxName, string clipName)
        {
            foreach (string guid in AssetDatabase.FindAssets(fbxName, new[] { kPackRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);

                if (!path.ToLower().EndsWith(".fbx"))
                {
                    continue;
                }

                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    var c = o as AnimationClip;

                    if (c != null && c.name == clipName)
                    {
                        return c;
                    }
                }
            }

            return null;
        }
    }
}
