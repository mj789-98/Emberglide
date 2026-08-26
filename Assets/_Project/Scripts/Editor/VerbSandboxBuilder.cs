using System.Collections.Generic;
using Emberglide.World.Verbs;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Builds the Phase 3 sign-off sandbox.
    ///
    /// The gate is "each verb has at least three distinct uses in the grey-box world"
    /// (GDD 12), and that is only answerable if the three uses actually exist somewhere you
    /// can fly to. So this places nine of them — three per verb, each a different *shape* of
    /// interaction rather than three braziers in a row — plus the two ramps that make the
    /// ground controller's slope rule visible.
    ///
    /// Grey-box primitives on purpose. Phase 5 replaces every one of these with authored
    /// geometry; what has to survive that is the wiring, not the boxes.
    /// </summary>
    public static class VerbSandboxBuilder
    {
        private const string kRootName = "VerbSandbox";
        private const string kMaterialFolder = "Assets/_Project/Art/Materials/Greybox";

        /// <summary>
        /// Far enough from the grey-box spawn to be a short flight rather than a thing you
        /// land on top of, close enough to reach without having to work lift for it.
        /// </summary>
        private static readonly Vector3 kCentre = new Vector3(-260f, 0f, -300f);

        [MenuItem("Emberglide/Phase 3/Build Verb Sandbox", priority = 100)]
        public static void Build()
        {
            Clear();

            var root = new GameObject(kRootName).transform;

            BuildFireUses(root);
            BuildCarryUses(root);
            BuildRoarUses(root);
            BuildGroundRamps(root);

            EditorSceneManager.MarkSceneDirty(root.gameObject.scene);
            Selection.activeGameObject = root.gameObject;
            Debug.Log("Emberglide: built the Phase 3 verb sandbox at " + kCentre +
                      ". Fly there from spawn and work the nine uses in the GDD 12 gate.");
        }

        [MenuItem("Emberglide/Phase 3/Remove Verb Sandbox", priority = 101)]
        public static void Clear()
        {
            GameObject existing = GameObject.Find(kRootName);
            while (existing != null)
            {
                Object.DestroyImmediate(existing);
                existing = GameObject.Find(kRootName);
            }
        }

        // ---------------------------------------------------------------- fire (GDD 5.2)

        private static void BuildFireUses(Transform root)
        {
            Transform group = Group(root, "Fire");

            // 1. Light a brazier, a gate opens. The plainest possible use, and the one every
            //    other burnable in the game is a variation on.
            GameObject brazier = Block(group, "Brazier_Gate", Offset(0f, 0f), new Vector3(2f, 3f, 2f), "Verb_Brazier");
            Burnable brazierFuse = AddBurnable(brazier, secondsToIgnite: 1.0f, targetRadius: 2f);
            GateDoor gate = BuildGate(group, "Gate_Arch", Offset(18f, 6f));
            Link(group, "Wire_BrazierGate", brazierFuse, null, null, gate, null, null, null);

            // 2. Burn a thorn wall away and a cave mouth — with a secret inside it — exists.
            //    Distinct from the brazier because the fire *removes* rather than *activates*,
            //    and because it is what makes the secret behind it findable at all.
            GameObject thorns = Block(group, "ThornWall", Offset(40f, 25f), new Vector3(8f, 6f, 1.5f), "Verb_Thorns");
            Burnable thornFuse = AddBurnable(thorns, secondsToIgnite: 1.6f, targetRadius: 4f);
            GameObject caveMouth = Block(group, "CaveMouth", Offset(40f, 31f), new Vector3(8f, 6f, 1f), "Verb_Cave");
            Discoverable caveSecret = AddDiscoverable(caveMouth, Discoverable.Kind.Secret, 100, 10f, startsHinted: false);
            Link(group, "Wire_Thorns", thornFuse, null, null, null, null, new[] { thorns }, caveSecret);

            // 3. Scorch a field and something hidden in it is flushed out — here a carryable
            //    relic. Fire as a *search* tool, which is the use that makes the verb part of
            //    Pillar 2 rather than only a key for locked doors.
            GameObject field = Block(group, "ScorchField", Offset(-45f, 30f), new Vector3(10f, 0.3f, 10f), "Verb_Field");
            Burnable fieldFuse = AddBurnable(field, secondsToIgnite: 2.0f, targetRadius: 5f);
            GameObject relic = Sphere(group, "Relic_Emberstone", Offset(-45f, 30f, 1.5f), 1.2f, "Verb_Relic");
            AddCarryable(relic, massKg: 5f, displayName: "Emberstone relic");
            AddDiscoverable(relic, Discoverable.Kind.Relic, 75, 8f, startsHinted: true);
            relic.SetActive(false);
            Link(group, "Wire_ScorchField", fieldFuse, null, null, null, new[] { relic }, null, null);
        }

        // --------------------------------------------------------------- carry (GDD 5.3)

        private static void BuildCarryUses(Transform root)
        {
            Transform group = Group(root, "Carry");

            // 1. Deliver an object somewhere. Any mass will do — this one is about the trip.
            GameObject plate = Block(group, "DeliveryPlate", Offset(70f, -40f), new Vector3(6f, 0.5f, 6f), "Verb_Plate");
            DropTarget delivery = AddDropTarget(plate, minimumMassKg: 0f, sensorHeight: 4f);
            GateDoor vault = BuildGate(group, "Gate_Vault", Offset(82f, -40f));
            Link(group, "Wire_Delivery", null, delivery, null, vault, null, null, null);

            // 2. Drop something *heavy* on a target. Distinct from the delivery above because
            //    the plate refuses light cargo — it is the mass doing the work, which is the
            //    mechanic GDD 6.1 hangs progression on.
            GameObject boulder = Sphere(group, "Boulder", Offset(-30f, -50f, 1.6f), 3.2f, "Verb_Boulder");
            AddCarryable(boulder, massKg: 20f, displayName: "Boulder");
            GameObject pressure = Block(group, "PressurePlate", Offset(-14f, -50f), new Vector3(5f, 0.4f, 5f), "Verb_Plate");
            DropTarget pressurePad = AddDropTarget(pressure, minimumMassKg: 15f, sensorHeight: 4f);
            GateDoor sluice = BuildGate(group, "Gate_Sluice", Offset(-2f, -50f));
            Link(group, "Wire_Pressure", null, pressurePad, null, sluice, null, null, null);

            // 3. Carry fire itself. The beacon fuse is deliberately longer than a whole
            //    Hatchling fire meter (100 units at 30/s is 3.3 s of flame against a 12 s
            //    fuse), so breathing at it can never light it and the burning log is the only
            //    answer. That makes this a genuine cross-verb use rather than a longer walk.
            GameObject log = Cylinder(group, "Log_Pitch", Offset(10f, -20f, 1f), new Vector3(0.8f, 3f, 0.8f), "Verb_Log");
            AddCarryable(log, massKg: 8f, displayName: "Pitch log");
            AddBurnable(log, secondsToIgnite: 0.8f, targetRadius: 1.5f, ignitesOthersWithin: 5f);
            GameObject beacon = Block(group, "Brazier_Beacon", Offset(150f, 60f), new Vector3(2.5f, 4f, 2.5f), "Verb_Brazier");
            Burnable beaconFuse = AddBurnable(beacon, secondsToIgnite: 12f, targetRadius: 2f);
            GameObject flame = Block(group, "Beacon_Flame", Offset(150f, 60f, 5f), new Vector3(1.5f, 2f, 1.5f), "Verb_Flame");
            flame.SetActive(false);
            Link(group, "Wire_Beacon", beaconFuse, null, null, null, new[] { flame }, null, null);
        }

        // ---------------------------------------------------------------- roar (GDD 5.4)

        private static void BuildRoarUses(Transform root)
        {
            Transform group = Group(root, "Roar");

            // 1. Scatter a herd. These are also 40 kg — over the 25 kg Hatchling limit — so the
            //    same four objects prove the GDD 6.1 carry gate: you can startle a goat long
            //    before you can lift one.
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f * Mathf.Deg2Rad;
                Vector3 spot = Offset(55f + (Mathf.Cos(angle) * 6f), 55f + (Mathf.Sin(angle) * 6f), 0.8f);
                GameObject goat = Block(group, "Goat_" + (i + 1), spot, new Vector3(1.2f, 1.4f, 2f), "Verb_Goat");
                AddCarryable(goat, massKg: 40f, displayName: "Goat");
                goat.AddComponent<RoarScatter>();
            }

            // 2. Wake something. Distinct from scattering because the roar is the *key* here
            //    rather than a nuisance, and it needs a close, loud one to register at all.
            GameObject statue = Block(group, "StoneDragon", Offset(-70f, -15f), new Vector3(3f, 6f, 5f), "Verb_Statue");
            var wake = statue.AddComponent<RoarWake>();
            SetPrivate(wake, "_requiredIntensity", 0.5f);
            GateDoor cliffGate = BuildGate(group, "Gate_Cliff", Offset(-70f, -30f));
            Link(group, "Wire_StoneDragon", null, null, wake, cliffGate, null, null, null);

            // 3. Echo hint. Needs an undiscovered find inside the 150 m radius to point at, and
            //    one outside it, so "the hint went quiet" is distinguishable from "the hint is
            //    broken". The cave secret in the fire group joins this set only once its thorn
            //    wall is burned, which is the interaction actually worth feeling.
            GameObject grotto = Block(group, "Secret_Grotto", Offset(95f, -95f), new Vector3(4f, 2f, 4f), "Verb_Secret");
            AddDiscoverable(grotto, Discoverable.Kind.Secret, 100, 10f, startsHinted: true);

            GameObject farSecret = Block(group, "Secret_FarShore", Offset(-30f, 420f), new Vector3(4f, 2f, 4f), "Verb_Secret");
            AddDiscoverable(farSecret, Discoverable.Kind.Landmark, 150, 14f, startsHinted: true);
        }

        // -------------------------------------------------------------- ground (GDD 5.6)

        private static void BuildGroundRamps(Transform root)
        {
            Transform group = Group(root, "Ground");

            // The ground controller refuses anything over 42 degrees. Two ramps either side of
            // that line turn the rule into something you can walk at rather than read about.
            Ramp(group, "Ramp_Walkable_30deg", Offset(0f, -70f), 30f);
            Ramp(group, "Ramp_Blocked_55deg", Offset(20f, -70f), 55f);
        }

        private static void Ramp(Transform parent, string name, Vector3 footPosition, float slopeDegrees)
        {
            GameObject ramp = Block(parent, name, footPosition, new Vector3(8f, 0.6f, 24f), "Verb_Ramp");

            // Pivoted about its foot, so both ramps start at ground level and the only thing
            // that differs between them is the angle.
            ramp.transform.rotation = Quaternion.Euler(-slopeDegrees, 0f, 0f);
            ramp.transform.position = footPosition
                                      + (ramp.transform.forward * 12f)
                                      + (Vector3.up * 0.3f);
        }

        // -------------------------------------------------------------------- primitives

        private static Transform Group(Transform parent, string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            return group;
        }

        /// <summary>Sandbox-local XZ offset, dropped onto the terrain surface and lifted by <paramref name="lift"/>.</summary>
        private static Vector3 Offset(float x, float z, float lift = 0f)
        {
            Vector3 flat = kCentre + new Vector3(x, 0f, z);
            return new Vector3(flat.x, GroundHeight(flat) + lift, flat.z);
        }

        private static float GroundHeight(Vector3 position)
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                return terrain.SampleHeight(position) + terrain.transform.position.y;
            }

            // Grey-box scenes have no terrain, so fall back to a downward cast from high up.
            var ray = new Ray(position + (Vector3.up * 1000f), Vector3.down);
            return Physics.Raycast(ray, out RaycastHit hit, 3000f) ? hit.point.y : 0f;
        }

        private static GameObject Block(Transform parent, string name, Vector3 basePosition, Vector3 size, string material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);

            // Cubes are placed by their base, not their centre, so an authored height reads as
            // "how tall is it" rather than "how far is it sunk into the hill".
            box.transform.position = basePosition + (Vector3.up * (size.y * 0.5f));
            box.transform.localScale = size;
            Paint(box, material);
            return box;
        }

        private static GameObject Sphere(Transform parent, string name, Vector3 centre, float diameter, string material)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = name;
            sphere.transform.SetParent(parent, false);
            sphere.transform.position = centre;
            sphere.transform.localScale = Vector3.one * diameter;
            Paint(sphere, material);
            return sphere;
        }

        private static GameObject Cylinder(Transform parent, string name, Vector3 centre, Vector3 size, string material)
        {
            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = name;
            cylinder.transform.SetParent(parent, false);
            cylinder.transform.position = centre;

            // A Unity cylinder is 2 units tall, so the height scale is halved.
            cylinder.transform.localScale = new Vector3(size.x, size.y * 0.5f, size.z);
            Paint(cylinder, material);
            return cylinder;
        }

        /// <summary>Two pillars and a slab that rises out of the way when something opens it.</summary>
        private static GateDoor BuildGate(Transform parent, string name, Vector3 footPosition)
        {
            Transform gate = Group(parent, name);
            gate.position = footPosition;

            Block(gate, "Pillar_L", footPosition + new Vector3(-4f, 0f, 0f), new Vector3(1.5f, 9f, 1.5f), "Verb_Stone");
            Block(gate, "Pillar_R", footPosition + new Vector3(4f, 0f, 0f), new Vector3(1.5f, 9f, 1.5f), "Verb_Stone");

            GameObject slab = Block(gate, "Slab", footPosition, new Vector3(7f, 8f, 1f), "Verb_Gate");
            var door = slab.AddComponent<GateDoor>();
            SetPrivate(door, "_openOffset", new Vector3(0f, 8.5f, 0f));
            SetPrivate(door, "_secondsToOpen", 2f);
            return door;
        }

        // ------------------------------------------------------------------- components

        private static Burnable AddBurnable(GameObject target, float secondsToIgnite, float targetRadius,
            float ignitesOthersWithin = 0f)
        {
            var burnable = target.AddComponent<Burnable>();
            SetPrivate(burnable, "_secondsToIgnite", secondsToIgnite);
            SetPrivate(burnable, "_targetRadius", targetRadius);
            SetPrivate(burnable, "_ignitesOthersWithin", ignitesOthersWithin);
            return burnable;
        }

        private static Carryable AddCarryable(GameObject target, float massKg, string displayName)
        {
            Rigidbody body = target.GetComponent<Rigidbody>();
            if (body == null)
            {
                body = target.AddComponent<Rigidbody>();
            }

            body.mass = massKg;

            var carryable = target.AddComponent<Carryable>();
            SetPrivate(carryable, "_massKg", massKg);
            SetPrivate(carryable, "_displayName", displayName);
            return carryable;
        }

        private static Discoverable AddDiscoverable(GameObject target, Discoverable.Kind kind, int xp,
            float radius, bool startsHinted)
        {
            var discoverable = target.AddComponent<Discoverable>();
            SetPrivate(discoverable, "_kind", (int)kind);
            SetPrivate(discoverable, "_xpValue", xp);
            SetPrivate(discoverable, "_discoveryRadius", radius);
            SetPrivate(discoverable, "_startsHinted", startsHinted);
            return discoverable;
        }

        /// <summary>
        /// The trigger volume goes on a separate child, because the solid collider of the plate
        /// is what the cargo lands on — one collider cannot be both the floor and the sensor.
        /// </summary>
        private static DropTarget AddDropTarget(GameObject plate, float minimumMassKg, float sensorHeight)
        {
            var sensorObject = new GameObject("Sensor");
            sensorObject.transform.SetParent(plate.transform, false);

            // Authored in world metres and converted into the local space of the plate, whose
            // scale is its footprint — otherwise a 6 m plate and a 5 m plate get sensors of
            // different real sizes from identical numbers.
            Vector3 scale = plate.transform.localScale;
            sensorObject.transform.localPosition = new Vector3(0f, (sensorHeight * 0.5f) / Mathf.Max(0.01f, scale.y), 0f);

            var box = sensorObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(1.1f, sensorHeight / Mathf.Max(0.01f, scale.y), 1.1f);

            var target = sensorObject.AddComponent<DropTarget>();
            SetPrivate(target, "_minimumMassKg", minimumMassKg);
            return target;
        }

        private static void Link(Transform parent, string name, Burnable burnable, DropTarget dropTarget,
            RoarWake roarWake, GateDoor openGate, GameObject[] activate, GameObject[] deactivate,
            Discoverable revealToEcho)
        {
            var wiring = new GameObject(name);
            wiring.transform.SetParent(parent, false);

            // The relay lives on its own object rather than on the source, because several of
            // these switch the source object off — a thorn wall that burns away would take its
            // own wiring with it.
            var link = wiring.AddComponent<VerbLink>();
            link.EditorWire(burnable, dropTarget, roarWake, openGate, activate, deactivate, revealToEcho);
        }

        // ------------------------------------------------------------------------- utils

        /// <summary>
        /// Sets a private serialized field. The verb components keep their fields private with
        /// tooltips because that is what makes them authorable in the inspector, and
        /// SerializedObject is the supported way to reach them from a generator — the same
        /// approach DragonStageDataFactory takes.
        /// </summary>
        private static void SetPrivate(Object target, string field, object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty property = so.FindProperty(field);
            if (property == null)
            {
                Debug.LogError($"VerbSandboxBuilder: {target.GetType().Name} has no serialized field named {field}.");
                return;
            }

            switch (value)
            {
                case float f:
                    property.floatValue = f;
                    break;
                case int i when property.propertyType == SerializedPropertyType.Enum:
                    property.enumValueIndex = i;
                    break;
                case int i:
                    property.intValue = i;
                    break;
                case bool b:
                    property.boolValue = b;
                    break;
                case string s:
                    property.stringValue = s;
                    break;
                case Vector3 v:
                    property.vector3Value = v;
                    break;
                default:
                    Debug.LogError($"VerbSandboxBuilder: unsupported value type for {field}.");
                    return;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Paint(GameObject target, string materialName)
        {
            var renderer = target.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = GetOrCreateMaterial(materialName);
            }
        }

        private static readonly Dictionary<string, Color> kPalette = new()
        {
            { "Verb_Brazier", new Color(0.45f, 0.30f, 0.18f) },
            { "Verb_Flame", new Color(1.00f, 0.55f, 0.12f) },
            { "Verb_Thorns", new Color(0.22f, 0.30f, 0.14f) },
            { "Verb_Cave", new Color(0.10f, 0.10f, 0.12f) },
            { "Verb_Field", new Color(0.62f, 0.60f, 0.28f) },
            { "Verb_Relic", new Color(0.85f, 0.45f, 0.20f) },
            { "Verb_Plate", new Color(0.55f, 0.55f, 0.60f) },
            { "Verb_Boulder", new Color(0.42f, 0.40f, 0.38f) },
            { "Verb_Log", new Color(0.35f, 0.24f, 0.14f) },
            { "Verb_Goat", new Color(0.86f, 0.84f, 0.78f) },
            { "Verb_Statue", new Color(0.30f, 0.32f, 0.36f) },
            { "Verb_Secret", new Color(0.30f, 0.55f, 0.75f) },
            { "Verb_Stone", new Color(0.48f, 0.46f, 0.44f) },
            { "Verb_Gate", new Color(0.62f, 0.34f, 0.28f) },
            { "Verb_Ramp", new Color(0.50f, 0.42f, 0.34f) }
        };

        private static Material GetOrCreateMaterial(string name)
        {
            string path = $"{kMaterialFolder}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                return existing;
            }

            DragonStageDataFactory.EnsureFolder(kMaterialFolder);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader);
            Color colour = kPalette.TryGetValue(name, out Color found) ? found : Color.magenta;

            material.color = colour;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", colour);
            }

            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0.12f);
            }

            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
