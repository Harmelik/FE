Shader "FE/BattleTerrainDitherFade"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0, 1)) = 0.5
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        [PerRendererData] _FadeAlpha ("Fade Alpha", Range(0, 1)) = 1.0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        half _Glossiness;
        half _Metallic;
        fixed4 _Color;
        half _FadeAlpha;

        struct Input
        {
            float2 uv_MainTex;
            float4 screenPos;
        };

        inline float SampleBayer4x4(float2 pixelPos)
        {
            int x = (int)fmod(abs(pixelPos.x), 4.0);
            int y = (int)fmod(abs(pixelPos.y), 4.0);
            int idx = y * 4 + x;
            // Values normalized to 1/17..16/17 so alpha=0 clips cleanly and alpha=1 never clips.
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

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            if (_FadeAlpha < 0.999)
            {
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 0.0001);
                float2 pixelPos = floor(screenUV * _ScreenParams.xy);
                clip(_FadeAlpha - SampleBayer4x4(pixelPos));
            }

            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = _Glossiness;
            o.Alpha = c.a;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
