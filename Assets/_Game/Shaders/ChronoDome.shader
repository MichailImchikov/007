Shader "FPS/ChronoDome"
{
    Properties
    {
        [HDR] _EdgeColor ("Edge Glow", Color) = (0.32, 1.75, 2.35, 1)
        [HDR] _HexColor  ("Hex Grid Color", Color) = (2.15, 1.55, 0.45, 1)
        _BaseColor ("Interior Tint", Color) = (0.03, 0.11, 0.26, 0.16)
        _HexScale  ("Hex Scale", Float) = 6.0
        _PulseSpeed("Pulse Speed", Float) = 2.4
        _Fade      ("Fade", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ChronoDome"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _EdgeColor;
                float4 _HexColor;
                float4 _BaseColor;
                float _HexScale;
                float _PulseSpeed;
                float _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 posOS      : TEXCOORD2;
                float3 normalOS   : TEXCOORD3;
            };

            float HexDist(float2 p)
            {
                p = abs(p);
                float c = dot(p, normalize(float2(1.0, 1.7320508)));
                return max(c, p.x);
            }

            float HexBorder(float2 uv, float width)
            {
                float2 r = float2(1.0, 1.7320508);
                float2 h = r * 0.5;
                float2 a = uv - r * floor(uv / r) - h;
                float2 b = (uv - h) - r * floor((uv - h) / r) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                float edgeDist = 0.5 - HexDist(gv);
                return smoothstep(width, 0.012, edgeDist);
            }

            float TriplanarHex(float3 p, float3 n, float scale, float width)
            {
                float3 w = pow(abs(n), 4.0);
                w /= max(0.0001, w.x + w.y + w.z);
                float hx = HexBorder(p.zy * scale, width);
                float hy = HexBorder(p.xz * scale, width);
                float hz = HexBorder(p.xy * scale, width);
                return hx * w.x + hy * w.y + hz * w.z;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posOS = v.positionOS.xyz;
                o.normalOS = v.normalOS;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float ndotv = abs(dot(N, V));

                float fresnel = pow(1.0 - ndotv, 2.4);
                float3 nOS = normalize(i.normalOS);
                float3 pOS = normalize(i.posOS);

                // Pole-free triplanar geodesic hex lattice
                float hexPrimary = TriplanarHex(pOS, nOS, _HexScale * 1.35, 0.068);
                float hexSub = TriplanarHex(pOS, nOS, _HexScale * 2.7, 0.052) * 0.35;

                // Dual traveling temporal waves + crisp equatorial/base anchor ring
                float t = _Time.y;
                float scanDown = pow(0.5 + 0.5 * sin(i.positionWS.y * 2.2 - t * _PulseSpeed), 7.0);
                float scanUp   = pow(0.5 + 0.5 * sin(i.positionWS.y * 1.4 + t * (_PulseSpeed * 0.65)), 9.0);
                float baseRing = exp(-pow(pOS.y / 0.11, 2.0)) * 0.75;
                float shimmer  = 0.78 + 0.22 * sin(t * 3.8 + pOS.y * 10.0 + pOS.x * 6.0);

                float hexGlow = (hexPrimary + hexSub) * (0.45 + 1.15 * scanDown + 0.65 * fresnel + baseRing * 0.5) * shimmer;
                float3 col = _BaseColor.rgb
                           + _HexColor.rgb * hexGlow
                           + _EdgeColor.rgb * (fresnel * 1.3 + scanDown * 0.45 + scanUp * 0.35 + baseRing * 0.65);

                col = col / (1.0 + col * 0.22); // prevent URP Bloom washout

                float alpha = saturate((_BaseColor.a + (hexPrimary + hexSub * 0.6) * (0.38 + 0.45 * fresnel) + fresnel * 0.78 + scanDown * 0.2 + baseRing * 0.32) * _Fade);
                return half4(col * _Fade, alpha);
            }
            ENDHLSL
        }
    }
}
