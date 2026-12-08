Shader "Custom/DoubleSidedLit"
{
    Properties
    {
        [MainColor] _BaseColor("Base Color", Color) = (0.75, 0.88, 0.95, 0.35)
        _Color("Color (Legacy)", Color) = (0.75, 0.88, 0.95, 0.35)
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        _MainTex("Albedo (Legacy)", 2D) = "white" {}

        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.85
        _Glossiness("Smoothness (Legacy)", Range(0.0, 1.0)) = 0.85
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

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
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float fogCoord    : TEXCOORD3;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _MainTex_ST;
                half4 _BaseColor;
                half4 _Color;
                half _Smoothness;
                half _Glossiness;
                half _Metallic;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerPixel(normInputs.normalWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogCoord = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                half4 texBase = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half4 texLegacy = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half4 tex = texBase * texLegacy;

                half4 tint = (_BaseColor.a > 0.001h || _BaseColor.r + _BaseColor.g + _BaseColor.b > 0.001h)
                    ? _BaseColor
                    : _Color;

                half4 albedo = tex * tint;
                albedo.a = saturate(albedo.a);

                float3 normalWS = normalize(IN.normalWS) * (facing > 0 ? 1.0 : -1.0);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
                half NdotL = saturate(dot(normalWS, mainLight.direction));
                half3 diffuse = albedo.rgb * mainLight.color * NdotL;

                float smoothness = max(_Smoothness, _Glossiness);
                float shininess = lerp(8.0, 128.0, smoothness);
                float3 halfVec = normalize(mainLight.direction + viewDirWS);
                half NdotH = saturate(dot(normalWS, halfVec));
                half3 specular = mainLight.color * pow(NdotH, shininess) * lerp(0.15h, 0.8h, smoothness);

                half3 ambient = SampleSH(normalWS) * albedo.rgb;
                half3 finalRGB = diffuse + specular + ambient;
                finalRGB = MixFog(finalRGB, IN.fogCoord);

                return half4(finalRGB, albedo.a);
            }
            ENDHLSL
        }
    }
}