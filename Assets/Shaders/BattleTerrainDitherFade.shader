Shader "FE/BattleTerrainDitherFade"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        [NoScaleOffset] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1.0
        _Glossiness ("Smoothness", Range(0, 1)) = 0.25
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 0)
        _WorldTintStrength ("World Variation", Range(0, 0.25)) = 0.07
        _GridLineAlpha ("Tactical Grid Hairline Alpha", Range(0, 0.5)) = 0.14
        _GridLineWidth ("Tactical Grid Hairline Width", Range(0.005, 0.08)) = 0.022
        _SeamlessGroundUV ("Seamless World Mirror UV", Range(0, 1)) = 0.0
        [PerRendererData] _FadeAlpha ("Fade Alpha", Range(0, 1)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            half4 _Color;
            half4 _EmissionColor;
            half _BumpScale;
            half _Glossiness;
            half _Metallic;
            half _WorldTintStrength;
            half _GridLineAlpha;
            half _GridLineWidth;
            half _SeamlessGroundUV;
            half _FadeAlpha;
        CBUFFER_END

        inline float SampleBayer4x4(float2 pixelPos)
        {
            int x = (int)fmod(abs(pixelPos.x), 4.0);
            int y = (int)fmod(abs(pixelPos.y), 4.0);
            int idx = y * 4 + x;
            // Normalized to 1/17..16/17 so alpha=0 clips cleanly and alpha=1 never clips.
            float threshold =
                (idx == 0)  ?  1.0 :
                (idx == 1)  ?  9.0 :
                (idx == 2)  ?  3.0 :
                (idx == 3)  ? 11.0 :
                (idx == 4)  ? 13.0 :
                (idx == 5)  ?  5.0 :
                (idx == 6)  ? 15.0 :
                (idx == 7)  ?  7.0 :
                (idx == 8)  ?  4.0 :
                (idx == 9)  ? 12.0 :
                (idx == 10) ?  2.0 :
                (idx == 11) ? 10.0 :
                (idx == 12) ? 16.0 :
                (idx == 13) ?  8.0 :
                (idx == 14) ? 14.0 : 6.0;
            return threshold / 17.0;
        }

        inline void ApplyFadeDitherClip(float2 screenPixelPos)
        {
            if (_FadeAlpha < 0.999h)
            {
                clip(_FadeAlpha - SampleBayer4x4(floor(screenPixelPos)));
            }
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half fogFactor : TEXCOORD4;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.normalWS = normInputs.normalWS;
                real sign = IN.tangentOS.w * GetOddNegativeScale();
                OUT.tangentWS = half4(normInputs.tangentWS.xyz, sign);
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                ApplyFadeDitherClip(IN.positionCS.xy);

                float2 sampleUV = IN.uv;

                half4 albedoSample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, sampleUV) * _Color;
                float wave = sin(IN.positionWS.x * 0.45 + IN.positionWS.z * 0.35) * cos(IN.positionWS.z * 0.52 - IN.positionWS.x * 0.28);
                albedoSample.rgb *= (1.0h + (half)(wave * _WorldTintStrength));

                if (IN.normalWS.y > 0.7h && _GridLineAlpha > 0.001h)
                {
                    float2 g = abs(frac(IN.positionWS.xz) - 0.5);
                    float lineDist = min(0.5 - g.x, 0.5 - g.y);
                    float gridMask = 1.0 - smoothstep(_GridLineWidth * 0.4, _GridLineWidth, lineDist);
                    albedoSample.rgb = lerp(albedoSample.rgb, half3(0.98h, 0.96h, 0.88h), (half)(gridMask * _GridLineAlpha));
                }

                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, sampleUV), _BumpScale);

                half3 bitangentWS = IN.tangentWS.w * cross(IN.normalWS, IN.tangentWS.xyz);
                half3x3 tangentToWorld = half3x3(IN.tangentWS.xyz, bitangentWS, IN.normalWS);
                half3 normalWS = normalize(mul(normalTS, tangentToWorld));

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogFactor;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedoSample.rgb;
                surfaceData.alpha = albedoSample.a;
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = _Glossiness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = 1.0h;
                surfaceData.emission = _EmissionColor.rgb * albedoSample.rgb;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, IN.fogFactor);
                color.a = 1.0h;
                return color;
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
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma target 3.0
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowPassVertex(Attributes IN)
            {
                Varyings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif

                OUT.positionCS = positionCS;
                return OUT;
            }

            half4 ShadowPassFragment(Varyings IN) : SV_Target
            {
                ApplyFadeDitherClip(IN.positionCS.xy);
                return 0;
            }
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
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma target 3.0

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthOnlyVertex(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half DepthOnlyFragment(Varyings IN) : SV_Target
            {
                ApplyFadeDitherClip(IN.positionCS.xy);
                return IN.positionCS.z;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
