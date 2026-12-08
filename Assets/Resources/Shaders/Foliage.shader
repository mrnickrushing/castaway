// Leaves, fronds and grass (ModelRegistry: Trees, and the scans' cut-out leaf slots; GrassField).
// URP Lit drew the back of a leaf with its front's normal, so every frond turned away from the sun went black. Here:
//   - both faces lit with their own normal (flipped on the back face),
//   - light passing through: a leaf with the sun behind it glows with its own colour (translucency),
//   - wind: the crown bends slowly from the trunk's base (by height above the object's origin) and the tips flutter
//     (by distance from the trunk), the same in the shadow and depth passes so shadows sway with the leaves.
Shader "LastTide/Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Colour", Color) = (1, 1, 1, 1)
        _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal scale", Float) = 1
        _HasNormal ("Has normal map", Float) = 0
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.45
        _AlphaClip ("Alpha clip", Float) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.3
        _Translucency ("Light through the leaf", Float) = 0.6
        _Wind ("Wind strength", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }
        LOD 300
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            float4 _BaseColor;
            float _BumpScale;
            float _HasNormal;
            float _Cutoff;
            float _AlphaClip;
            float _Smoothness;
            float _Translucency;
            float _Wind;
        CBUFFER_END

        float3 Sway(float3 ws)
        {
            if (_Wind <= 0) return ws;
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            float h = max(0, ws.y - origin.y);
            float r = length(ws.xz - origin.xz);
            float t = _Time.y;
            float phase = origin.x * 0.37 + origin.z * 0.23;               // no two plants in step
            float gust = sin(t * 1.1 + phase) * 0.6 + sin(t * 2.3 + phase * 1.7) * 0.25 + 0.35;
            float bend = gust * h * h * 0.0035;
            float flutter = sin(t * 6.5 + ws.x * 1.7 + ws.z * 1.3) * r * 0.012;
            return ws + _Wind * (float3(0.9, 0, 0.35) * bend + float3(0, flutter, 0));
        }

        // Alpha-tested leaves thin out in the small mipmaps (each mip averages the alpha down, so less of it passes
        // the cutoff) until a tree seen from the game's camera stands bare. Scale the alpha back up by the mip level.
        float Coverage(float a, float2 uv)
        {
            float2 dx = ddx(uv * _BaseMap_TexelSize.zw), dy = ddy(uv * _BaseMap_TexelSize.zw);
            float mip = max(0.0, 0.5 * log2(max(dot(dx, dx), dot(dy, dy))));
            return a * (1 + mip * 0.15);
        }

        void Cut(float2 uv)
        {
            if (_AlphaClip > 0.5) clip(Coverage(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a, uv) * _BaseColor.a - _Cutoff);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct A
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct V
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 tangentWS : TEXCOORD3;
                float fogCoord : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            V vert(A a)
            {
                V o = (V)0;
                UNITY_SETUP_INSTANCE_ID(a);
                UNITY_TRANSFER_INSTANCE_ID(a, o);
                float3 ws = Sway(TransformObjectToWorld(a.positionOS.xyz));
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                VertexNormalInputs n = GetVertexNormalInputs(a.normalOS, a.tangentOS);
                o.normalWS = n.normalWS;
                o.tangentWS = float4(n.tangentWS, a.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(a.uv, _BaseMap);
                o.fogCoord = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(V i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                if (_AlphaClip > 0.5) clip(Coverage(base.a, i.uv) - _Cutoff);
                float side = IS_FRONT_VFACE(face, 1.0, -1.0);
                float3 N = normalize(i.normalWS) * side;
                if (_HasNormal > 0.5)
                {
                    half3 tn = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                    float3 T = normalize(i.tangentWS.xyz);
                    float3 B = cross(N, T) * i.tangentWS.w;
                    N = normalize(TransformTangentToWorld(tn, half3x3(T, B, N)));
                }

                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.normalWS = N;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = i.fogCoord;
                d.bakedGI = SampleSH(N);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = base.rgb;
                s.smoothness = _Smoothness;
                s.occlusion = 1;
                s.alpha = 1;
                half4 c = UniversalFragmentPBR(d, s);

                // Light through the leaf: the sun behind it, and a little of the sky from the other side.
                Light sun = GetMainLight(d.shadowCoord);
                float through = saturate(dot(-N, sun.direction));
                c.rgb += base.rgb * (sun.color * sun.shadowAttenuation * through + Luminance(SampleSH(-N)) * 0.2) * _Translucency;
                c.rgb = MixFog(c.rgb, d.fogCoord);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V vertShadow(A a)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(a);
                float3 ws = Sway(TransformObjectToWorld(a.positionOS.xyz));
                float3 n = TransformObjectToWorldNormal(a.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - ws);
                #else
                    float3 ld = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, n, ld));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs;
                o.uv = TRANSFORM_TEX(a.uv, _BaseMap);
                return o;
            }
            half4 fragShadow(V i) : SV_Target { Cut(i.uv); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V vertDepth(A a)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(a);
                o.positionCS = TransformWorldToHClip(Sway(TransformObjectToWorld(a.positionOS.xyz)));
                o.uv = TRANSFORM_TEX(a.uv, _BaseMap);
                return o;
            }
            half fragDepth(V i) : SV_Target { Cut(i.uv); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vertDN
            #pragma fragment fragDN
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };
            V vertDN(A a)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(a);
                o.positionCS = TransformWorldToHClip(Sway(TransformObjectToWorld(a.positionOS.xyz)));
                o.normalWS = TransformObjectToWorldNormal(a.normalOS);
                o.uv = TRANSFORM_TEX(a.uv, _BaseMap);
                return o;
            }
            half4 fragDN(V i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                Cut(i.uv);
                return half4(NormalizeNormalPerPixel(i.normalWS * IS_FRONT_VFACE(face, 1.0, -1.0)), 0.0);
            }
            ENDHLSL
        }
    }
}
