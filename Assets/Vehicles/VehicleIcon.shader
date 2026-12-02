Shader "Hidden/Custom/VehicleIcon"
{
    // Simple lighting for the little side pictures in the vehicle menu.
    SubShader
    {
        Pass
        {
            Cull Off
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            float4x4 _IconVP, _IconModel;
            float4 _IconColor;
            struct V { float4 pos : SV_POSITION; float3 n : TEXCOORD0; };
            V Vert(float4 p : POSITION, float3 n : NORMAL)
            {
                V o;
                o.pos = mul(_IconVP, mul(_IconModel, float4(p.xyz, 1)));
                o.n = mul((float3x3)_IconModel, n);
                return o;
            }
            float4 Frag(V i) : SV_Target
            {
                float3 n = normalize(i.n);
                if (n.x < 0) n = -n;                           // seen from the +x side
                float light = 0.35 + 0.75 * saturate(dot(n, normalize(float3(0.55, 0.75, 0.35)))) + 0.15 * n.y;
                float3 c = (_IconColor.rgb * 1.5 + 0.035) * light + pow(1 - saturate(n.x), 3) * 0.05;
                return float4(c, 1);
            }
            ENDHLSL
        }
    }
}
