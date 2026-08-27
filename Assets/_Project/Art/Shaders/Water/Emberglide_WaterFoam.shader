// URP port of the WaterFX pack's "Foam" shader.
//
// The original is a Built-in Render Pipeline shader: its single pass carries no LightMode tag,
// so URP's forward renderer never matches it and the material renders as the magenta error
// shader. Nothing about the material was wrong -- the shader simply belongs to another pipeline.
//
// This is the one shader in that pack that ports cleanly: no GrabPass, no lighting, just a
// textured alpha-blended billboard. See Emberglide_WaterDistort for the two that needed the
// GrabPass replaced.
Shader "Emberglide/Water Foam"
{
    Properties
    {
        [MainTexture] _BaseMap   ("Texture", 2D)         = "white" {}
        [MainColor]   _BaseColor ("Tint", Color)         = (1, 1, 1, 1)
                      _Fade      ("Fade", Range(0, 1))   = 1.0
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
            Name "ForwardUnlit"

            // The tag the original lacked. Without a LightMode URP recognises, the pass is
            // skipped entirely and the object falls back to magenta.
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float  fogFactor  : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            // Everything a material can change must live in UnityPerMaterial, in the same order
            // across every pass, or the SRP Batcher silently drops this shader.
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _Fade;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor  = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                half4 col = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv) * _BaseColor;
                col.a *= _Fade;

                // Fog on the colour only. Applying it to alpha would make distant foam solid.
                col.rgb = MixFog(col.rgb, IN.fogFactor);
                return col;
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Unlit"
}
