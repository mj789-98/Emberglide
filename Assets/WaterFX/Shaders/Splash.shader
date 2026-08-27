Shader "Splash" {
	Properties{
		_BumpAmt("Distortion", range(0,128)) = 10

		_BumpMap("Normalmap", 2D) = "bump" {}
		_HMap("DispMap", 2D) = "bump" {}
	}

		Category{


				Tags { "Queue" = "Transparent" "RenderType" = "Opaque" }


				SubShader {

						GrabPass {
							Name "BASE"
							Tags { "LightMode" = "Always" }
						}

						Pass {
							Name "BASE"
							Tags { "LightMode" = "Always" }
							ZWrite off
							Cull Off
							CGPROGRAM
							#pragma vertex vert
							#pragma fragment frag
							#pragma fragmentoption ARB_precision_hint_fastest
							//#pragma multi_compile_fog
							#include "UnityCG.cginc"

							struct appdata_t {
								float4 vertex : POSITION;
								float2 texcoord: TEXCOORD0;
							};

							struct v2f {
								float4 vertex : POSITION;
								float4 uvgrab : TEXCOORD0;
								float2 uvbump : TEXCOORD1;
								//UNITY_FOG_COORDS(2)
							};

						float _BumpAmt;
						float4 _BumpMap_ST;


						sampler2D _GrabTexture;

						sampler2D _BumpMap;
						sampler2D _HMap;

						v2f vert(appdata_t v)
						{
							v2f o;
							o.uvbump = TRANSFORM_TEX(v.texcoord, _BumpMap);
							//v.vertex.y = tex2Dlod(_HMap, float4(o.uvbump.xy,0,0)) * _BumpAmt / 40; 
							o.vertex = UnityObjectToClipPos(v.vertex);
							//UNITY_TRANSFER_FOG(o, o.vertex);
							#if UNITY_UV_STARTS_AT_TOP
							float scale = -1.0;
							#else
							float scale = 1.0;
							#endif
							o.uvgrab.xy = (float2(o.vertex.x, o.vertex.y * scale) + o.vertex.w) * 0.5;
							o.uvgrab.zw = o.vertex.zw;

							return o;
						}



						half4 frag(v2f i) : COLOR
						{
							// calculate perturbed coordinates
							half2 bump = UnpackNormal(tex2D(_BumpMap, i.uvbump)).rg;
							float2 offset = -bump * _BumpAmt;
							i.uvgrab.xy = offset * i.uvgrab.z + i.uvgrab.xy;

							half4 col = tex2Dproj(_GrabTexture, UNITY_PROJ_COORD(i.uvgrab));
							//UNITY_APPLY_FOG(i.fogCoord, col);
							return col;
						}
					ENDCG

					}
				}
	}
}
