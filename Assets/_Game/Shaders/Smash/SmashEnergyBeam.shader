Shader "FPS/Smash/EnergyBeam"
{
    Properties
    {
        [HDR] _BaseColor ("Beam Color", Color) = (0.2, 0.85, 1.0, 1.0)
        _Speed ("Scroll Speed", Float) = 12.0
        _Intensity ("HDR Intensity", Float) = 3.2
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Speed;
                float _Intensity;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(hash21(i), hash21(i + float2(1.0, 0.0)), f.x),
                    lerp(hash21(i + float2(0.0, 1.0)), hash21(i + float2(1.0, 1.0)), f.x),
                    f.y
                );
            }

            float fbm3(float2 p)
            {
                float v = 0.0;
                float a = 0.55;
                for (int k = 0; k < 3; k++)
                {
                    v += a * vnoise(p);
                    p = p * 2.12 + float2(9.3, 4.7);
                    a *= 0.48;
                }
                return v;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _Speed;
                float ySigned = (i.uv.y - 0.5) * 2.0;

                // Domain-warped high-energy plasma turbulence flowing along beam
                float f1 = fbm3(float2(i.uv.x * 6.5 - t * 0.85, i.uv.y * 3.5));
                float f2 = fbm3(float2(i.uv.x * 14.0 - t * 1.55, i.uv.y * 7.5 + f1 * 1.4));
                float turb = (f1 * 0.55 + f2 * 0.45) - 0.5;

                // 1. Blazing white-hot laser core filament
                float dyCore = abs(ySigned + turb * 0.16);
                float core = exp(-dyCore * dyCore * 42.0);

                // 2. Twin braided electric plasma helices twisting around the core!
                float helix1 = sin(i.uv.x * 16.0 - t * 1.7) * 0.34 + turb * 0.22;
                float helix2 = -sin(i.uv.x * 13.0 - t * 2.1 + 1.4) * 0.38 - turb * 0.18;
                float arc1 = exp(-pow((ySigned - helix1) * 9.5, 2.0)) * (0.55 + 0.45 * f2);
                float arc2 = exp(-pow((ySigned - helix2) * 11.0, 2.0)) * (0.45 + 0.55 * f1);

                // 3. Turbulent outer plasma sheath with chromatic edge
                float dySheath = abs(ySigned + turb * 0.34);
                float sheath = exp(-dySheath * dySheath * 4.5) * (0.45 + 0.75 * f2);

                float endCap = smoothstep(0.0, 0.055, i.uv.x) * smoothstep(1.0, 0.945, i.uv.x);
                float alpha = saturate((sheath * 0.78 + arc1 * 0.72 + arc2 * 0.55 + core * 1.15) * endCap) * _BaseColor.a;

                half3 deepEdge = max(half3(_BaseColor.b * 0.42 + _BaseColor.r * 0.58, _BaseColor.g * 0.42, _BaseColor.r * 0.30 + _BaseColor.b * 0.82), _BaseColor.rgb * 0.38);
                half3 col = lerp(deepEdge, _BaseColor.rgb, smoothstep(0.15, 0.75, sheath + arc1 + arc2));
                col = lerp(col, half3(1.0, 0.99, 0.97), saturate(core * 1.25 + (arc1 + arc2) * 0.42));

                return half4(col * (_Intensity * (0.88 + 0.34 * f2)), alpha);
            }
            ENDHLSL
        }
    }
}
