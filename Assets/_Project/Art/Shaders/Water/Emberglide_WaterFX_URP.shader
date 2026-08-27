// URP port of the WaterFX pack's "WaterFX" surface shader.
//
// All three of the original's layers are preserved -- Voronoi caustics, the depth-faded
// volumetric tint, and the fresnel surface with foam -- but they are composited inside ONE pass
// rather than drawn as three.
//
// WHY ONE PASS, when the original had three
//
//   The original tags every pass "LightMode"="Always". The Built-in renderer executes every
//   Always pass in order, which is how the three layers stacked up. URP does not work that way:
//   its DrawObjectsPass resolves a LightMode tag to a SINGLE pass per renderer, so three passes
//   sharing one tag means passes 2 and 3 are silently dropped. Measured directly -- with all
//   three tagged UniversalForward, a debug colour in pass 3 produced 0 lit pixels out of 129600.
//
//   URP only exposes two tags a transparent object can use at once (UniversalForward and
//   SRPDefaultUnlit), which is still one short of three. So the layers are composited in the
//   fragment shader instead, in the original's order, against the opaque scene colour.
//
//   This turns out to be MORE faithful, not less. The original's second GrabPass ("_RefractionTex")
//   re-grabbed the screen after the two underwater layers had drawn, so surface refraction saw
//   them. URP's _CameraOpaqueTexture is a single copy taken before all transparents and cannot
//   reproduce that -- but compositing in one pass can, because the underwater layers are already
//   accumulated by the time the surface reads them.
//
//   Other substitutions: UnityCG/Lighting/AutoLight -> URP's Core/Lighting; _WorldSpaceLightPos0
//   and _LightColor0 -> GetMainLight(); ShadeSH9 -> SampleSH(); SHADOW_ATTENUATION -> a shadow
//   coord lookup; GrabPass -> SampleSceneColor(); Tessellation.cginc -> the edge-length
//   tessellation reimplemented below.
//
// REQUIREMENTS -- this shader cannot work without both of these on the active URP asset:
//   * Opaque Texture  (refraction, caustics)
//   * Depth Texture   (shore fade, foam fade, volumetric depth)
// Both are ON in PC_RPAsset. Both are OFF in Mobile_RPAsset, and the build target is Android.
Shader "Emberglide/WaterFX URP"
{
    Properties
    {
        _Tess        ("Tessellation", Range(1, 64))                 = 4
        _InvFade     ("Edge Fade Factor", Range(1, 3))              = 1.0
        _InvFade2    ("Depth Fade Factor", Range(0.001, 2))         = 1.0
        _InvFade3    ("Light Refract Scale", Range(0.001, 0.2))     = 0.09
        _InvFade4    ("Light Refract Depth Fade", Range(0.001, 2))  = 1.0
        _InvFade6    ("Light Refract Visibility", Range(0.001, 2))  = 0.09
        _InvFade7    ("Light Refract Cell Size", Range(1, 1000))    = 500
        _InvFade8    ("Light Refract Cell Speed", Range(0.001, 2))  = 0.5
        _InvFade5    ("Foam Fade", Range(0.001, 4))                 = 1.0
        _WaveScale   ("Wave scale", Range(0.001, 8))               = 0.5
        _WaveDisp    ("Wave Disp scale", Range(0.002, 4))           = 0.01
        _ReflDistort ("Reflection distort", Range(0, 1.5))          = 0.44
        _RefrDistort ("Refraction distort", Range(0, 1.5))          = 0.40

        _TintColor   ("Depth Color", Color)                         = (0.5, 0.5, 0.5, 0.5)
        _RefrColor   ("Refraction color", Color)                    = (0.34, 0.85, 0.92, 1)

        _Fresnel     ("Fresnel (A)", 2D)                            = "gray" {}
        _Fome        ("Foam (A)", 2D)                               = "black" {}
        _BumpMap     ("Normalmap", 2D)                              = "bump" {}
        _Disp        ("Heightmap", 2D)                              = "black" {}
        _ReflectionTex ("RealTime Reflection", 2D)                  = "black" {}
        _Cube        ("Reflection Map", Cube)                       = "" {}

        [Toggle(_PROBE_REFLECTION)]
        _ProbeReflection ("Reflect scene probe instead of _Cube", Float) = 0

        _DetailDistance ("Wave detail distance (m)", Range(20, 2000)) = 300
        _DeepFade       ("Deep water fade", Range(0, 1))              = 0.05
        _DebugMode      ("Debug (0 off,1 refl,2 fresnel,3 refr,4 bump,5 depthGap)", Range(0,5)) = 0

        WaveSpeed    ("Wave speed (map1 x,y; map2 x,y)", Vector)    = (19, 9, -16, -7)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "WaterMode"      = "Refractive"
            "Queue"          = "Transparent"
            "RenderType"     = "Transparent"
        }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }

            // The three layers are blended against the scene inside the shader, so what leaves
            // the fragment is already the finished pixel. Alpha-blending it a second time here
            // would apply the fade twice.
            Blend Off
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex   tessvert
            #pragma hull     hull
            #pragma domain   domain
            #pragma fragment frag
            #pragma target   4.6
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile _ RealTimeReflection
            #pragma shader_feature_local _PROBE_REFLECTION

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_BumpMap);       SAMPLER(sampler_BumpMap);
            TEXTURE2D(_Disp);          SAMPLER(sampler_Disp);
            TEXTURE2D(_Fresnel);       SAMPLER(sampler_Fresnel);
            TEXTURE2D(_Fome);          SAMPLER(sampler_Fome);
            TEXTURE2D(_ReflectionTex); SAMPLER(sampler_ReflectionTex);
            TEXTURECUBE(_Cube);        SAMPLER(sampler_Cube);

            CBUFFER_START(UnityPerMaterial)
                float4 _TintColor;
                float4 _RefrColor;
                float4 _WaveScale4;
                float4 _WaveOffset;
                float  _Tess;
                float  _InvFade;
                float  _InvFade2;
                float  _InvFade3;
                float  _InvFade4;
                float  _InvFade5;
                float  _InvFade6;
                float  _InvFade7;
                float  _InvFade8;
                float  _WaveScale;
                float  _WaveDisp;
                float  _ReflDistort;
                float  _RefrDistort;
                float  _DetailDistance;
                float  _DeepFade;
                float  _DebugMode;
                float4 WaveSpeed;
            CBUFFER_END

            // Water.cs writes _WaveScale4 / _WaveOffset every frame -- but its Update() returns
            // early when nothing is tagged "Player", leaving _WaveScale4 at (0,0,0,0), which
            // collapses every wave UV. Derive what the script would have written instead of
            // depending on it having run.
            float4 WaveScale4()
            {
                float4 s = _WaveScale4;
                if (dot(s, s) <= 0)
                {
                    s = float4(_WaveScale, _WaveScale, _WaveScale * 0.4, _WaveScale * 0.45);
                }
                return s;
            }

            // Water.cs also scrolls the waves by writing _WaveOffset each frame, and it stops
            // at the same early-out as _WaveScale4. Without it the ocean is frozen. Reproduce
            // the script's own formula from _Time so the surface animates on its own:
            //   offset = IEEERemainder(WaveSpeed * waveScale4 * (t / 20), 1)
            // frac() differs from IEEERemainder only by a half-tile phase shift, which is
            // invisible on a tiling normal map.
            float4 WaveOffset()
            {
                float4 o = _WaveOffset;
                if (dot(o, o) <= 0)
                {
                    float4 ws = WaveScale4();
                    float  t  = _Time.y / 20.0;
                    float4 sp = dot(WaveSpeed, WaveSpeed) > 0 ? WaveSpeed : float4(19, 9, -16, -7);
                    o = frac(sp * ws * t);
                }
                return o;
            }

            float SceneEyeDepth(float2 screenUV)
            {
                return LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
            }

            float2 random2(float2 p)
            {
                return frac(sin(float2(dot(p, float2(127.1, 311.7)),
                                       dot(p, float2(269.5, 183.3)))) * 43758.5453);
            }

            struct VertexInput
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 texcoord0  : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct VertexOutput
            {
                float4 positionCS : SV_POSITION;
                float4 ref        : TEXCOORD0;
                float2 bumpuv0    : TEXCOORD1;
                float2 bumpuv1    : TEXCOORD2;
                float2 Fomeuv0    : TEXCOORD3;
                float2 Fomeuv1    : TEXCOORD4;
                float3 viewDirOS  : TEXCOORD5;
                float3 viewDirWS  : TEXCOORD6;
                float3 normalWS   : TEXCOORD7;
                float  eyeDepth   : TEXCOORD8;
                float3 diff       : TEXCOORD9;
                float3 ambient    : TEXCOORD10;
                float4 shadowCoord: TEXCOORD11;
                float4 color      : TEXCOORD12;
                float  fogFactor  : TEXCOORD13;
            };

            VertexOutput vert(VertexInput v)
            {
                VertexOutput o = (VertexOutput)0;

                float4 ws    = WaveScale4();
                float4 wo    = WaveOffset();
                float4 temp  = v.positionOS.xzxz * ws   + wo;
                float4 temp2 = v.positionOS.xzxz * 15.0 + wo * 10.0;

                o.bumpuv0 = temp.xy;
                o.bumpuv1 = temp.wz;
                o.Fomeuv0 = temp2.xy;
                o.Fomeuv1 = temp2.wz;

                float bump1 = SAMPLE_TEXTURE2D_LOD(_Disp, sampler_Disp, o.bumpuv0, 0).r;
                float bump2 = SAMPLE_TEXTURE2D_LOD(_Disp, sampler_Disp, o.bumpuv1, 0).r;
                float bump  = (bump1 + bump2) * 0.5;

                float3 positionOS = v.positionOS.xyz;
                positionOS.y = v.normalOS.y * _WaveDisp * bump;

                VertexPositionInputs vpi = GetVertexPositionInputs(positionOS);
                o.positionCS  = vpi.positionCS;
                o.ref         = vpi.positionNDC;
                o.eyeDepth    = -TransformWorldToView(vpi.positionWS).z;
                o.shadowCoord = GetShadowCoord(vpi);

                o.viewDirOS.xzy = TransformWorldToObject(GetCameraPositionWS()) - positionOS;
                o.viewDirWS     = vpi.positionWS - GetCameraPositionWS();
                o.normalWS      = TransformObjectToWorldNormal(v.normalOS);

                Light mainLight = GetMainLight();
                o.diff    = max(0, dot(o.normalWS, mainLight.direction)) * mainLight.color;
                o.ambient = SampleSH(o.normalWS);

                o.color     = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // ---- Tessellation ---------------------------------------------------------------
            // Tessellation.cginc is Built-in only, so UnityEdgeLengthBasedTess is reimplemented:
            // edge length projected to screen space, divided by _Tess. Clamped to 64, the
            // hardware maximum.
            struct TessVertex
            {
                float4 positionOS : INTERNALTESSPOS;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 texcoord0  : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct OutputPatchConstant
            {
                float edge[3] : SV_TessFactor;
                float inside  : SV_InsideTessFactor;
            };

            TessVertex tessvert(VertexInput v)
            {
                TessVertex o;
                o.positionOS = v.positionOS;
                o.normalOS   = v.normalOS;
                o.tangentOS  = v.tangentOS;
                o.texcoord0  = v.texcoord0;
                o.color      = v.color;
                return o;
            }

            float EdgeTessFactor(float3 wp0, float3 wp1, float edgeLen)
            {
                float len = distance(wp0, wp1);
                float3 mid = (wp0 + wp1) * 0.5;
                float viewDist = max(distance(mid, GetCameraPositionWS()), 0.0001);
                return clamp(len * _ScreenParams.y / (edgeLen * viewDist), 1.0, 64.0);
            }

            OutputPatchConstant hullconst(InputPatch<TessVertex, 3> v)
            {
                OutputPatchConstant o;
                float3 w0 = TransformObjectToWorld(v[0].positionOS.xyz);
                float3 w1 = TransformObjectToWorld(v[1].positionOS.xyz);
                float3 w2 = TransformObjectToWorld(v[2].positionOS.xyz);

                o.edge[0] = EdgeTessFactor(w1, w2, _Tess);
                o.edge[1] = EdgeTessFactor(w2, w0, _Tess);
                o.edge[2] = EdgeTessFactor(w0, w1, _Tess);
                o.inside  = (o.edge[0] + o.edge[1] + o.edge[2]) / 3.0;
                return o;
            }

            [domain("tri")]
            [partitioning("fractional_odd")]
            [outputtopology("triangle_cw")]
            [patchconstantfunc("hullconst")]
            [outputcontrolpoints(3)]
            TessVertex hull(InputPatch<TessVertex, 3> v, uint id : SV_OutputControlPointID)
            {
                return v[id];
            }

            [domain("tri")]
            VertexOutput domain(OutputPatchConstant tessFactors,
                                const OutputPatch<TessVertex, 3> vi,
                                float3 bary : SV_DomainLocation)
            {
                VertexInput v = (VertexInput)0;
                v.positionOS = vi[0].positionOS * bary.x + vi[1].positionOS * bary.y + vi[2].positionOS * bary.z;
                v.normalOS   = vi[0].normalOS   * bary.x + vi[1].normalOS   * bary.y + vi[2].normalOS   * bary.z;
                v.tangentOS  = vi[0].tangentOS  * bary.x + vi[1].tangentOS  * bary.y + vi[2].tangentOS  * bary.z;
                v.texcoord0  = vi[0].texcoord0  * bary.x + vi[1].texcoord0  * bary.y + vi[2].texcoord0  * bary.z;
                v.color      = vi[0].color      * bary.x + vi[1].color      * bary.y + vi[2].color      * bary.z;
                return vert(v);
            }

            half4 frag(VertexOutput i) : SV_Target
            {
                float2 screenUV = i.ref.xy / max(i.ref.w, 1e-5);
                float  sceneZ   = SceneEyeDepth(screenUV);
                float  partZ    = i.eyeDepth;
                float  depthGap = sceneZ - partZ;

                float3 lighting = i.diff + i.ambient;

                // The opaque scene -- what both of the original's GrabPasses were grabbing.
                float3 acc = SampleSceneColor(screenUV);

                // ---- LAYER 1: Voronoi caustics -------------------------------------------
                {
                    float fade  = 1 - saturate(_InvFade3 * depthGap / 1.5);
                    float fade2 = 1 - saturate(_InvFade4 * depthGap / 1.5);

                    float4 ws = WaveScale4();
                    float2 st  = i.bumpuv0 * ws.xy * _InvFade7 * fade;
                    float2 st2 = i.bumpuv1 * ws.xy * _InvFade7 * fade;

                    float2 i_st  = floor(st),  f_st  = frac(st);
                    float2 i_st2 = floor(st2), f_st2 = frac(st2);

                    float m_dist = 2.5, m_dist2 = 2.5;

                    [unroll]
                    for (int y = -1; y <= 1; y++)
                    {
                        [unroll]
                        for (int x = -1; x <= 1; x++)
                        {
                            float2 neighbor = float2(x, y);
                            float2 oint  = random2(i_st  + neighbor);
                            float2 oint2 = random2(i_st2 + neighbor);

                            // _Time.y -- _Time is a float4 and would truncate here.
                            oint  = 0.5 + 0.5 * sin(_Time.y * 100 * _InvFade8 + 6.2831 * oint);
                            oint2 = 0.5 + 0.5 * sin(_Time.y * 100 * _InvFade8 + 6.2831 * oint2);

                            m_dist  = min(m_dist,  length(neighbor + oint  - f_st));
                            m_dist2 = min(m_dist2, length(neighbor + oint2 - f_st2));
                        }
                    }

                    float caustic = (m_dist + m_dist2) * _InvFade6 * fade2;
                    acc = lerp(acc, acc * caustic * lighting, saturate(caustic));
                }

                // ---- LAYER 2: volumetric depth tint --------------------------------------
                {
                    float fade = saturate(_InvFade2 * depthGap / 1.5);

                #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    half shadow = MainLightRealtimeShadow(i.shadowCoord);
                #else
                    half shadow = 1;
                #endif

                    float3 lit  = i.diff * shadow + i.ambient;
                    float4 tint = _TintColor * i.color;
                    acc = lerp(acc, tint.rgb * lit, saturate(tint.a * fade));
                }

                // ---- LAYER 3: the surface ------------------------------------------------
                half3 bump1 = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.bumpuv0));
                half3 bump2 = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.bumpuv1));
                half3 bump  = (bump1 + bump2) * 0.5;

                // Flatten the wave normal with distance. On a 6 km ocean the normal map tiles
                // far below one texel per pixel out at the horizon, and the per-frame aliasing
                // that produces reads as a band of crawling static. Fading toward flat is what
                // keeps distant water calm instead of boiling.
                half detail = saturate(1.0 - partZ / max(_DetailDistance, 1.0));
                bump = lerp(half3(0, 0, 1), bump, detail);

                half4 EdgeFome = (SAMPLE_TEXTURE2D(_Fome, sampler_Fome, i.Fomeuv0)
                                + SAMPLE_TEXTURE2D(_Fome, sampler_Fome, i.Fomeuv1)) * 0.5;

                float Fomefade = saturate(_InvFade5 * depthGap);
                float fade     = saturate(_InvFade  * depthGap);

                // The original offset the grab UV BEFORE the projective divide
                // (uv.xy -= bump * _RefrDistort, then tex2Dproj), so the on-screen displacement
                // scales with 1/w and shrinks with distance. Dividing here reproduces that
                // exactly; offsetting the already-divided screenUV would not.
                float  invW   = 1.0 / max(i.ref.w, 1e-5);
                float2 uvRefr = (i.ref.xy - bump.xy * _RefrDistort) * invW;
                half3  refr   = SampleSceneColor(uvRefr) * _RefrColor.rgb;

                // Past the island shelf there is no seabed, so the opaque texture under the
                // water is sky -- refracting it turns open ocean into a pale mirror of the
                // horizon. Where the gap to whatever is behind grows large, fall through to the
                // deep colour instead. The original never hit this because its pond always had
                // a bottom within a few metres.
                refr = lerp(refr, _TintColor.rgb, saturate(depthGap * _DeepFade));

                float2 uvRefl = (i.ref.xy + bump.xy * _ReflDistort) * invW;

                // bump is TANGENT space. On a horizontal water plane tangent +Z is world +Y, so
                // its xy must go into world xz -- perturbing the world normal with the raw
                // tangent vector tilts the surface sideways and aims the reflection at the
                // horizon no matter which way you look.
                float3 perturbedN = normalize(i.normalWS + float3(bump.x, 0, bump.y) * _ReflDistort);
                float3 reflectedDir = reflect(normalize(i.viewDirWS), perturbedN);

            #if defined(_PROBE_REFLECTION)
                // The scene's own reflection probe / skybox, per GDD 11.3. The pack's bundled
                // _Cube is a desert sky and streaks tan across an island ocean.
                // positionWS, reconstructed -- viewDirWS is (positionWS - cameraPos).
                float3 positionWS = i.viewDirWS + GetCameraPositionWS();
                half3 refl = GlossyEnvironmentReflection(reflectedDir, positionWS, 0.02h, 1.0h, float2(0.0, 0.0));
            #elif defined(RealTimeReflection)
                half3 refl = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, uvRefl).rgb;
            #else
                half3 refl = SAMPLE_TEXTURECUBE(_Cube, sampler_Cube, reflectedDir).rgb;
            #endif

                half fresnelFac = dot(normalize(i.viewDirOS), bump);
                half fresnel = SAMPLE_TEXTURE2D(_Fresnel, sampler_Fresnel,
                                                float2(fresnelFac, fresnelFac)).a;

                half3 surface = lerp(refr, refl, fresnel);
                half3 shallow = refr + (1 - EdgeFome.rgb * 1.5);
                half3 water   = lerp(shallow, surface, fade);

                acc = lerp(acc, water, saturate(Fomefade));

                if (_DebugMode > 0.5)
                {
                    if (_DebugMode < 1.5) return half4(refl, 1);
                    if (_DebugMode < 2.5) return half4(fresnel.xxx, 1);
                    if (_DebugMode < 3.5) return half4(refr, 1);
                    if (_DebugMode < 4.5) return half4(bump * 0.5 + 0.5, 1);
                    return half4(saturate(depthGap / 200.0).xxx, 1);
                }

                acc = MixFog(acc, i.fogFactor);
                return half4(acc, 1);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Unlit"
}
