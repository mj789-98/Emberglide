using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Shared textures and materials for the Phase 3 placeholder VFX (GDD 12.3).
    ///
    /// Centralised because the additive-particle setup below has a trap in it that every
    /// caller was falling into independently. Setting only `_Surface` and `_Blend` looks like
    /// it configures a transparent URP material and does not: those two floats are inputs the
    /// MATERIAL INSPECTOR reads before it writes `_SrcBlend`, `_DstBlend`, `_ZWrite` and the
    /// surface keyword, and nothing runs the inspector on a material built in code. The result
    /// is a fully opaque particle that writes depth -- which is why the first pass at fire and
    /// roar rendered as flat solid squares punching holes in the scene.
    ///
    /// Assets are saved to disk rather than created in memory. A material assigned to a scene
    /// renderer without being an asset gets embedded invisibly in the .unity file, where it
    /// cannot be inspected, shared, or replaced when Phase 7 does the real art.
    /// </summary>
    public static class PlaceholderArt
    {
        private const string kFolder = "Assets/_Project/Art/Materials/Placeholder";

        /// <summary>Soft round dot. The default particle quad is a hard-edged square, which is most of why untextured particles read as debris rather than as fire or air.</summary>
        public static Texture2D SoftDot()
        {
            return GetTexture("Placeholder_SoftDot", 64, (u, v) =>
            {
                float d = Mathf.Sqrt(((u - 0.5f) * (u - 0.5f)) + ((v - 0.5f) * (v - 0.5f))) * 2f;
                return Mathf.Clamp01(1f - (d * d));
            });
        }

        /// <summary>
        /// A water droplet: a small bright core with a fast falloff and a thin rim.
        ///
        /// <see cref="SoftDot"/> falls off as 1-d², which spreads brightness across the whole
        /// quad — correct for fire and air, and the reason a splash built from it reads as a
        /// puff of cloud. Water is specular and near-opaque at its centre: it needs a hard
        /// middle and almost nothing around it.
        /// </summary>
        public static Texture2D Droplet()
        {
            return GetTexture("Placeholder_Droplet", 64, (u, v) =>
            {
                float d = Mathf.Sqrt(((u - 0.5f) * (u - 0.5f)) + ((v - 0.5f) * (v - 0.5f))) * 2f;
                float core = 1f - Ramp(0.28f, 0.62f, d);
                float rim = (1f - Ramp(0.5f, 1f, d)) * 0.28f;
                return Mathf.Clamp01(core + rim);
            });
        }

        /// <summary>
        /// GLSL-style smoothstep: 0 below <paramref name="edge0"/>, 1 above
        /// <paramref name="edge1"/>, smooth between.
        ///
        /// NOT Mathf.SmoothStep, which is a different function with a confusingly similar
        /// signature — it interpolates BETWEEN its first two arguments, so SmoothStep(0.28,
        /// 0.62, 0) returns 0.28 rather than 0. Used as an edge function it never reaches
        /// either extreme: the first droplet texture came out with alpha 219 at its centre and
        /// 97 in its corners, a near-flat wash that drew the particle quad as a visible
        /// rectangle instead of a droplet.
        /// </summary>
        private static float Ramp(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
            return t * t * (3f - (2f * t));
        }

        /// <summary>Hollow annulus for a shockwave. Bright at the rim, empty in the middle so it reads as an expanding edge rather than a growing blob.</summary>
        public static Texture2D Ring()
        {
            return GetTexture("Placeholder_Ring", 128, (u, v) =>
            {
                float d = Mathf.Sqrt(((u - 0.5f) * (u - 0.5f)) + ((v - 0.5f) * (v - 0.5f))) * 2f;
                float band = 1f - Mathf.Clamp01(Mathf.Abs(d - 0.82f) / 0.16f);
                return band * band * Mathf.Clamp01(1f - d);
            });
        }

        /// <summary>
        /// `_Blend` on the URP particle shaders is an ENUM, not a boolean: 0 Alpha,
        /// 1 Premultiply, 2 Additive, 3 Multiply. Passing 1 for "yes, blend" produces a
        /// premultiplied material — measured as src=One dst=OneMinusSrcAlpha — which never
        /// glows, and is why the first pass at fire looked dull rather than hot.
        /// </summary>
        public const float BlendAlpha = 0f;

        /// <summary>
        /// One / OneMinusSrcAlpha. Darker and richer than additive because the destination is
        /// attenuated by the particle's alpha instead of only being added to — overlapping
        /// billboards deepen toward the texture's own colour rather than racing to white.
        /// </summary>
        public const float BlendPremultiply = 1f;

        public const float BlendAdditive = 2f;

        /// <summary>
        /// An annulus saved as a real Sprite asset, for uGUI ring gauges.
        ///
        /// Written as a PNG and imported through the TextureImporter rather than saved as a
        /// bare Texture2D .asset, because <c>Image</c> needs a Sprite and only the importer
        /// produces one. Everything else here stays a Texture2D because particle materials
        /// take textures directly.
        /// </summary>
        public static Sprite RingSprite(string name, float innerRadius, float outerRadius, int size = 256)
        {
            string path = $"{kFolder}/{name}.png";
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);

            if (existing != null)
            {
                return existing;
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];

            // Edges feathered over roughly a pixel. A hard cut aliases badly on a curve, and
            // this ring lands at maybe 110 px on a phone, where the stair-stepping shows.
            float feather = 3f / size;

            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;

                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float d = Mathf.Sqrt(((u - 0.5f) * (u - 0.5f)) + ((v - 0.5f) * (v - 0.5f))) * 2f;

                    float inside = Ramp(innerRadius - feather, innerRadius + feather, d);
                    float outside = 1f - Ramp(outerRadius - feather, outerRadius + feather, d);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(inside * outside) * 255f);

                    pixels[(y * size) + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            Directory.CreateDirectory(kFolder);
            File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;   // UI is drawn at one size; mips only blur it
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Unlit particle material, reconfigured on every call so an asset left over from an earlier build cannot keep stale blend state.</summary>
        public static Material ParticleAdditive(string name, Texture2D texture)
        {
            return Particle(name, texture, BlendAdditive);
        }

        /// <summary>Unlit particle material on the given URP blend mode (see the Blend* constants).</summary>
        public static Material Particle(string name, Texture2D texture, float blend)
        {
            string path = $"{kFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = mat == null;

            if (isNew)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

                if (shader == null)
                {
                    Debug.LogError("[PlaceholderArt] URP particle shader not found.");
                    return null;
                }

                mat = new Material(shader) { name = name };
            }

            ResolveBlend(blend, out BlendMode src, out BlendMode dst);

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", blend);
            mat.SetFloat("_SrcBlend", (float)src);
            mat.SetFloat("_DstBlend", (float)dst);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.SetShaderPassEnabled("ShadowCaster", false);
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", texture);

            if (isNew)
            {
                Directory.CreateDirectory(kFolder);
                AssetDatabase.CreateAsset(mat, path);
            }

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();

            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        /// <summary>The src/dst pair URP's own material inspector would write for a given _Blend.</summary>
        private static void ResolveBlend(float blend, out BlendMode src, out BlendMode dst)
        {
            switch (Mathf.RoundToInt(blend))
            {
                case 1:   // premultiply
                    src = BlendMode.One;
                    dst = BlendMode.OneMinusSrcAlpha;
                    break;
                case 2:   // additive
                    src = BlendMode.SrcAlpha;
                    dst = BlendMode.One;
                    break;
                case 3:   // multiply
                    src = BlendMode.DstColor;
                    dst = BlendMode.Zero;
                    break;
                default:  // alpha
                    src = BlendMode.SrcAlpha;
                    dst = BlendMode.OneMinusSrcAlpha;
                    break;
            }
        }

        /// <summary>
        /// A particle-shader copy of a material that was authored on a NON-particle shader.
        ///
        /// Imported packs routinely ship flame materials on plain "URP/Unlit". That shader has
        /// no particle support, so it ignores the UV streams a ParticleSystem feeds it — and a
        /// system using texture-sheet animation then samples the WHOLE sprite sheet onto every
        /// quad instead of one frame. The visible symptom is square particles: you are looking
        /// at the entire 10x5 sheet crushed into each billboard.
        ///
        /// Copied into our own folder rather than fixed in place. The vendor material is an
        /// asset-store file that a reimport would overwrite, and editing packages we do not own
        /// makes the change invisible to anyone reading this project's art.
        /// </summary>
        public static Material ParticleCopy(Material source, string name)
        {
            if (source == null)
            {
                return null;
            }

            Texture texture = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : null;
            texture ??= source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;

            // KEEP THE SOURCE'S BLEND MODE. The point of this copy is the shader family, not the
            // look: swapping Malbers' premultiplied flame to additive fixed nothing and lost the
            // darker, deeper fire the premultiply gives, because additive can only brighten what
            // is behind it and saturates toward white wherever billboards overlap.
            float blend = source.HasProperty("_Blend") ? source.GetFloat("_Blend") : BlendAdditive;

            Material mat = Particle(name, texture as Texture2D, blend);

            if (mat != null && source.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", source.GetColor("_BaseColor"));
                EditorUtility.SetDirty(mat);
                AssetDatabase.SaveAssets();
            }

            return mat;
        }

        /// <summary>Opaque lit material for placeholder props.</summary>
        public static Material Lit(string name, Color colour, float smoothness = 0.15f)
        {
            string path = $"{kFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (existing != null)
            {
                return existing;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");

            if (shader == null)
            {
                Debug.LogError("[PlaceholderArt] URP/Lit not found.");
                return null;
            }

            var mat = new Material(shader) { name = name };
            mat.SetColor("_BaseColor", colour);
            mat.SetFloat("_Smoothness", smoothness);

            Directory.CreateDirectory(kFolder);
            AssetDatabase.CreateAsset(mat, path);
            AssetDatabase.SaveAssets();

            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        /// <summary>White RGB with the alpha painted by <paramref name="alpha"/> over normalised UVs.</summary>
        private static Texture2D GetTexture(string name, int size, System.Func<float, float, float> alpha)
        {
            string path = $"{kFolder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            if (existing != null)
            {
                return existing;
            }

            // NO MIPMAPS. A particle texture is drawn at a handful of pixels most of the time,
            // which selects a high mip — and by mip 3 or 4 a small bright shape on a clear
            // background has averaged into a dim uniform block covering the whole quad. The
            // visible result is a translucent RECTANGLE instead of a droplet, whatever shape
            // was painted at level 0. Measured on the first version: corner alpha came back 97
            // out of 255 where the generator writes 0.
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;

                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha(u, v)) * 255f);
                    pixels[(y * size) + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            Directory.CreateDirectory(kFolder);
            AssetDatabase.CreateAsset(tex, path);
            AssetDatabase.SaveAssets();

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
