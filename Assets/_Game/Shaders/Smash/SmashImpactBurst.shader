Shader "FPS/Smash/ImpactBurst"
{
    Properties
    {
        [HDR] _BaseColor ("Burst Color", Color) = (1.0, 0.85, 0.25, 1.0)
        _Progress ("Progress", Range(0, 1)) = 0.15
        _Rays ("Ray Count", Float) = 10.0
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
                float _Progress;
                float _Rays;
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

            half3 shiftOuter(half3 c)
            {
                return max(half3(c.r * 0.65 + c.b * 0.35, c.g * 0.45, c.b * 0.72 + c.r * 0.32), c * 0.4);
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
                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                float2 dir = p / max(r, 1e-4);
                float prog = saturate(_Progress);

                // 1. Crisp cinematic anime anamorphic cross-flare (sharp horizontal + vertical diamond streaks!)
                float crossX = exp(-abs(p.y) * lerp(18.0, 34.0, prog)) * smoothstep(0.95, 0.05, abs(p.x));
                float crossY = exp(-abs(p.x) * lerp(22.0, 42.0, prog)) * smoothstep(0.75, 0.05, abs(p.y));
                float flare = (crossX * 0.95 + crossY * 0.65) * (1.0 - prog * 0.65);

                // 2. Organic multi-frequency noisy plasma rays (NOT uniform polygon spikes!)
                float nRay1 = vnoise(dir * (_Rays * 0.55) + float2(prog * 3.0, -r * 1.6));
                float nRay2 = vnoise(dir * (_Rays * 1.35) - float2(prog * 5.0, r * 3.2));
                float rays = pow(saturate(nRay1 * 0.62 + nRay2 * 0.55), 2.4);
                float reach = lerp(0.32, 0.96, rays);
                float radialMask = smoothstep(reach, reach * 0.14, r) * smoothstep(prog * 0.48 - 0.14, prog * 0.48 + 0.10, r);

                // 3. Sharp expanding inner impact shockwave ring
                float ringRad = lerp(0.12, 0.84, 1.0 - pow(1.0 - prog, 2.5));
                float shock = exp(-pow((r - ringRad) / 0.055, 2.0)) * (0.65 + 0.55 * nRay2);

                // 4. Blinding incandescent hit-flash core
                float core = exp(-r * r * lerp(12.0, 32.0, prog)) * (1.0 - prog * 0.85);

                // 5. Tiny radial flying micro-sparks
                float sparkField = pow(saturate(vnoise(dir * 16.0 - float2(0.0, prog * 8.0)) * vnoise(p * 12.0 - dir * prog * 6.0)), 3.2) * 3.0;
                float sparks = sparkField * smoothstep(0.92, 0.25, r) * smoothstep(0.08, 0.28, r);

                float total = (flare * 0.85 + radialMask * rays * 1.15 + shock * 0.72 + core * 1.35 + sparks) * smoothstep(1.0, 0.84, r);
                float fade = saturate(1.0 - pow(prog, 1.35));
                float alpha = saturate(total * fade) * _BaseColor.a;

                half3 deepCol = shiftOuter(_BaseColor.rgb);
                half3 col = lerp(deepCol, _BaseColor.rgb, smoothstep(0.1, 0.7, rays + shock));
                col = lerp(col, half3(1.0, 0.99, 0.95), saturate(core * 1.15 + flare * 0.65 + sparks * 0.55));

                return half4(col * _Intensity, alpha);
            }
            ENDHLSL
        }
    }
}
