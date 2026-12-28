// For every pixel of the camera frame: undistorted coordinate -> homography -> window uv.
// If uv is within [0,1], the pixel is inside the screen and is replaced with the virtual world.
Shader "AR462/WindowComposite"
{
    Properties { _MainTex ("Camera", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex, _WindowTex;
            sampler2D_float _MapTex;
            float4x4 _H;
            float _On, _Feather;
            fixed4 frag (v2f_img i) : SV_Target
            {
                fixed4 cam = tex2D(_MainTex, i.uv);
                float2 n = tex2D(_MapTex, i.uv).rg;
                float3 q = mul((float3x3)_H, float3(n, 1));
                float2 uv = q.xy / (abs(q.z) < 1e-6 ? 1e-6 : q.z);
                fixed4 world = tex2D(_WindowTex, uv);
                float2 edge = min(uv, 1 - uv) / max(fwidth(uv), 1e-6);   // distance to the edge (pixels)
                float a = saturate((min(edge.x, edge.y) + 1) / _Feather) * step(0, q.z) * _On;
                return fixed4(lerp(cam.rgb, world.rgb, a), 1);
            }
            ENDCG
        }
    }
}
