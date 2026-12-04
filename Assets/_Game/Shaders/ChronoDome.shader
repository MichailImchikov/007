Shader "FPS/ChronoDome"
{
    Properties
    {
        [HDR] _EdgeColor ("Edge Glow", Color) = (0.4, 2.05, 2.75, 1)
        [HDR] _HexColor  ("Hex Grid Color", Color) = (2.5, 1.85, 0.6, 1)
        _BaseColor ("Interior Tint", Color) = (0.04, 0.15, 0.34, 0.13)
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
                return smoothstep(width, 0.01, edgeDist);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posOS = v.positionOS.xyz;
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

                float fresnel = pow(1.0 - ndotv, 2.3);

                float3 dir = normalize(i.posOS);
                float u = (atan2(dir.z, dir.x) / 3.14159265 + 1.0) * _HexScale;
                float v = (asin(clamp(dir.y, -0.999, 0.999)) / 1.57079633 + 1.0) * (_HexScale * 0.85);
                float2 hexUV = float2(u, v);

                float hexPrimary = HexBorder(hexUV, 0.072);
                float hexSub = HexBorder(hexUV * 2.0, 0.055) * 0.42;

                float scan = pow(0.5 + 0.5 * sin(i.positionWS.y * 2.4 - _Time.y * _PulseSpeed), 5.0);
                float shimmer = 0.72 + 0.28 * sin(_Time.y * 3.6 + dir.y * 9.0 + dir.x * 5.0);

                float3 col = _BaseColor.rgb
                           + _HexColor.rgb * (hexPrimary + hexSub) * (0.48 + 1.0 * scan + 0.55 * fresnel) * shimmer
                           + _EdgeColor.rgb * (fresnel * 1.25 + scan * 0.42);

                float alpha = saturate((_BaseColor.a + (hexPrimary + hexSub * 0.7) * (0.34 + 0.45 * fresnel) + fresnel * 0.8 + scan * 0.18) * _Fade);
                return half4(col * _Fade, alpha);
            }
            ENDHLSL
        }
    }
}
