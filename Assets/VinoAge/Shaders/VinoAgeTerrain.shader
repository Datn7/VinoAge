// VinoAge terrain + vegetation shader (URP, Quest-friendly).
// - Albedo comes from vertex colors (biome colors are baked into the mesh), multiplied by a
//   world-space planar detail texture. One material for every chunk = SRP Batcher friendly.
// - Vegetation uses the same shader with _WindStrength > 0; vertex alpha = how much a vertex sways.
// - Supports GPU instancing (Graphics.RenderMeshInstanced) and single-pass stereo for XR.
Shader "VinoAge/TerrainVertexColor"
{
    Properties
    {
        _DetailTex ("Detail (grayscale)", 2D) = "gray" {}
        _DetailScale ("Detail World Scale", Float) = 0.12
        _DetailStrength ("Detail Strength", Range(0, 1)) = 0.35
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _WindStrength ("Wind Strength (m)", Float) = 0
        _WindSpeed ("Wind Speed", Float) = 1.4
        _AmbientBoost ("Ambient Boost", Range(0, 2)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_DetailTex);
        SAMPLER(sampler_DetailTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _DetailTex_ST;
            float _DetailScale;
            float _DetailStrength;
            half4 _Tint;
            float _WindStrength;
            float _WindSpeed;
            float _AmbientBoost;
        CBUFFER_END

        float3 ApplyWind(float3 positionWS, half sway)
        {
            if (_WindStrength <= 0) return positionWS;
            float3 originWS = TransformObjectToWorld(float3(0, 0, 0));
            float phase = _Time.y * _WindSpeed + originWS.x * 0.13 + originWS.z * 0.09;
            float gust = 0.6 + 0.4 * sin(_Time.y * 0.37 + originWS.x * 0.01);
            positionWS.x += sin(phase) * _WindStrength * sway * gust;
            positionWS.z += cos(phase * 0.73) * _WindStrength * 0.6 * sway * gust;
            return positionWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half fogFactor : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 positionWS = ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.color.a);
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half3 n = normalize(i.normalWS);
                half detail = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, i.positionWS.xz * _DetailScale).r;
                half3 albedo = i.color.rgb * _Tint.rgb * lerp(1.0h, detail * 2.0h, _DetailStrength);

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = saturate(dot(n, mainLight.direction));
                half3 lighting = mainLight.color * (ndl * mainLight.shadowAttenuation * mainLight.distanceAttenuation);
                lighting += SampleSH(n) * _AmbientBoost;

                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint lightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light light = GetAdditionalLight(lightIndex, i.positionWS);
                    lighting += light.color * (light.distanceAttenuation * saturate(dot(n, light.direction)));
                LIGHT_LOOP_END
                #endif

                half3 color = MixFog(albedo * lighting, i.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 positionWS = ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.color.a);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = positionCS;
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(ApplyWind(TransformObjectToWorld(v.positionOS.xyz), v.color.a));
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
