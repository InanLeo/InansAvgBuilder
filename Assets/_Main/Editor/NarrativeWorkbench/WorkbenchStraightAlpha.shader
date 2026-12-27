// The project's unlit transition draws with source-alpha blending. Over clear
// black this stores premultiplied RGB. IMGUI expects straight alpha textures.
Shader "Hidden/Goldfish/WorkbenchStraightAlpha"
{
    Properties { _MainTex ("Layer", 2D) = "white" {} }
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
            float4 frag(v2f_img uv) : SV_Target
            {
                float4 layer = tex2D(_MainTex, uv.uv);
                return float4(layer.rgb / max(layer.a, 0.0001), layer.a);
            }
            ENDCG
        }
    }
}
