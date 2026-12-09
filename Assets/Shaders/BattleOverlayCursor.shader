Shader "FE/BattleOverlayCursor"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent+50" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        CGINCLUDE
        #include "UnityCG.cginc"

        fixed4 _Color;

        struct appdata
        {
            float4 vertex : POSITION;
            fixed4 color : COLOR;
        };

        struct v2f
        {
            float4 pos : SV_POSITION;
            fixed4 color : COLOR;
        };

        v2f vert(appdata v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.color = v.color * _Color;
            return o;
        }
        ENDCG

        Pass
        {
            Name "VisibleCursor"
            ZTest LEqual

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragVisible

            fixed4 fragVisible(v2f i) : SV_Target
            {
                return i.color;
            }
            ENDCG
        }

        Pass
        {
            Name "OccludedCursor"
            ZTest Greater

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragOccluded

            fixed4 fragOccluded(v2f i) : SV_Target
            {
                return fixed4(i.color.rgb, i.color.a * 0.48);
            }
            ENDCG
        }
    }
}
