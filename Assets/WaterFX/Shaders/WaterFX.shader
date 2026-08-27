Shader "WaterFX"
{
    Properties {
	_Tess("Tessellation", Range(1,64)) = 4
    _InvFade ("Edge Fade Factor", Range(1,3)) = 1.0
    _InvFade2 ("Depth Fade Factor", Range(0.001,2)) = 1.0
	_InvFade3("Light Refact Scale", Range(0.001,0.2)) = 0.09
	_InvFade4("Light Refact Depth Fade", Range(0.001,2)) = 1.0
	_InvFade6("Light Refact Visabilty", Range(0.001,2)) = 0.09
	_InvFade7("Light Refact Cell Size", Range(1,1000)) = 500
	_InvFade8("Light Refact Cell Speed", Range(0.001,2)) = 0.5
	_InvFade5("Fome Fade", Range(0.001,4)) = 1.0
	_WaveScale ("Wave scale", Range (0.02,1)) = 0.063
	
	_WaveDisp("Wave Disp scale", Range(0.002,0.05)) = 0.01
	_ReflDistort ("Reflection distort", Range (0,1.5)) = 0.44
	_RefrDistort ("Refraction distort", Range (0,1.5)) = 0.40
    
    _TintColor ("Depth Color", Color) = (0.5,0.5,0.5,0.5)
	_RefrColor ("Refraction color", COLOR)  = ( .34, .85, .92, 1)
   
	_Fresnel ("Fresnel (A) ", 2D) = "gray" {}
	_Fome("Fome (A) ", 2D) = "clear" {}
	_BumpMap ("Normalmap ", 2D) = "bump" {}
	_Disp ("Hightmap", 2D) = "black" {}
	_ReflectionTex ("RealTime Reflection", 2D) = "" {}
	_Cube("Reflection Map", Cube) = "" {}
	
	[HideInInspector]_RefractionTex ("Internal Refraction", 2D) = "" {}
	[HideInInspector]_LinzTex("Internal Lenz", 2D) = "" {}
	
	WaveSpeed ("Wave speed (map1 x,y; map2 x,y)", Vector) = (19,9,-16,-7)
}


Subshader { 
   
	 Tags {"WaterMode" = "Refractive" "Queue" = "Transparent" "RenderType" = "Transparent"}
	 Blend SrcAlpha OneMinusSrcAlpha
		GrabPass{
					Name "linz Pass"
					Tags { "LightMode" = "Always" }
					"_LinzTex"

	}
		Pass
		{
			Name "UnderWaterLightRefactLayer"
		   CGPROGRAM
			#include "UnityCG.cginc"
			#include "Lighting.cginc"
			#include "AutoLight.cginc"
			#pragma vertex vert
			#pragma fragment frag
			#pragma fragmentoption ARB_precision_hint_fastest
			#pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
			#pragma multi_compile_fog
			#pragma multi_compile _ RealTimeReflection
		//sampler2D _MainTex;
		fixed4 _TintColor;
	float _WaveDisp;
	sampler2D _Disp;
	float _InvFade6;
	float _InvFade8;
	uniform float4 _WaveScale4;
	uniform float4 _WaveOffset;
		struct appdata_t {
			float4 vertex : POSITION;
			fixed4 color : COLOR;
			float3 normal : NORMAL;
			float2 uv : TEXCOORD0;
		};

		struct v2f {
			float4 vertex : POSITION;
			fixed4 color : COLOR;
			float2 uv : TEXCOORD0;
			float4 projPos : TEXCOORD2;
			float3 normal : NORMAL;
			float3 worldvertpos : TEXCOORD3;
			UNITY_FOG_COORDS(4)
			float2 bumpuv0 : TEXCOORD1;
			float2 bumpuv1 : TEXCOORD5;
			//SHADOW_COORDS(6) // put shadows data into TEXCOORD1
			fixed3 diff : COLOR1;
			fixed3 ambient : COLOR2;
			float4 ref : TEXCOORD8;
			LIGHTING_COORDS(6,7)

		};

		//float4 _MainTex_ST;

		v2f vert(appdata_t v)
		{
			v2f o;
			float4 temp;
			
			temp.xyzw = v.vertex.xzxz * _WaveScale4 / 1.0 + _WaveOffset;
			
			//v.normal = v.vertex;
			o.bumpuv0 = temp.xy;
			o.bumpuv1 = temp.wz;
			
			float bump1 = tex2Dlod(_Disp, half4 (o.bumpuv0.xy, 0, 0));
			float bump2 = tex2Dlod(_Disp, half4 (o.bumpuv1.xy, 0, 0));
			float bump = (bump1 + bump2) * 0.5;
			v.vertex.y = +v.normal.y * -0.0002+ _WaveDisp/3 * bump;
			//v.vertex.y += v.normal * ;
			o.vertex = UnityObjectToClipPos(v.vertex);
			o.uv = v.uv;
			o.projPos = ComputeScreenPos(o.vertex);
			COMPUTE_EYEDEPTH(o.projPos.z);
			o.color = v.color;
			o.normal = v.normal;
			o.worldvertpos = mul(unity_ObjectToWorld, v.vertex);
			half3 worldNormal = UnityObjectToWorldNormal(v.normal);
			half nl = max(0, dot(worldNormal, _WorldSpaceLightPos0.xyz));
			o.diff = nl * _LightColor0.rgb;
			o.ambient = ShadeSH9(half4(worldNormal, 1));
			// compute shadows data
			//TRANSFER_SHADOW(o)
			UNITY_TRANSFER_FOG(o, o.vertex);
			TRANSFER_VERTEX_TO_FRAGMENT(o);
			o.ref = ComputeScreenPos(o.vertex);

			return o;
		}

		sampler2D _CameraDepthTexture;
		sampler2D _LinzTex;
		float _InvFade3;
		float _InvFade4;
		float _InvFade7;
		
		float2 random2(float2 p) {
			return frac(sin(float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)))) * 43758.5453);
		}
		fixed4 frag(v2f i) : COLOR: SV_Target
		{
			 i.normal = normalize(i.normal);
			float sceneZ = LinearEyeDepth(UNITY_SAMPLE_DEPTH(tex2Dproj(_CameraDepthTexture, UNITY_PROJ_COORD(i.projPos))));
			float partZ = i.projPos.z;
			float fade  = 1 - saturate(_InvFade3 * (sceneZ - partZ) / 1.5);
			
			float sceneZ2 = LinearEyeDepth(UNITY_SAMPLE_DEPTH(tex2Dproj(_CameraDepthTexture, UNITY_PROJ_COORD(i.projPos))));
			float partZ2 = i.projPos.z;
			float fade2 = 1 - saturate(_InvFade4 * (sceneZ2 - partZ2) / 1.5);
			//i.color.a *= fade;
			
			float2 st = UNITY_PROJ_COORD(i.bumpuv0)* _WaveScale4;
			float2 st2 = UNITY_PROJ_COORD(i.bumpuv1)* _WaveScale4;
			st *= _InvFade7 * fade ;
			st2 *= _InvFade7 * fade ;

			// Tile the space
			float2 i_st = floor(st);
			float2 f_st = frac(st);
			float2 i_st2 = floor(st2);
			float2 f_st2 = frac(st2);
			float m_dist = 2.5;
			float m_dist2 = 2.5;
			for (int y = -1; y <= 1; y++) {
				for (int x = -1; x <= 1; x++) {
					// Neighbor place in the grid
					float2 neighbor = float2(float(x), float(y));
					float2 neighbor2 = float2(float(x), float(y));

					// Random position from current + neighbor place in the grid
					float2 oint = random2(i_st + neighbor);
					float2 oint2 = random2(i_st2 + neighbor2);

					// Animate the point
					oint = 0.5 + 0.5 * sin(_Time * 100 * _InvFade8 + 6.2831 * oint);
					oint2 = 0.5 + 0.5 * sin(_Time *100 * _InvFade8 + 6.2831 * oint2);

					// Vector between the pixel and the point
					float2 diff = neighbor + oint - f_st;
					float2 diff2 = neighbor + oint2 - f_st2;

					// Distance to the point
					float dist = length(diff); 
					float dist2 = length(diff2);

					// Keep the closer distance
					m_dist = min(m_dist, dist);
					m_dist2 = min(m_dist2, dist2);
				}
			}
			//fixed shadow = SHADOW_ATTENUATION(i);
			// darken light's illumination with shadow, keep ambient intact
			fixed3 lighting = i.diff + i.ambient;
			float4 Linzing = (m_dist + m_dist2) * _InvFade6 * fade2;
			Linzing.rgb*= float3(lighting.r, lighting.g, lighting.b);
			UNITY_APPLY_FOG(i.fogCoord, _TintColor);
			float4 uv2 = i.ref;
			half4 refr = tex2Dproj(_LinzTex, UNITY_PROJ_COORD(uv2));
			float attenuation = LIGHT_ATTENUATION(i);
			return Linzing*refr;
			
			}
		ENDCG

	}
	
	 Pass
        {
            Name "UnderWaterVolumeticLayer"
           CGPROGRAM
			#include "UnityCG.cginc"
			#include "Lighting.cginc"
			#include "AutoLight.cginc"

			#pragma vertex vert
			#pragma fragment frag
			#pragma fragmentoption ARB_precision_hint_fastest
			#pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
			#pragma multi_compile_fog
			#pragma multi_compile _ RealTimeReflection
			//sampler2D _MainTex;
			fixed4 _TintColor;
	 float _WaveDisp;
	 uniform float4 _WaveScale4;
	 uniform float4 _WaveOffset;
	 sampler2D _Disp;
			struct appdata_t {
				float4 vertex : POSITION;
				fixed4 color : COLOR;
				float3 normal : NORMAL;
			};

			struct v2f {
				float4 vertex : POSITION;
				fixed4 color : COLOR;
				float4 projPos : TEXCOORD2;
                float3 normal : NORMAL;
                float3 worldvertpos : TEXCOORD3;  
				UNITY_FOG_COORDS(4)
					float2 bumpuv0 : TEXCOORD5;
				float2 bumpuv1 : TEXCOORD6;
				SHADOW_COORDS(7) // put shadows data into TEXCOORD1
					fixed3 diff : COLOR1;
				fixed3 ambient : COLOR2;
			};
			
			//float4 _MainTex_ST;

			v2f vert (appdata_t v)
			{
				v2f o;
                
				float4 temp;
				
				temp.xyzw = v.vertex.xzxz * _WaveScale4 / 1.0 + _WaveOffset;
				
				//v.normal = v.vertex;
				o.bumpuv0 = temp.xy;
				o.bumpuv1 = temp.wz;
				
				float bump1 = tex2Dlod(_Disp, half4 (o.bumpuv0.xy, 0, 0));
				float bump2 = tex2Dlod(_Disp, half4 (o.bumpuv1.xy, 0, 0));
				float bump = (bump1 + bump2) * 0.5;
				v.vertex.y = +v.normal.y *-0.0001+ _WaveDisp/3 * bump;
				o.vertex = UnityObjectToClipPos(v.vertex);
				
				o.projPos = ComputeScreenPos (o.vertex);
				COMPUTE_EYEDEPTH(o.projPos.z);
				o.color = v.color;
                o.normal = v.normal;
                o.worldvertpos = mul(unity_ObjectToWorld, v.vertex);
				half3 worldNormal = UnityObjectToWorldNormal(v.normal);
				half nl = max(0, dot(worldNormal, _WorldSpaceLightPos0.xyz));
				o.diff = nl * _LightColor0.rgb;
				o.ambient = ShadeSH9(half4(worldNormal, 1));
				// compute shadows data
				TRANSFER_SHADOW(o)
				UNITY_TRANSFER_FOG(o, o.vertex);
				
				return o;
			}

			sampler2D _CameraDepthTexture;
			float _InvFade2;
			
			fixed4 frag (v2f i) : COLOR  : SV_Target
			{
				 i.normal = normalize(i.normal);
				float sceneZ = LinearEyeDepth (UNITY_SAMPLE_DEPTH(tex2Dproj(_CameraDepthTexture, UNITY_PROJ_COORD(i.projPos))));
				float partZ = i.projPos.z;
				float fade = saturate (_InvFade2 * (sceneZ-partZ)  /1.5);
				i.color.a *= fade;
				fixed shadow = SHADOW_ATTENUATION(i);
				// darken light's illumination with shadow, keep ambient intact
				fixed3 lighting = i.diff * shadow + i.ambient;
				i.color.rgb *= lighting;
				UNITY_APPLY_FOG(i.fogCoord, _TintColor);
				return  _TintColor * i.color  ; 
				}
			ENDCG 
           
        }
		
		GrabPass {
					Name "Refractive Pass"
					Tags { "LightMode" = "Always" }
					"_RefractionTex"

		}

		Tags {"WaterMode" = "Refractive" "Queue" = "Transparent" "RenderType" = "Transparent"}
		Blend SrcAlpha OneMinusSrcAlpha
        Pass {
             Name "WaterLayer"
            CGPROGRAM
			#pragma hull hull
			#pragma domain domain
			#pragma vertex tessvert
			#pragma fragment frag
			#pragma fragmentoption ARB_precision_hint_fastest
			#pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
			#pragma multi_compile_fog
			#pragma multi_compile _ RealTimeReflection
            #include "UnityCG.cginc"
			#include "Tessellation.cginc"

            uniform float4 _WaveScale4;
            uniform float4 _WaveOffset;

            uniform float _ReflDistort;
            uniform float _RefrDistort;

            struct VertexInput
            {
            	float4 vertex : POSITION;
            	float3 normal : NORMAL;
				float4 tangent : TANGENT;
				float2 texcoord0 : TEXCOORD0;
				float2 texcoord1 : TEXCOORD1;
				float2 texcoord2 : TEXCOORD2;
				float2 texcoord3 : TEXCOORD3;
				float4 vertexColor : COLOR;
				
            };

            struct VertexOutput
             {
   
            	float4 pos : SV_POSITION;
				
				float3 normal : NORMAL;
            	float4 ref : TEXCOORD0;
            	float2 bumpuv0 : TEXCOORD1;
            	float2 bumpuv1 : TEXCOORD2;
            	float3 viewDir : TEXCOORD3;
                float4 projPos : TEXCOORD4;
				UNITY_FOG_COORDS(5)
				float3 normalDir : TEXCOORD6;
				float3 viewDir2 : TEXCOORD7;
				float2 Fomeuv0 : TEXCOORD8;
				float2 Fomeuv1 : TEXCOORD9;
            };
			sampler2D _BumpMap;
			sampler2D _Disp;
			float _WaveDisp;
			uniform samplerCUBE _Cube;
			VertexOutput vert (VertexInput v)
            {
				VertexOutput o;
				float4 temp;
				float4 temp2;
	            temp.xyzw = v.vertex.xzxz * _WaveScale4 / 1.0 + _WaveOffset;
				temp2.xyzw = v.vertex.xzxz * 15 / 1.0 + _WaveOffset*10;
				//v.normal = v.vertex;
	            o.bumpuv0 = temp.xy;
	            o.bumpuv1 = temp.wz;
				o.Fomeuv0 = temp2.xy;
				o.Fomeuv1 = temp2.wz;
				float bump1 = tex2Dlod(_Disp, half4 (o.bumpuv0.xy, 0, 0));
				float bump2 = tex2Dlod(_Disp, half4 (o.bumpuv1.xy, 0, 0));
				float bump = (bump1 + bump2) * 0.5;
				v.vertex.y = +v.normal.y * _WaveDisp * bump;
				o.pos = UnityObjectToClipPos (v.vertex);
				o.ref = ComputeScreenPos(o.pos);
				o.projPos = ComputeScreenPos (o.pos);
				COMPUTE_EYEDEPTH(o.projPos.z);
				
			//#ifdef RealTimeReflection
	            o.viewDir.xzy = ObjSpaceViewDir(v.vertex);
				
			//#else
				float4x4 modelMatrix = unity_ObjectToWorld;
				float4x4 modelMatrixInverse = unity_WorldToObject;

				o.viewDir2 = mul(modelMatrix, v.vertex).xyz - _WorldSpaceCameraPos;
				o.normalDir = normalize(mul(float4(v.normal, 0.0), modelMatrixInverse).xyz);
				
			//#endif
				
				UNITY_TRANSFER_FOG(o, o.pos);
				//o.normal = v.normal;
	            return o;
            }
#ifdef UNITY_CAN_COMPILE_TESSELLATION
			struct TessVertex {
				float4 vertex : INTERNALTESSPOS;
				float3 normal : NORMAL;
				float4 tangent : TANGENT;
				float2 texcoord0 : TEXCOORD0;
				float2 texcoord1 : TEXCOORD1;
				float2 texcoord2 : TEXCOORD2;
				float2 texcoord3 : TEXCOORD3;
				float4 vertexColor : COLOR;
			};

			struct OutputPatchConstant {
				float edge[3]         : SV_TessFactor;
				float inside : SV_InsideTessFactor;
				// I previously had other components here, but they aren't needed for this.
			};

			TessVertex tessvert(VertexInput v) {
				TessVertex o;
				o.vertex = v.vertex;
				o.normal = v.normal;
				o.tangent = v.tangent;
				o.texcoord0 = v.texcoord0;
				o.texcoord1 = v.texcoord1;
				o.texcoord2 = v.texcoord2;
				o.texcoord3 = v.texcoord3;
				o.vertexColor = v.vertexColor;
				return o;
			}

			void displacement(inout VertexInput v)
			{
				VertexOutput o;
				
				float bump1 = tex2Dlod(_Disp, half4 (o.bumpuv0.xy, 0, 0));
				float bump2 = tex2Dlod(_Disp, half4 (o.bumpuv1.xy, 0, 0));
				float bump = (bump1 + bump2) * 0.5;
				v.vertex.y =+v.normal.y* _WaveDisp * bump;
			}
			uniform float _Tess;
			float4 Tessellation(TessVertex v, TessVertex v1, TessVertex v2) {
				// You can also do UnityEdgeLengthBasedTessCull(...)
				// Or you can return a flat constant for uniform tessellation
				float minDist = 5.0;
				float maxDist = 25.0;
				return UnityEdgeLengthBasedTess(v.vertex, v1.vertex, v2.vertex, _Tess);
			}

			OutputPatchConstant hullconst(InputPatch<TessVertex, 3> v) {
				OutputPatchConstant o;
				float4 ts = Tessellation(v[0], v[1], v[2]);
				o.edge[0] = ts.x;
				o.edge[1] = ts.y;
				o.edge[2] = ts.z;
				o.inside = ts.w;
				return o;
			}

			[domain("tri")]
			[partitioning("fractional_odd")]
			[outputtopology("triangle_cw")]
			[patchconstantfunc("hullconst")]
			[outputcontrolpoints(3)]
			TessVertex hull(InputPatch<TessVertex, 3> v, uint id : SV_OutputControlPointID) {
				return v[id];
			}

			[domain("tri")]
			VertexOutput domain(OutputPatchConstant tessFactors, const OutputPatch<TessVertex, 3> vi, float3 bary : SV_DomainLocation) {
				VertexInput v = (VertexInput)0;
				v.vertex = vi[0].vertex * bary.x + vi[1].vertex * bary.y + vi[2].vertex * bary.z;
				v.normal = vi[0].normal * bary.x + vi[1].normal * bary.y + vi[2].normal * bary.z;
				v.tangent = vi[0].tangent * bary.x + vi[1].tangent * bary.y + vi[2].tangent * bary.z;
				v.texcoord0 = vi[0].texcoord0 * bary.x + vi[1].texcoord0 * bary.y + vi[2].texcoord0 * bary.z;
				v.texcoord1 = vi[0].texcoord1 * bary.x + vi[1].texcoord1 * bary.y + vi[2].texcoord1 * bary.z;
				v.texcoord2 = vi[0].texcoord2 * bary.x + vi[1].texcoord2 * bary.y + vi[2].texcoord2 * bary.z;
				v.texcoord3 = vi[0].texcoord3 * bary.x + vi[1].texcoord3 * bary.y + vi[2].texcoord3 * bary.z;
				v.vertexColor = vi[0].vertexColor * bary.x + vi[1].vertexColor * bary.y + vi[2].vertexColor * bary.z;
				displacement(v);
				VertexOutput o = vert(v);
				return o;
			}

#endif
            float _InvFade;
			float _InvFade5;
            fixed4 _TintColor;
            sampler2D _CameraDepthTexture;
            sampler2D _ReflectionTex;
            sampler2D _ReflectiveColor;
            sampler2D _Fresnel;
			sampler2D _Fome;
            sampler2D _RefractionTex;
			sampler2D _LinzTex;
            uniform float4 _RefrColor;
            

            half4 frag(VertexOutput i ) : COLOR : SV_Target
            {
	            i.viewDir = normalize(i.viewDir);
				i.normal = normalize(i.normal);
	            
				float sceneZ1 = LinearEyeDepth (UNITY_SAMPLE_DEPTH(tex2Dproj(_CameraDepthTexture, UNITY_PROJ_COORD(i.projPos))));
	            float partZ1 = i.projPos.z;
	            float Fomefade = saturate (_InvFade5 * (sceneZ1-partZ1) );

				float sceneZ = LinearEyeDepth (UNITY_SAMPLE_DEPTH(tex2Dproj(_CameraDepthTexture, UNITY_PROJ_COORD(i.projPos))));
	            float partZ = i.projPos.z;
	            float fade = saturate (_InvFade * (sceneZ-partZ) );

				half4 EdgeFome1 = tex2D(_Fome, i.Fomeuv0) ;
				half4 EdgeFome2 = tex2D(_Fome, i.Fomeuv1) ;
				half4 EdgeFome = (EdgeFome1 + EdgeFome2) * 0.5;
				//half4 EdgeFome * Fomefade;

				half3 bump1 = UnpackNormal(tex2D( _BumpMap, i.bumpuv0 )).rgb;
	            half3 bump2 = UnpackNormal(tex2D( _BumpMap, i.bumpuv1 )).rgb;
	            half3 bump = (bump1 + bump2) * 0.5;
				
	            half fresnelFac = dot( i.viewDir, bump );
	            float4 uv1 = i.ref; 
				uv1.xy += bump * _ReflDistort;
				half4 lin = tex2Dproj(_LinzTex, UNITY_PROJ_COORD(uv1));
	        #ifdef RealTimeReflection
				half4 refl = tex2Dproj( _ReflectionTex, UNITY_PROJ_COORD(uv1));
			#else
				
				float3 reflectedDir = reflect(i.viewDir2, normalize(i.normalDir) + (bump* _ReflDistort));
				half4 refl = texCUBE(_Cube, reflectedDir);
			#endif

	            float4 uv2 = i.ref; 
				uv2.xy -= bump * _RefrDistort;
				half4 refr = tex2Dproj( _RefractionTex, UNITY_PROJ_COORD(uv2) ) * _RefrColor;
			
				
				half4 color;
	            half fresnel =  UNITY_SAMPLE_1CHANNEL( _Fresnel, float2(fresnelFac,fresnelFac)  );			
				
				color = lerp(refr, refl, fresnel);
				
				float4 Water = lerp(refr+1-EdgeFome*1.5, color, fade)* Fomefade;

				UNITY_APPLY_FOG(i.fogCoord, color);
				return Water;
            }
    
         ENDCG

	    }
    }
}