Shader "Custom/DarkenFaceShaderOptimized"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _DarkColor ("Dark Color", Color) = (0, 0, 0, 1)
        _Intensity ("Intensity", Range(0,1)) = 0.5
        _DarkRange ("Dark Range", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha // 保持透明度
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
            };

            sampler2D _MainTex;
            float4 _DarkColor;
            float _Intensity;
            float _DarkRange;

            v2f vert (appdata_t v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv);

                // 计算脸部渐变黑色区域 (smoothstep 控制平滑过渡)
                float darkness = smoothstep(_DarkRange - 0.05, _DarkRange + 0.05, i.uv.y);

                // 仅对 RGB 颜色进行调整，保持透明度不变
                col.rgb = lerp(col.rgb, _DarkColor.rgb, darkness * _Intensity);
                
                // 确保 alpha 保持原始透明度
                col.a = tex2D(_MainTex, i.uv).a;
                
                return col;
            }
            ENDCG
        }
    }
}
