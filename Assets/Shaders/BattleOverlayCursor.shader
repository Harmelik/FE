Shader "FE/BattleOverlayCursor"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+50"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            half4 color : COLOR;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            half4 color : COLOR;
        };

        Varyings vert(Attributes IN)
        {
            Varyings OUT;
            OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
            OUT.color = IN.color * _Color;
            return OUT;
        }
        ENDHLSL

        Pass
        {
            Name "VisibleCursor"
            Tags { "LightMode" = "UniversalForward" }
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragVisible

            half4 fragVisible(Varyings IN) : SV_Target
            {
                return IN.color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "OccludedCursor"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest Greater

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragOccluded

            half4 fragOccluded(Varyings IN) : SV_Target
            {
                return half4(IN.color.rgb, IN.color.a * 0.48h);
            }
            ENDHLSL
        }
    }
}
