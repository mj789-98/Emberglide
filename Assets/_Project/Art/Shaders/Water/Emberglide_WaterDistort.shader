// URP port of the WaterFX pack's "WaterRipple" and "Splash" shaders, which are the same shader
// twice -- Splash is WaterRipple with the vertex displacement line commented out. One shader with
// a _Displacement amount covers both, so there is one thing to maintain instead of two.
//
// WHY A PORT WAS NEEDED, not a material fix:
//
//   1. Both originals tag their pass "LightMode"="Always". That is a Built-in Render Pipeline
//      tag; URP's forward renderer matches only UniversalForward / UniversalForwardOnly /
//      SRPDefaultUnlit. An unmatched pass is never drawn, and the object renders magenta.
//
//   2. Both read the screen through GrabPass. GrabPass does not exist in URP at all -- it is not
//      deprecated, it is absent. URP's replacement is _CameraOpaqueTexture, which is a single
//      shared copy taken once per frame rather than GrabPass's copy-per-object.
//
// THE MOBILE CAVEAT, which decides the default:
//
//   _CameraOpaqueTexture is a per-pipeline-asset opt-in, and it is currently OFF in
//   Mobile_RPAsset (ON only in PC_RPAsset). The build target is Android, so on the tier that
//   actually ships there is no screen copy to refract. Sampling it anyway returns black, which
//   would trade a magenta splash for a black one.
//
//   So refraction is a keyword, and the fallback is not a blank: it shades the splash from the
//   normal map as a bright rim instead. That reads as churned water without needing a screen
//   copy, and it is what the mobile tier will actually run. Turn _Refraction on for the PC tier
//   or if Mobile_RPAsset ever enables the opaque texture.
Shader "Emberglide/Water Distort"
{
    Properties
    {
        _BumpMap         ("Normal Map", 2D)                  = "bump" {}
        _HMap            ("Displacement Map", 2D)            = "black" {}
        _BumpAmt         ("Distortion", Range(0, 128))       = 10
        _Displacement    ("Vertex Displacement", Range(0, 1)) = 0

        [Toggle(_REFRACTION_ON)]
        _Refraction      ("Refract Camera Opaque Texture", Float) = 0

        _Tint            ("Tint", Color)                     = (0.82, 0.93, 1.0, 1.0)
        _RimStrength     ("Rim Strength (no-refraction path)", Range(0, 4)) = 1.6
        _Opacity         ("Opacity", Range(0, 1))            = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"  = "UniversalPipeline"
            "Queue"           = "Transparent"
            "RenderType"      = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardDistort"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma shader_feature_local _REFRACTION_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #if defined(_REFRACTION_ON)
                // Declares _CameraOpaqueTexture and SampleSceneColor(). Including it only under
                // the keyword keeps the mobile variant from carrying a texture it cannot bind.
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uvBump     : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);
            TEXTURE2D(_HMap);
            SAMPLER(sampler_HMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BumpMap_ST;
                float4 _HMap_ST;
                half4  _Tint;
                half   _BumpAmt;
                half   _Displacement;
                half   _RimStrength;
                half   _Opacity;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                OUT.uvBump = TRANSFORM_TEX(IN.uv, _BumpMap);

                // The original wrote the height straight into vertex.y, which only works because
                // the mesh is a flat plane lying in XZ. Kept, but scaled by _Displacement so the
                // splash variant (which had this line commented out) is the same shader at 0.
                float3 positionOS = IN.positionOS.xyz;
                if (_Displacement > 0.0)
                {
                    half height = SAMPLE_TEXTURE2D_LOD(_HMap, sampler_HMap, OUT.uvBump, 0).r;
                    positionOS.y = height * (_BumpAmt / 40.0) * _Displacement;
                }

                OUT.positionCS = TransformObjectToHClip(positionOS);
                OUT.screenPos  = ComputeScreenPos(OUT.positionCS);
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uvBump));
                half4 col;

            #if defined(_REFRACTION_ON)
                // GrabPass's replacement. The original offset the grab UV in clip space and
                // scaled by w; ComputeScreenPos already carries the same perspective divide, so
                // the offset is applied to the normalised screen UV instead.
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);

                // _BumpAmt was authored against raw clip-space units (range up to 128). Screen UV
                // is 0..1, so the same slider has to be brought into that space or a value of 10
                // would displace the sample ten full screens.
                float2 offset = -normalTS.rg * _BumpAmt * 0.005;

                col.rgb = SampleSceneColor(screenUV + offset) * _Tint.rgb;
                col.a   = _Opacity * _Tint.a;
            #else
                // No screen copy available. Shade from the normal map instead: the steeper the
                // perturbation, the brighter the pixel, which puts light on the churned edges of
                // the ripple and leaves the flat centre clear.
                half rim = saturate(length(normalTS.rg) * _RimStrength);
                col.rgb  = _Tint.rgb;
                col.a    = rim * _Opacity * _Tint.a;
            #endif

                col.rgb = MixFog(col.rgb, IN.fogFactor);
                return col;
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Unlit"
}
