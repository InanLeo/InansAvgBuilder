Shader "Custom/OverlayBlend"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            sampler2D _OverlayTex;

            float4 _MainTex_ST;
            float4 _OverlayTex_ST;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half4 baseColor = tex2D(_MainTex, i.uv);
                half4 overlayColor = tex2D(_OverlayTex, i.uv);

                // 叠加模式效果：根据颜色的明暗程度混合
                half4 resultColor = (baseColor.r < 0.5) ? (2 * baseColor * overlayColor) : (1 - 2 * (1 - baseColor) * (1 - overlayColor));

                return resultColor;
            }
            ENDCG
        }
    }
}

