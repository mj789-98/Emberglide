using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// SceneView brush for editing the vegetation GameObjects under IslandProps (~12k
    /// Polytope PT_* prefab instances). The original scatter used one density everywhere;
    /// this repaints by hand:
    ///   Plant - scatters a species mix inside the brush, snapped to terrain height,
    ///           optionally gated by the terrain builder's altitude/slope rules.
    ///   Erase - removes props inside the brush (clearings, beaches, launch zones).
    ///   Thin  - removes a random fraction inside the brush: less density, no bald spots.
    /// Erase/Thin can target a category (trees only, rocks only...) so clearing a forest
    /// doesn't wipe the boulders. Each stroke collapses into one Ctrl+Z.
    /// </summary>
    public class IslandVegetationPainter : EditorWindow
    {
        private enum Mode { Plant, Erase, Thin }
        private enum Category { All, Trees, ShrubsAndGround, Rocks }

        private const string kPropsRootName = "IslandProps";
        private const string kTerrainName = "IslandTerrainUnity";
        private const string kPrefabRoot = "Assets/Polytope Studio/Lowpoly_Environments/Prefabs";

        // Same gates as IslandUnityTerrainBuilder.ApplyTrees.
        private const float kMinHeight = 6f;
        private const float kMaxHeight = 275f;
        private const float kMaxSteepnessDeg = 35f;

        private Mode _mode = Mode.Plant;
        private Category _category = Category.All;
        private int _presetIndex;
        private bool _active = true;
        private float _brushRadius = 25f;
        private float _densityPerHectare = 25f; // props per 100x100 m in Plant mode
        private float _thinFraction = 0.5f;
        private float _minSpacing = 4f;
        private bool _respectRules = true;

        private Transform _propsRoot;
        private Terrain _terrain;

        private Vector3 _brushPos;
        private bool _brushValid;
        private bool _strokeActive;
        private Vector3 _lastApplyPos;
        private int _undoGroup;

        // Spacing candidates for the current brush application. Scanning all ~13k props per
        // placement attempt was O(attempts * props) — at radius 150 / density 150 that is
        // ~14M distance checks per apply, repeated on every drag step. One pass per apply
        // instead, holding only the props the brush could actually collide with.
        private readonly List<Vector2> _nearbyXZ = new List<Vector2>();

        private struct Species
        {
            public string Path;
            public float Weight;
        }

        private static readonly string[] kPresetNames =
            { "Mixed Forest", "Pine Forest", "Fruit Grove", "Shrubland", "Rocks" };

        private static readonly Species[][] kPresets =
        {
            new[]
            {
                new Species { Path = "Trees/PT_Pine_Tree_03_green", Weight = 0.55f },
                new Species { Path = "Trees/PT_Fruit_Tree_01_green", Weight = 0.20f },
                new Species { Path = "Trees/PT_Fruit_Tree_01_apples", Weight = 0.10f },
                new Species { Path = "Shrubs/PT_Generic_Shrub_01_green", Weight = 0.15f },
            },
            new[]
            {
                new Species { Path = "Trees/PT_Pine_Tree_03_green", Weight = 0.80f },
                new Species { Path = "Trees/PT_Pine_Tree_03_dead", Weight = 0.20f },
            },
            new[]
            {
                new Species { Path = "Trees/PT_Fruit_Tree_01_green", Weight = 0.40f },
                new Species { Path = "Trees/PT_Fruit_Tree_01_apples", Weight = 0.30f },
                new Species { Path = "Trees/PT_Fruit_Tree_01_pears", Weight = 0.15f },
                new Species { Path = "Trees/PT_Fruit_Tree_01_plums", Weight = 0.15f },
            },
            new[]
            {
                new Species { Path = "Shrubs/PT_Generic_Shrub_01_green", Weight = 0.50f },
                new Species { Path = "Shrubs/PT_Generic_Shrub_01_dead", Weight = 0.10f },
                new Species { Path = "Plants/PT_Grass_02", Weight = 0.25f },
                new Species { Path = "Flowers/PT_Poppy_02", Weight = 0.15f },
            },
            new[]
            {
                new Species { Path = "Rocks/PT_Generic_Rock_01", Weight = 0.70f },
                new Species { Path = "Rocks/PT_Ore_Rock_01", Weight = 0.15f },
                new Species { Path = "Rocks/PT_River_Rock_Pile_02", Weight = 0.15f },
            },
        };

        [MenuItem("Emberglide/Phase 2/Vegetation Painter", priority = 63)]
        public static void Open()
        {
            GetWindow<IslandVegetationPainter>("Vegetation Painter").Show();
        }

        private void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGUI;

            if (_propsRoot == null)
            {
                var go = GameObject.Find(kPropsRootName);
                if (go != null)
                {
                    _propsRoot = go.transform;
                }
            }

            if (_terrain == null)
            {
                var go = GameObject.Find(kTerrainName);
                if (go != null)
                {
                    _terrain = go.GetComponent<Terrain>();
                }
            }
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
        }

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "Left-click / drag on the terrain to apply the brush. Esc pauses the tool. " +
                "Ctrl+Z undoes a whole stroke.", MessageType.Info);

            _propsRoot = (Transform)EditorGUILayout.ObjectField(
                "Props Root", _propsRoot, typeof(Transform), true);
            _terrain = (Terrain)EditorGUILayout.ObjectField(
                "Terrain (height snap)", _terrain, typeof(Terrain), true);

            if (_propsRoot == null || _terrain == null)
            {
                EditorGUILayout.HelpBox("Assign IslandProps and IslandTerrainUnity.", MessageType.Warning);
                return;
            }

            if (Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Disabled in Play mode - scene edits would be lost.",
                    MessageType.Warning);
                return;
            }

            _active = EditorGUILayout.Toggle("Brush Active", _active);
            _mode = (Mode)GUILayout.Toolbar((int)_mode, new[] { "Plant", "Erase", "Thin" });
            _brushRadius = EditorGUILayout.Slider("Brush Radius (m)", _brushRadius, 2f, 150f);

            if (_mode == Mode.Plant)
            {
                _presetIndex = EditorGUILayout.Popup("Species Mix", _presetIndex, kPresetNames);
                _densityPerHectare =
                    EditorGUILayout.Slider("Density (per 100x100m)", _densityPerHectare, 1f, 150f);
                _minSpacing = EditorGUILayout.Slider("Min Spacing (m)", _minSpacing, 0f, 15f);
                _respectRules = EditorGUILayout.Toggle("Respect Altitude/Slope Rules", _respectRules);
            }
            else
            {
                _category = (Category)EditorGUILayout.EnumPopup("Affects", _category);
                if (_mode == Mode.Thin)
                {
                    _thinFraction = EditorGUILayout.Slider("Remove Fraction", _thinFraction, 0.05f, 0.95f);
                }
            }

            EditorGUILayout.LabelField("Props under root", _propsRoot.childCount.ToString("N0"));
        }

        private void OnSceneGUI(SceneView view)
        {
            if (!_active || _propsRoot == null || _terrain == null || Application.isPlaying)
            {
                return;
            }

            Event e = Event.current;
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            _brushValid = RaycastTerrain(ray, out _brushPos);

            if (_brushValid)
            {
                DrawBrush();
            }

            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                _active = false;
                e.Use();
                Repaint();
                return;
            }

            // While active, left mouse paints instead of selecting.
            if (e.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            }

            // Close the stroke before the validity gate: releasing over the sky or off the
            // terrain used to skip EndStroke, leaving the undo group uncollapsed so the
            // stroke undid one prop at a time.
            if (e.type == EventType.MouseUp && e.button == 0 && _strokeActive)
            {
                EndStroke();
                e.Use();
                return;
            }

            if (!_brushValid || e.alt)
            {
                return;
            }

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                BeginStroke();
                ApplyBrush(_brushPos);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && e.button == 0 && _strokeActive)
            {
                // Re-apply only after moving half a radius: keeps density predictable
                // and stops Plant stacking trees in one spot.
                Vector3 delta = _brushPos - _lastApplyPos;
                delta.y = 0f;
                if (delta.magnitude >= _brushRadius * 0.5f)
                {
                    ApplyBrush(_brushPos);
                }
                e.Use();
            }

            view.Repaint();
        }

        private void DrawBrush()
        {
            Handles.color = _mode == Mode.Plant ? new Color(0.3f, 1f, 0.3f, 0.9f)
                          : _mode == Mode.Erase ? new Color(1f, 0.3f, 0.3f, 0.9f)
                          : new Color(1f, 0.7f, 0.2f, 0.9f);

            Vector3 c = _brushPos + Vector3.up * 0.5f;
            Handles.DrawWireDisc(c, Vector3.up, _brushRadius);
            Handles.DrawWireDisc(c, Vector3.up, _brushRadius * 0.5f);
        }

        private bool RaycastTerrain(Ray ray, out Vector3 hit)
        {
            var collider = _terrain.GetComponent<TerrainCollider>();
            if (collider != null && collider.Raycast(ray, out RaycastHit h, float.MaxValue))
            {
                hit = h.point;
                return true;
            }

            // Missed the terrain (looking at the sea): fall back to the sea-level plane
            // so the brush still shows and Erase can clear shoreline props.
            hit = default;
            if (Mathf.Abs(ray.direction.y) < 1e-5f)
            {
                return false;
            }

            float t = -ray.origin.y / ray.direction.y;
            if (t < 0f)
            {
                return false;
            }

            hit = ray.GetPoint(t);
            return true;
        }

        private void BeginStroke()
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Vegetation Paint Stroke");
            _undoGroup = Undo.GetCurrentGroup();

            _strokeActive = true;
            _lastApplyPos = _brushPos;
        }

        private void EndStroke()
        {
            _strokeActive = false;
            Undo.CollapseUndoOperations(_undoGroup);
            EditorSceneManager.MarkSceneDirty(_propsRoot.gameObject.scene);
            Repaint();
        }

        private void ApplyBrush(Vector3 center)
        {
            if (_mode == Mode.Plant)
            {
                PlantAt(center);
            }
            else
            {
                RemoveAt(center, _mode == Mode.Erase ? 1f : _thinFraction);
            }

            _lastApplyPos = center;
        }

        private void PlantAt(Vector3 center)
        {
            float[] weights;
            GameObject[] prefabs = LoadPreset(_presetIndex, out weights);
            if (prefabs.Length == 0)
            {
                Debug.LogWarning($"Vegetation Painter: no prefabs resolved for preset " +
                                 $"'{kPresetNames[Mathf.Clamp(_presetIndex, 0, kPresetNames.Length - 1)]}' " +
                                 $"under {kPrefabRoot}. Nothing planted.");
                return;
            }

            CollectNearby(center);

            Vector3 tPos = _terrain.GetPosition();
            Vector3 size = _terrain.terrainData.size;
            float areaM2 = Mathf.PI * _brushRadius * _brushRadius;
            int attempts = Mathf.Max(1, Mathf.RoundToInt(_densityPerHectare * areaM2 / 10000f));

            for (int i = 0; i < attempts; i++)
            {
                Vector2 offset = Random.insideUnitCircle * _brushRadius;
                Vector3 p = center + new Vector3(offset.x, 0f, offset.y);

                float nx = (p.x - tPos.x) / size.x;
                float nz = (p.z - tPos.z) / size.z;
                if (nx < 0f || nx > 1f || nz < 0f || nz > 1f)
                {
                    continue;
                }

                float worldY = tPos.y + _terrain.SampleHeight(p);

                if (_respectRules)
                {
                    if (worldY < kMinHeight || worldY > kMaxHeight)
                    {
                        continue;
                    }

                    if (_terrain.terrainData.GetSteepness(nx, nz) > kMaxSteepnessDeg)
                    {
                        continue;
                    }
                }

                if (_minSpacing > 0f && TooCloseToExisting(p))
                {
                    continue;
                }

                GameObject prefab = prefabs[PickWeighted(weights)];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.SetParent(_propsRoot, false);
                go.transform.position = new Vector3(p.x, worldY, p.z);
                go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                go.transform.localScale = Vector3.one * Random.Range(0.85f, 1.3f);
                go.name = prefab.name;
                ConfigureProp(go, prefab);
                Undo.RegisterCreatedObjectUndo(go, "Plant Vegetation");

                // Keep spacing honest against props planted earlier in this same pass.
                _nearbyXZ.Add(new Vector2(p.x, p.z));
            }
        }

        /// <summary>
        /// Brings a freshly planted prop in line with the rest of the island's dressing.
        ///
        /// This existed only in IslandDressing, and the brush did not call it -- so every prop
        /// planted by hand arrived casting realtime shadows and with no static flags at all.
        /// Measured before the fix: 10,481 props, 10,481 of them shadow casters, 0 static.
        /// </summary>
        private static void ConfigureProp(GameObject instance, GameObject prefab)
        {
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                // Shadows off: this much foliage casting realtime shadows is the fastest way
                // to lose the frame budget (GDD 11.3).
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Occlusion only -- deliberately NOT BatchingStatic. Static batching is enabled in
            // Player Settings and takes precedence over GPU instancing, so marking these would
            // switch ~10k props off the instanced path AND duplicate their vertex data into
            // combined meshes. At roughly 18M triangles across the set that is a memory bill
            // this project cannot pay on a phone, to replace a batching path that is already
            // the better one for many copies of a few meshes.
            GameObjectUtility.SetStaticEditorFlags(instance,
                StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);

            AssignSceneryLayer(instance, prefab);
        }

        /// <summary>
        /// Puts a prop on the layer matching its size, which is what gives it a draw distance
        /// (SceneryCulling on the camera). Without this a prop sits on Default and renders at
        /// any range, however small on screen.
        /// </summary>
        private static void AssignSceneryLayer(GameObject instance, GameObject prefab)
        {
            // Measured on the PREFAB, not on the instance. Instances carry a random 0.85-1.3
            // scale, so measuring one puts a small-rolled fruit tree on the clutter layer and
            // a large-rolled one on the scenery layer -- the same tree type culling at 300m
            // and 1800m depending on its roll, which reads as random gaps in an orchard.
            int layer = MeasureHeight(prefab) >= EmberglideLayers.SceneryHeightSplit
                ? EmberglideLayers.SceneryLayer
                : EmberglideLayers.SceneryDetailLayer;

            if (layer < 0)
            {
                // Layers not created yet -- leave the prop on Default rather than on layer 0
                // by accident, and say so once rather than per prop.
                Debug.LogWarning("Scenery layers missing; run Emberglide/Phase 1/Ensure Layers. "
                                 + "Props will render at any distance until then.");
                return;
            }

            SetLayerRecursive(instance, layer);
        }

        /// <summary>Height of a prop at its authored scale, across every renderer it owns.</summary>
        private static float MeasureHeight(GameObject source)
        {
            Renderer[] renderers = source.GetComponentsInChildren<Renderer>(true);

            if (renderers.Length == 0)
            {
                return 0f;
            }

            Bounds bounds = renderers[0].bounds;

            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return bounds.size.y;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;

            foreach (Transform child in go.transform)
            {
                SetLayerRecursive(child.gameObject, layer);
            }
        }

        /// <summary>
        /// Snapshot the props the brush could collide with, once per application.
        /// </summary>
        private void CollectNearby(Vector3 center)
        {
            _nearbyXZ.Clear();

            if (_minSpacing <= 0f)
            {
                return;
            }

            float reach = _brushRadius + _minSpacing;
            float reach2 = reach * reach;

            foreach (Transform child in _propsRoot)
            {
                Vector3 p = child.position;
                float dx = p.x - center.x;
                float dz = p.z - center.z;

                if ((dx * dx) + (dz * dz) <= reach2)
                {
                    _nearbyXZ.Add(new Vector2(p.x, p.z));
                }
            }
        }

        private bool TooCloseToExisting(Vector3 p)
        {
            float min2 = _minSpacing * _minSpacing;
            var q = new Vector2(p.x, p.z);

            for (int i = 0; i < _nearbyXZ.Count; i++)
            {
                if ((_nearbyXZ[i] - q).sqrMagnitude < min2)
                {
                    return true;
                }
            }

            return false;
        }

        private void RemoveAt(Vector3 center, float fraction)
        {
            float r2 = _brushRadius * _brushRadius;
            var doomed = new List<GameObject>();

            foreach (Transform child in _propsRoot)
            {
                Vector3 d = child.position - center;
                d.y = 0f;
                if (d.sqrMagnitude > r2 || !MatchesCategory(child.name) || Random.value >= fraction)
                {
                    continue;
                }

                doomed.Add(child.gameObject);
            }

            foreach (GameObject go in doomed)
            {
                Undo.DestroyObjectImmediate(go);
            }
        }

        private bool MatchesCategory(string n)
        {
            switch (_category)
            {
                case Category.Trees:
                    return n.Contains("_Tree_");
                case Category.ShrubsAndGround:
                    return n.Contains("_Shrub_") || n.Contains("_Grass_") ||
                           n.Contains("_Poppy_") || n.Contains("_Mushroom_");
                case Category.Rocks:
                    return n.Contains("_Rock_");
                default:
                    return true;
            }
        }

        private static int PickWeighted(float[] weights)
        {
            float roll = Random.value;
            float acc = 0f;

            for (int i = 0; i < weights.Length; i++)
            {
                acc += weights[i];
                if (roll <= acc)
                {
                    return i;
                }
            }

            return weights.Length - 1;
        }

        private static GameObject[] LoadPreset(int index, out float[] weights)
        {
            Species[] species = kPresets[Mathf.Clamp(index, 0, kPresets.Length - 1)];
            var prefabs = new List<GameObject>();
            var w = new List<float>();

            float total = 0f;

            foreach (Species s in species)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(kPrefabRoot + "/" + s.Path + ".prefab");
                if (prefab == null)
                {
                    Debug.LogWarning($"Vegetation Painter: missing prefab {kPrefabRoot}/{s.Path}.prefab " +
                                     "- dropping it from the mix.");
                    continue;
                }

                prefabs.Add(prefab);
                w.Add(s.Weight);
                total += s.Weight;
            }

            // Renormalise. Dropping a species left the remainder summing to < 1, which made
            // PickWeighted fall through to its last-index fallback far more often than the
            // weights say it should.
            if (total > 0f)
            {
                for (int i = 0; i < w.Count; i++)
                {
                    w[i] /= total;
                }
            }

            weights = w.ToArray();
            return prefabs.ToArray();
        }
    }
}
