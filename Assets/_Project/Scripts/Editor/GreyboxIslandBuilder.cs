using Emberglide.Dragon;
using Emberglide.Dragon.Diagnostics;
using Emberglide.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Builds the Phase 1 grey-box island (GDD 12). Generated from code rather than
    /// hand-authored so it can be regenerated freely while flight feel is being tuned,
    /// and so the layout lives in version control as readable C# instead of scene YAML.
    ///
    /// This is a throwaway. GDD 11.2 defers the real world tech until Phase 1 signs off.
    /// </summary>
    public static class GreyboxIslandBuilder
    {
        private const string kScenePath = "Assets/_Project/Scenes/Greybox_Island.unity";
        private const string kMaterialFolder = "Assets/_Project/Art/Materials/Greybox";

        private const float kIslandExtent = 2000f;
        private const float kSeaExtent = 4000f;

        // The dragon launches from the NE lip of the starting cliffs, heading out over the
        // bridge and jungle basin, so there is real air underneath from the first second.
        // Spawning over the plateau instead gives only ~37 m of clearance and the glide ends
        // in the ground before the flight model has shown you anything.
        // Scatter also keeps clear of it, so the player never spawns on top of a boulder.
        private static readonly Vector3 kSpawnPosition = new Vector3(-380f, 210f, -360f);
        private const float kSpawnClearRadius = 160f;

        private static Material _ground;
        private static Material _rock;
        private static Material _landmark;
        private static Material _sea;
        private static Material _dragonSkin;

        [MenuItem("Emberglide/Phase 1/Build Greybox Island", priority = 20)]
        public static void Build()
        {
            if (!EditorUtility.DisplayDialog(
                    "Build Greybox Island",
                    $"This creates a new scene and overwrites:\n\n{kScenePath}\n\nAny hand edits to that scene will be lost. Continue?",
                    "Build", "Cancel"))
            {
                return;
            }

            BuildWithoutPrompt();
        }

        /// <summary>
        /// The same build without the modal, so the Unity CLI can drive it. The menu entry
        /// keeps its confirmation because a human clicking it can lose hand edits to the scene.
        /// </summary>
        public static void BuildWithoutPrompt()
        {
            EmberglideLayers.EnsureAll();
            DragonStageDataFactory.CreateAll();
            CreateMaterials();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildLighting();
            BuildSea();
            BuildIsland();
            BuildLandmarks();
            BuildArches();
            BuildThermals();

            DragonController dragon = BuildDragon(kSpawnPosition, yawDegrees: 45f);
            TouchControlsBuilder.Build();
            BuildCamera(dragon);

            DragonStageDataFactory.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, kScenePath);
            AddSceneToBuildSettings(kScenePath);

            Debug.Log($"Emberglide: grey-box island built and saved to {kScenePath}. Press Play and fly.");
        }

        // ---------------------------------------------------------------- lighting

        private static void BuildLighting()
        {
            var lightObject = new GameObject("Directional Light (Sun)");
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1f, 0.96f, 0.88f);
            light.shadows = LightShadows.Soft;
            lightObject.transform.rotation = Quaternion.Euler(38f, 25f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.65f, 0.8f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.45f, 0.48f);
            RenderSettings.ambientGroundColor = new Color(0.18f, 0.17f, 0.16f);

            // Fog is the primary performance dial (GDD 11.3) — on from day one so the
            // grey-box is judged at roughly the view distance the real island will have.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            // Tuned for a FLIGHT game. At 400m–2200m the whole 2 km island sits inside the fog
            // when viewed from altitude and turns to milk — the world stops reading at all.
            // Pushed back so fog softens the sea horizon instead of erasing the island.
            RenderSettings.fogColor = new Color(0.70f, 0.79f, 0.88f);
            RenderSettings.fogStartDistance = 1400f;
            RenderSettings.fogEndDistance = 4200f;
        }

        // ---------------------------------------------------------------- terrain

        private static void BuildSea()
        {
            GameObject sea = GameObject.CreatePrimitive(PrimitiveType.Plane);
            sea.name = "Sea";
            sea.transform.position = Vector3.zero;
            sea.transform.localScale = Vector3.one * (kSeaExtent / 10f);
            Paint(sea, _sea);
        }

        private static void BuildIsland()
        {
            var root = new GameObject("Island").transform;

            // Regions from GDD 7, blocked out at their real scale so distances and
            // sight-lines are honest even though nothing is sculpted.
            Block(root, "Region_StartingCliffs", new Vector3(-620f, 60f, -600f), new Vector3(520f, 120f, 520f), _rock);
            Block(root, "Region_StartingPlateau", new Vector3(-620f, 122f, -600f), new Vector3(400f, 12f, 400f), _ground);

            Block(root, "Region_JungleBasin", new Vector3(-80f, 10f, -120f), new Vector3(900f, 20f, 760f), _ground);
            Block(root, "Region_CoastalVillage", new Vector3(-180f, 4f, -760f), new Vector3(420f, 8f, 300f), _ground);

            Cylinder(root, "Region_Caldera_Outer", new Vector3(620f, 150f, 180f), new Vector3(760f, 300f, 760f), _rock);
            Cylinder(root, "Region_Caldera_Rim", new Vector3(620f, 330f, 180f), new Vector3(520f, 100f, 520f), _rock);
            Cylinder(root, "Region_Caldera_Bowl", new Vector3(620f, 352f, 180f), new Vector3(360f, 90f, 360f), _ground);

            Block(root, "Region_NorthRidge", new Vector3(-120f, 130f, 700f), new Vector3(1100f, 260f, 420f), _rock);
            Block(root, "Region_NorthRidge_Peak", new Vector3(-320f, 250f, 720f), new Vector3(300f, 220f, 240f), _rock);

            // Sunken city sits under the water until Storm raises the causeways (GDD 5.5).
            Block(root, "Region_SunkenCity", new Vector3(-720f, -28f, 520f), new Vector3(380f, 56f, 380f), _rock);

            // Connective terrain so the island reads as one landmass rather than islands.
            Block(root, "Bridge_BasinToCaldera", new Vector3(300f, 26f, 40f), new Vector3(420f, 52f, 300f), _ground);
            Block(root, "Bridge_BasinToRidge", new Vector3(-200f, 40f, 380f), new Vector3(520f, 80f, 320f), _ground);
            Block(root, "Bridge_CliffsToBasin", new Vector3(-460f, 40f, -380f), new Vector3(340f, 80f, 340f), _rock);

            ScatterRocks(root);
        }

        /// <summary>
        /// Deterministic scatter — a fixed seed so the grey-box is identical on every
        /// rebuild and tuning sessions stay comparable.
        /// </summary>
        private static void ScatterRocks(Transform root)
        {
            var scatter = new GameObject("Scatter").transform;
            scatter.SetParent(root);

            // Colliders created moments ago are not visible to queries until synced.
            Physics.SyncTransforms();

            Random.State previous = Random.state;
            Random.InitState(4410);

            for (int i = 0; i < 90; i++)
            {
                float x = Random.Range(-kIslandExtent * 0.45f, kIslandExtent * 0.45f);
                float z = Random.Range(-kIslandExtent * 0.45f, kIslandExtent * 0.45f);
                float size = Random.Range(12f, 55f);

                Vector2 toSpawn = new Vector2(x - kSpawnPosition.x, z - kSpawnPosition.z);
                if (toSpawn.magnitude < kSpawnClearRadius)
                {
                    continue;
                }

                // Drop each rock onto whatever terrain is beneath it.
                // Ignore triggers: thermal and ridge-lift volumes are tall and invisible, and a
                // raycast that hits one leaves the rock hanging in mid-air.
                if (!Physics.Raycast(new Vector3(x, 800f, z), Vector3.down, out RaycastHit hit, 1200f,
                        EmberglideLayers.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                Block(scatter, $"Rock_{i:00}",
                    hit.point + (Vector3.up * (size * 0.35f)),
                    new Vector3(size, size * 0.7f, size * Random.Range(0.7f, 1.3f)),
                    _rock,
                    Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            }

            Random.state = previous;
        }

        // ---------------------------------------------------------------- landmarks

        /// <summary>
        /// Stand-ins for the GDD 7 landmarks. Deliberately tall and distinct: the Phase 1
        /// question is whether you can navigate by silhouette alone, and that has to be
        /// testable before any art exists.
        /// </summary>
        private static void BuildLandmarks()
        {
            var root = new GameObject("Landmarks").transform;

            Tower(root, "LM_BrokenLighthouse", new Vector3(-300f, 8f, -880f), 22f, 150f);
            Tower(root, "LM_ShipwreckSeaStack", new Vector3(-880f, 0f, -420f), 40f, 190f);
            Tower(root, "LM_StoneDragonGraveyard", new Vector3(120f, 20f, 120f), 30f, 90f);
            Tower(root, "LM_WaterfallCave", new Vector3(-380f, 40f, 500f), 34f, 130f);
            Tower(root, "LM_WhaleBoneArch", new Vector3(420f, 4f, -640f), 26f, 110f);
            Tower(root, "LM_RuinedBridge", new Vector3(340f, 26f, -160f), 20f, 80f);
            Tower(root, "LM_SunkenSpires", new Vector3(-720f, 0f, 520f), 24f, 170f);
            Tower(root, "LM_CalderaVent", new Vector3(620f, 352f, 180f), 44f, 120f);
        }

        private static void Tower(Transform parent, string name, Vector3 basePosition, float radius, float height)
        {
            Cylinder(parent, name, basePosition + (Vector3.up * (height * 0.5f)),
                new Vector3(radius * 2f, height, radius * 2f), _landmark);
        }

        /// <summary>Arches double as ring-race gates in Phase 6 and as dive targets now.</summary>
        private static void BuildArches()
        {
            var root = new GameObject("Arches").transform;

            BuildArch(root, "Arch_Basin", new Vector3(-60f, 20f, -140f), 70f, 90f, 0f);
            BuildArch(root, "Arch_CliffGap", new Vector3(-620f, 128f, -340f), 60f, 80f, 35f);
            BuildArch(root, "Arch_RidgeNotch", new Vector3(-160f, 260f, 620f), 80f, 100f, 90f);
        }

        private static void BuildArch(Transform parent, string name, Vector3 basePosition, float width, float height, float yaw)
        {
            var arch = new GameObject(name).transform;
            arch.SetParent(parent);
            arch.SetPositionAndRotation(basePosition, Quaternion.Euler(0f, yaw, 0f));

            float legThickness = width * 0.18f;
            Block(arch, "Leg_L", basePosition + (arch.rotation * new Vector3(-width * 0.5f, height * 0.5f, 0f)),
                new Vector3(legThickness, height, legThickness), _rock, arch.rotation);
            Block(arch, "Leg_R", basePosition + (arch.rotation * new Vector3(width * 0.5f, height * 0.5f, 0f)),
                new Vector3(legThickness, height, legThickness), _rock, arch.rotation);
            Block(arch, "Span", basePosition + (arch.rotation * new Vector3(0f, height, 0f)),
                new Vector3(width + legThickness, legThickness, legThickness), _rock, arch.rotation);
        }

        // ---------------------------------------------------------------- thermals

        private static void BuildThermals()
        {
            var root = new GameObject("Thermals").transform;

            // Over hot rock, vents and open fields, per GDD 5.1.
            // Radii are generous: at 18 m/s cruise a 35 m column is under 4 seconds of air,
            // which makes thermals something you fall out of rather than something you use.
            AddThermal(root, "Thermal_Caldera", new Vector3(620f, 350f, 180f), climb: 9f, radius: 90f, height: 340f);
            AddThermal(root, "Thermal_CalderaFlank", new Vector3(380f, 120f, 180f), climb: 6f, radius: 60f, height: 300f);
            AddThermal(root, "Thermal_BasinField", new Vector3(-80f, 20f, -120f), climb: 6f, radius: 70f, height: 350f);
            AddThermal(root, "Thermal_CliffEdge", new Vector3(-620f, 128f, -340f), climb: 7f, radius: 60f, height: 320f);
            AddThermal(root, "Thermal_VillageCoast", new Vector3(-180f, 8f, -760f), climb: 5f, radius: 55f, height: 260f);
            AddThermal(root, "Thermal_RidgeLee", new Vector3(-120f, 260f, 700f), climb: 6f, radius: 65f, height: 300f);

            BuildRidgeLift(root);
        }

        /// <summary>
        /// Bands of lift hugging the big cliff faces. These matter more than they look: a
        /// dive-soar chain loses ~25% of its energy per cycle, so without rising air to fly
        /// through, chaining is strictly worse than gliding straight and GDD 5.1's core
        /// fantasy does not work. Cliffs become routes rather than obstacles.
        /// </summary>
        private static void BuildRidgeLift(Transform parent)
        {
            // Starting cliffs: the NE and E faces, which is where the dragon launches.
            AddRidgeLift(parent, "Ridge_StartCliffs_NE", new Vector3(-620f, 0f, -340f), yaw: 0f,
                climb: 7f, size: new Vector3(520f, 200f, 140f));
            AddRidgeLift(parent, "Ridge_StartCliffs_E", new Vector3(-360f, 0f, -600f), yaw: 90f,
                climb: 7f, size: new Vector3(520f, 200f, 140f));

            // North ridge, the island's biggest wall of rock.
            AddRidgeLift(parent, "Ridge_North_S", new Vector3(-120f, 0f, 490f), yaw: 180f,
                climb: 8f, size: new Vector3(1100f, 300f, 160f));

            // Caldera flank, feeding the big column at the summit.
            AddRidgeLift(parent, "Ridge_Caldera_W", new Vector3(240f, 0f, 180f), yaw: 270f,
                climb: 6f, size: new Vector3(600f, 260f, 140f));
        }

        private static void AddRidgeLift(Transform parent, string name, Vector3 position, float yaw,
            float climb, Vector3 size)
        {
            var liftObject = new GameObject(name);
            liftObject.transform.SetParent(parent);
            liftObject.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            liftObject.layer = Mathf.Max(0, EmberglideLayers.ThermalLayer);

            liftObject.AddComponent<BoxCollider>();
            RidgeLift lift = liftObject.AddComponent<RidgeLift>();

            var so = new SerializedObject(lift);
            so.FindProperty("_climbRate").floatValue = climb;
            so.FindProperty("_size").vector3Value = size;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AddThermal(Transform parent, string name, Vector3 position, float climb, float radius, float height)
        {
            var thermalObject = new GameObject(name);
            thermalObject.transform.SetParent(parent);
            thermalObject.transform.position = position;
            thermalObject.layer = Mathf.Max(0, EmberglideLayers.ThermalLayer);

            thermalObject.AddComponent<CapsuleCollider>();
            Thermal thermal = thermalObject.AddComponent<Thermal>();

            var so = new SerializedObject(thermal);
            so.FindProperty("_climbRate").floatValue = climb;
            so.FindProperty("_radius").floatValue = radius;
            so.FindProperty("_height").floatValue = height;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- dragon

        private static DragonController BuildDragon(Vector3 position, float yawDegrees)
        {
            var dragonObject = new GameObject("Dragon");
            dragonObject.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
            dragonObject.layer = Mathf.Max(0, EmberglideLayers.DragonLayer);

            var body = dragonObject.AddComponent<CapsuleCollider>();
            body.direction = 2;
            body.radius = 0.6f;
            body.height = 2f;

            dragonObject.AddComponent<Rigidbody>();
            DragonMotor motor = dragonObject.AddComponent<DragonMotor>();

            var motorSo = new SerializedObject(motor);
            motorSo.FindProperty("_groundMask").intValue = EmberglideLayers.WorldMask.value;
            motorSo.ApplyModifiedPropertiesWithoutUndo();

            // Visual stand-in. A capsule plus a nose cone so pitch, bank and heading are
            // all readable at a glance — which is the entire point of a grey-box.
            var modelRoot = new GameObject("Model").transform;
            modelRoot.SetParent(dragonObject.transform, false);

            GameObject bodyMesh = Primitive(PrimitiveType.Capsule, modelRoot, "Body",
                Vector3.zero, new Vector3(0.7f, 1f, 0.7f), Quaternion.Euler(90f, 0f, 0f));
            GameObject nose = Primitive(PrimitiveType.Cube, modelRoot, "Nose",
                new Vector3(0f, 0f, 1.1f), new Vector3(0.35f, 0.35f, 0.7f), Quaternion.identity);
            GameObject wings = Primitive(PrimitiveType.Cube, modelRoot, "Wings",
                new Vector3(0f, 0.1f, 0f), new Vector3(2.8f, 0.12f, 0.7f), Quaternion.identity);
            GameObject fin = Primitive(PrimitiveType.Cube, modelRoot, "Fin",
                new Vector3(0f, 0.45f, -0.9f), new Vector3(0.12f, 0.7f, 0.5f), Quaternion.identity);

            Paint(bodyMesh, _dragonSkin);
            Paint(nose, _landmark);
            Paint(wings, _dragonSkin);
            Paint(fin, _landmark);

            DragonController controller = dragonObject.AddComponent<DragonController>();
            DragonInputDebug inputDebug = dragonObject.AddComponent<DragonInputDebug>();

            var so = new SerializedObject(controller);
            SerializedProperty stages = so.FindProperty("_stages");
            stages.arraySize = 4;
            stages.GetArrayElementAtIndex(0).objectReferenceValue = DragonStageDataFactory.Load(DragonStage.Hatchling);
            stages.GetArrayElementAtIndex(1).objectReferenceValue = DragonStageDataFactory.Load(DragonStage.Juvenile);
            stages.GetArrayElementAtIndex(2).objectReferenceValue = DragonStageDataFactory.Load(DragonStage.Adult);
            stages.GetArrayElementAtIndex(3).objectReferenceValue = DragonStageDataFactory.Load(DragonStage.Ancient);
            so.FindProperty("_modelRoot").objectReferenceValue = modelRoot;
            so.FindProperty("_bodyCollider").objectReferenceValue = body;
            so.ApplyModifiedPropertiesWithoutUndo();

            var debugSo = new SerializedObject(inputDebug);
            debugSo.FindProperty("_dragon").objectReferenceValue = controller;
            debugSo.ApplyModifiedPropertiesWithoutUndo();

            return controller;
        }

        private static void BuildCamera(DragonController dragon)
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";

            Camera camera = cameraObject.AddComponent<Camera>();
            camera.farClipPlane = 3000f;
            camera.nearClipPlane = 0.2f;

            cameraObject.AddComponent<AudioListener>();

            DragonSpringArmCamera springArm = cameraObject.AddComponent<DragonSpringArmCamera>();
            springArm.SetTarget(dragon);

            DragonDebugHud hud = cameraObject.AddComponent<DragonDebugHud>();
            cameraObject.AddComponent<Emberglide.Core.PerformanceHud>();

            var springArmSo = new SerializedObject(springArm);
            springArmSo.FindProperty("_dragon").objectReferenceValue = dragon;
            springArmSo.FindProperty("_collisionMask").intValue = EmberglideLayers.WorldMask.value;
            springArmSo.FindProperty("_lookInputSource").objectReferenceValue =
                Object.FindFirstObjectByType<Emberglide.UI.FreeLookArea>();
            springArmSo.ApplyModifiedPropertiesWithoutUndo();

            var hudSo = new SerializedObject(hud);
            hudSo.FindProperty("_dragon").objectReferenceValue = dragon;
            hudSo.FindProperty("_inputDebug").objectReferenceValue = dragon.GetComponent<DragonInputDebug>();
            hudSo.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- helpers

        private static void CreateMaterials()
        {
            DragonStageDataFactory.EnsureFolder(kMaterialFolder);

            _ground = GetOrCreateMaterial("Greybox_Ground", new Color(0.38f, 0.42f, 0.34f));
            _rock = GetOrCreateMaterial("Greybox_Rock", new Color(0.44f, 0.43f, 0.42f));
            _landmark = GetOrCreateMaterial("Greybox_Landmark", new Color(0.78f, 0.5f, 0.28f));
            _sea = GetOrCreateMaterial("Greybox_Sea", new Color(0.16f, 0.3f, 0.42f));
            _dragonSkin = GetOrCreateMaterial("Greybox_DragonSkin", new Color(0.62f, 0.22f, 0.18f));
        }

        private static Material GetOrCreateMaterial(string name, Color colour)
        {
            string path = $"{kMaterialFolder}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                return existing;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader);
            material.color = colour;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", colour);
            }

            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", name == "Greybox_Sea" ? 0.75f : 0.12f);
            }

            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void Block(Transform parent, string name, Vector3 centre, Vector3 size, Material material,
            Quaternion? rotation = null)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent);
            box.transform.SetPositionAndRotation(centre, rotation ?? Quaternion.identity);
            box.transform.localScale = size;
            box.isStatic = true;
            Paint(box, material);
        }

        private static void Cylinder(Transform parent, string name, Vector3 centre, Vector3 size, Material material)
        {
            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            cylinder.transform.SetParent(parent);
            cylinder.transform.position = centre;

            // Unity's cylinder is 2 units tall, so height scale is halved.
            cylinder.transform.localScale = new Vector3(size.x, size.y * 0.5f, size.z);
            cylinder.isStatic = true;
            Paint(cylinder, material);
        }

        private static GameObject Primitive(PrimitiveType type, Transform parent, string name, Vector3 localPosition,
            Vector3 localScale, Quaternion localRotation)
        {
            GameObject primitive = GameObject.CreatePrimitive(type);
            primitive.name = name;
            primitive.transform.SetParent(parent, false);
            primitive.transform.localPosition = localPosition;
            primitive.transform.localRotation = localRotation;
            primitive.transform.localScale = localScale;

            // Visual only — the dragon's collision is the single capsule on the root.
            Object.DestroyImmediate(primitive.GetComponent<Collider>());
            return primitive;
        }

        private static void Paint(GameObject target, Material material)
        {
            if (material == null)
            {
                return;
            }

            var renderer = target.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
            }
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            foreach (EditorBuildSettingsScene scene in existing)
            {
                if (scene.path == scenePath)
                {
                    return;
                }
            }

            var updated = new EditorBuildSettingsScene[existing.Length + 1];
            existing.CopyTo(updated, 0);
            updated[existing.Length] = new EditorBuildSettingsScene(scenePath, true);
            EditorBuildSettings.scenes = updated;
        }
    }
}
