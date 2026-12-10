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
        Tags { "Queue" = "Transparent+25" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Offset -1, -1

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            fixed4 _FlowColor;
            float _FlowStrength;
            float _ScrollSpeed;

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float isFill : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color * _Color;
                o.uv = v.uv;
                o.isFill = v.uv2.x;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = i.color;
                if (i.isFill > 0.5)
                {
                    float chevron = frac(i.uv.y * 1.2 - _Time.y * _ScrollSpeed + abs(i.uv.x - 0.5) * 0.55);
                    float band = smoothstep(0.60, 0.85, chevron) * (1.0 - smoothstep(0.88, 1.0, chevron));
                    col.rgb = lerp(col.rgb, _FlowColor.rgb, band * _FlowStrength);
                }
                return col;
            }
            ENDCG
        }
    }
}
