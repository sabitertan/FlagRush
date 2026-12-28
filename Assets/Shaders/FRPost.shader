// Flag Rush final image pass: exposure, filmic (ACES) tone mapping, warm grade, saturation, vignette.
Shader "Hidden/FlagRush/Post"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _Exposure ("Exposure", Float) = 1.0
        _Saturation ("Saturation", Float) = 1.08
        _Vignette ("Vignette", Float) = 0.45
        _Warm ("Warmth", Float) = 0.04
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Exposure, _Saturation, _Vignette, _Warm;

            float3 ACES(float3 x)
            {
                const float a = 2.51, b = 0.03, c = 2.43, d = 0.59, e = 0.14;
                return saturate((x * (a * x + b)) / (x * (c * x + d) + e));
            }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float3 col = tex2D(_MainTex, i.uv).rgb * _Exposure;
                col = ACES(col);
                col *= float3(1.0 + _Warm, 1.0, 1.0 - _Warm);
                float l = dot(col, float3(0.2126, 0.7152, 0.0722));
                col = lerp(l.xxx, col, _Saturation);
                float2 d = i.uv - 0.5;
                col *= saturate(1.0 - dot(d, d) * _Vignette);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
