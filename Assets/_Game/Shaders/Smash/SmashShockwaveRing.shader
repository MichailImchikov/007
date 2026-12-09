Shader "FPS/Smash/ShockwaveRing"
{
    Properties
    {
        [HDR] _BaseColor ("Ring Color", Color) = (0.15, 0.9, 1.0, 1.0)
        _Progress ("Progress", Range(0, 1)) = 0.25
        _Thickness ("Ring Thickness", Range(0.02, 0.45)) = 0.14
        _Spikes ("Plasma Turbulence", Float) = 14.0
        _Intensity ("HDR Intensity", Float) = 2.8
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
                float _Thickness;
                float _Spikes;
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
                float a = 0.52;
                float2x2 rot = float2x2(0.80, 0.60, -0.60, 0.80);
                for (int k = 0; k < 3; k++)
                {
                    v += a * vnoise(p);
                    p = mul(rot, p) * 2.15 + float2(13.7, 7.3);
                    a *= 0.50;
                }
                return v;
            }

            half3 shiftDeepEdge(half3 c)
            {
                // Rich chromatic shift toward deeper complementary hue on outer plasma wake
                half3 shifted = half3(c.b * 0.45 + c.r * 0.55, c.g * 0.42, c.r * 0.35 + c.b * 0.78);
                return max(shifted, c * 0.35);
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
                float t = _Time.y;

                // Seamless polar-free 2D domain-warped FBM plasma (zero seam, zero repetitive sine petals!)
                float swirlAng = t * 2.6 - r * 3.8;
                float cs = cos(swirlAng), sn = sin(swirlAng);
                float2 rotDir = float2(dir.x * cs - dir.y * sn, dir.x * sn + dir.y * cs);
                float2 warp = float2(
                    fbm3(rotDir * 2.8 + float2(t * 0.9, -r * 2.2)),
                    fbm3(rotDir * 2.8 + float2(-t * 0.7 + 5.2, r * 2.4))
                );
                float plasma = fbm3(rotDir * (2.6 + _Spikes * 0.14) + warp * 1.45 - float2(0.0, t * 2.1));
                float fine = fbm3(dir * 7.5 - float2(t * 2.8, r * 6.5));

                float rad = lerp(0.16, 0.88, 1.0 - pow(1.0 - prog, 2.3)) + (plasma - 0.5) * 0.085;
                float thick = max(0.018, _Thickness * (0.68 - prog * 0.36));

                // 1. Razor-crisp bright leading shock-front ring
                float leadDist = abs(r - rad);
                float leadingArc = exp(-pow(leadDist / (thick * 0.42), 2.0));

                // 2. Turbulent smoky plasma wake trailing behind the leading front
                float behind = saturate((rad - r) / max(0.08, thick * 2.8));
                float wakeMask = smoothstep(rad + thick * 0.4, rad - thick * 0.1, r)
                               * smoothstep(max(0.02, rad - thick * 3.0), rad - thick * 0.25, r);
                float wake = wakeMask * smoothstep(0.28, 0.82, plasma * 0.72 + fine * 0.42) * (1.0 - behind * 0.55);

                // 3. Delicate inner counter-rotating resonance filament
                float rad2 = max(0.05, rad - thick * 1.65);
                float innerRing = exp(-pow((r - rad2) / (thick * 0.28), 2.0)) * (0.35 + 0.65 * fine) * 0.52;

                // 4. Sparkling plasma micro-embers riding the shock perimeter
                float sparks = pow(saturate(fine * 1.15), 5.0) * smoothstep(thick * 2.2, 0.0, leadDist) * 1.6;

                float edgeClip = smoothstep(1.0, 0.86, r);
                float fade = saturate(1.0 - pow(prog, 1.55));
                float energy = (leadingArc * (0.78 + 0.35 * fine) + wake * 0.92 + innerRing + sparks) * edgeClip;
                float alpha = saturate(energy * fade) * _BaseColor.a;

                // 3-tone AAA chromatic color ramp: deep chromatic wake -> vivid base -> white-hot filament core
                half3 deepCol = shiftDeepEdge(_BaseColor.rgb);
                half3 hotCol = lerp(_BaseColor.rgb, half3(1.0, 0.99, 0.96), 0.88);
                half3 col = lerp(deepCol, _BaseColor.rgb, smoothstep(0.15, 0.72, plasma + leadingArc * 0.5));
                col = lerp(col, hotCol, saturate(leadingArc * 0.78 + sparks * 0.65));

                return half4(col * (_Intensity * (0.85 + 0.35 * plasma)), alpha);
            }
            ENDHLSL
        }
    }
}
