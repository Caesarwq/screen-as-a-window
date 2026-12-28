// Lighting of the virtual world: directional sun + ambient + two flickering fires, surface grime (3D noise) and distance fog.
// If the vertex colour alpha is 0, the object is not lit (fire, shadow, sky).
Shader "AR462/VirtualLit"
{
    Properties
    {
        _Sun ("Sun dir", Vector) = (-0.4, 0.8, -0.6, 0)
        _SunColor ("Sun", Vector) = (0.55, 0.55, 0.55, 0)
        _Ambient ("Ambient", Vector) = (0.45, 0.45, 0.45, 0)
        _FogColor ("Fog", Vector) = (0.03, 0.05, 0.09, 0)
        _Fog ("Fog start, length, power, grime", Vector) = (0, 5000, 1, 0)
        _Ground ("Ground y", Float) = -100000
        _FireA ("Fire A", Vector) = (0, 0, 0, 0)
        _FireB ("Fire B", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _Sun, _SunColor, _Ambient, _FogColor, _Fog, _FireA, _FireB;
            float _Ground;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 w : TEXCOORD1; float4 color : TEXCOORD2; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = v.normal;
                o.w = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
                return o;
            }
            float hash (float3 p)
            {
                p = frac(p * 0.3183099 + float3(0.1, 0.2, 0.3));
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }
            float noise (float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(hash(i), hash(i + float3(1,0,0)), f.x), lerp(hash(i + float3(0,1,0)), hash(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(hash(i + float3(0,0,1)), hash(i + float3(1,0,1)), f.x), lerp(hash(i + float3(0,1,1)), hash(i + float3(1,1,1)), f.x), f.y), f.z);
            }
            float3 fire (float4 f, float3 w, float3 n)
            {
                float3 d = f.xyz - w;
                float r2 = dot(d, d);
                return float3(1.0, 0.45, 0.12) * f.w * (0.35 + 0.65 * saturate(dot(n, d / sqrt(r2 + 1)))) / (1 + r2 / 2500);
            }
            float4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 light = _Ambient.rgb * (0.8 + 0.2 * n.y) + _SunColor.rgb * saturate(dot(n, normalize(_Sun.xyz)));
                light *= lerp(0.6, 1, saturate((i.w.y - _Ground) / 70 + saturate(n.y)));       // darkness in corners near the ground
                light += fire(_FireA, i.w, n) + fire(_FireB, i.w, n);
                float dist = distance(i.w, _WorldSpaceCameraPos);
                float fine = lerp(noise(i.w / 5.0), 0.5, saturate(dist / 2200));                 // keeps fine texture from shimmering far away
                float g = 0.55 * noise(i.w / 38.0) + 0.45 * fine;
                float grime = 1 + _Fog.w * (g - 0.55) * 1.5;
                float3 col = lerp(i.color.rgb, i.color.rgb * light * grime, step(0.5, i.color.a));
                float fog = pow(saturate((dist - _Fog.x) / _Fog.y), _Fog.z);
                return float4(lerp(col, _FogColor.rgb, fog), 1);
            }
            ENDCG
        }
    }
}
