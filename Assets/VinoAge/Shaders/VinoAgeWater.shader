// VinoAge water: cheap transparent surface for Quest. No depth/opaque texture needed.
// Animated normals from summed sine waves, fresnel shallow/deep blend, sun specular, fog.
Shader "VinoAge/Water"
{
    Properties
    {
        _ShallowColor ("Shallow / Grazing Color", Color) = (0.25, 0.45, 0.5, 0.55)
        _DeepColor ("Deep / Looking Down Color", Color) = (0.04, 0.12, 0.18, 0.85)
        _WaveScale ("Wave Scale", Float) = 0.35
        _WaveSpeed ("Wave Speed", Float) = 0.8
        _WaveStrength ("Wave Normal Strength", Range(0, 1)) = 0.25
        _Specular ("Specular", Range(0, 4)) = 1.5
        _Gloss ("Gloss", Range(8, 512)) = 160
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                float _WaveScale;
                float _WaveSpeed;
                half _WaveStrength;
                half _Specular;
                half _Gloss;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.positionWS.xz * _WaveScale;
                float t = _Time.y * _WaveSpeed;
                float2 g = float2(0, 0);
                g += float2(cos(p.x * 1.0 + t), 0) * 1.0;
                g += float2(0, cos(p.y * 1.3 + t * 1.2)) * 0.8;
                g += cos(dot(p, float2(0.7, 0.7)) * 2.1 - t * 1.6) * float2(0.7, 0.7) * 0.5;
                g += cos(dot(p, float2(-0.6, 0.8)) * 3.7 + t * 2.3) * float2(-0.6, 0.8) * 0.3;
                half3 n = normalize(half3(-g.x * _WaveStrength, 1, -g.y * _WaveStrength));

                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                half fresnel = pow(1.0h - saturate(dot(n, viewDir)), 4);
                half4 col = lerp(_DeepColor, _ShallowColor, fresnel);

                Light mainLight = GetMainLight();
                half3 h = normalize(mainLight.direction + viewDir);
                half spec = pow(saturate(dot(n, h)), _Gloss) * _Specular;
                half3 ambient = SampleSH(half3(0, 1, 0));
                col.rgb = col.rgb * (mainLight.color * 0.6 + ambient) + mainLight.color * spec;
                col.a = saturate(col.a + spec);
                col.rgb = MixFog(col.rgb, i.fogFactor);
                return col;
            }
            ENDHLSL
        }
    }
}
