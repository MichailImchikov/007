Shader "FPS/Smash/EnergySlash"
{
    Properties
    {
        [HDR] _BaseColor ("Tint Color", Color) = (0.15, 0.9, 1.0, 1.0)
        _Speed ("Scroll Speed", Float) = 6.0
        _NoiseScale ("Noise Scale", Float) = 8.0
        _Intensity ("HDR Intensity", Float) = 2.6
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
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Speed;
                float _NoiseScale;
                float _Intensity;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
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
                float a = 0.54;
                for (int k = 0; k < 3; k++)
                {
                    v += a * vnoise(p);
                    p = p * 2.15 + float2(11.3, 5.9);
                    a *= 0.48;
                }
                return v;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionHCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                float t = _Time.y * _Speed;

                // Domain-warped stretched anime slash wisps + crisp trailing embers!
                float n1 = fbm3(float2(uv.x * (_NoiseScale * 0.55) - t * 0.9, uv.y * 6.5));
                float n2 = fbm3(float2(uv.x * (_NoiseScale * 1.45) - t * 1.4, uv.y * 14.0 + n1 * 1.2));
                float wisps = n1 * 0.55 + n2 * 0.45;

                // Razor-bright outer blade tip edge + wispy trailing dissolution
                float tipEdge = smoothstep(0.06, 0.88, uv.y);
                float razor = exp(-pow((1.0 - uv.y) * 9.5, 2.0)) * smoothstep(0.85, 0.0, uv.x);
                float tailFade = pow(saturate(1.0 - uv.x), 1.45);
                float headFade = smoothstep(0.0, 0.04, uv.x);

                float erode = smoothstep(uv.x * 0.78, uv.x * 0.78 + 0.30, wisps + 0.24 * (1.0 - uv.x));
                float embers = pow(saturate(n2 * 1.15), 5.0) * smoothstep(0.2, 0.9, uv.y) * (1.0 - uv.x) * 1.8;

                float alpha = saturate((tailFade * headFade * tipEdge * erode + razor * 0.9 + embers) * i.color.a * _BaseColor.a);

                half3 baseRgb = i.color.rgb * _BaseColor.rgb;
                half3 deepEdge = max(half3(baseRgb.b * 0.42 + baseRgb.r * 0.58, baseRgb.g * 0.42, baseRgb.b * 0.82 + baseRgb.r * 0.30), baseRgb * 0.38);
                half3 col = lerp(deepEdge, baseRgb, smoothstep(0.18, 0.75, wisps + tipEdge * 0.4));
                col = lerp(col, half3(1.0, 0.99, 0.96), saturate(razor * 1.1 + embers * 0.7));

                return half4(col * (_Intensity * (0.85 + 0.45 * wisps)), alpha);
            }
            ENDHLSL
        }
    }
}
