Shader "FE/BattlePathRibbon"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _FlowColor ("Flow Color", Color) = (0.85, 0.98, 1, 1)
        _FlowStrength ("Flow Strength", Range(0, 1)) = 0.42
        _ScrollSpeed ("Scroll Speed", Float) = 1.6
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+25"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Offset -1, -1

        Pass
        {
            Name "PathRibbonForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FlowColor;
                half _FlowStrength;
                half _ScrollSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                half isFill : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.color = IN.color * _Color;
                OUT.uv = IN.uv;
                OUT.isFill = IN.uv2.x;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 col = IN.color;
                if (IN.isFill > 0.5h)
                {
                    float chevron = frac(IN.uv.y * 1.2 - _Time.y * _ScrollSpeed + abs(IN.uv.x - 0.5) * 0.55);
                    float band = smoothstep(0.60, 0.85, chevron) * (1.0 - smoothstep(0.88, 1.0, chevron));
                    col.rgb = lerp(col.rgb, _FlowColor.rgb, (half)(band * _FlowStrength));
                }
                return col;
            }
            ENDHLSL
        }
    }
}
