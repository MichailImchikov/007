Shader "FPS/OrbitalGround"
{
    Properties
    {
        [HDR] _CoreColor   ("Molten Core", Color) = (2.1, 1.45, 0.55, 1)
        [HDR] _RingColor   ("Mandala Gold", Color) = (1.85, 0.82, 0.16, 1)
        [HDR] _EmberColor  ("Lava Cracks", Color) = (1.6, 0.24, 0.12, 1)
        _ScorchColor ("Charred Crater", Color) = (0.04, 0.02, 0.02, 0.86)
        _Charge ("Charge 0..1", Range(0, 1)) = 0.0
        _Burn   ("Burn 0..1", Range(0, 1)) = 0.0
        _Fade   ("Fade", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+6" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "OrbitalGround"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _RingColor;
                float4 _EmberColor;
                float4 _ScorchColor;
                float _Charge;
                float _Burn;
                float _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                if (r > 1.0) discard;

                float ang = atan2(p.y, p.x);
                float t = _Time.y;
                float outerFade = smoothstep(1.0, 0.84, r);

                // Sharp sacred-geometry mandala & lock ring
                float outerRing = exp(-pow((r - 0.92) / 0.02, 2.0));
                float ticks = pow(0.5 + 0.5 * cos(ang * 12.0 + t * 1.6), 16.0) * smoothstep(0.66, 0.85, r) * smoothstep(0.95, 0.88, r);
                float hexStar = exp(-pow((r - (0.58 + 0.14 * cos(ang * 6.0 - t * 2.8))) / 0.018, 2.0));
                float lockR = lerp(0.92, 0.14, _Charge);
                float lockRing = exp(-pow((r - lockR) / 0.022, 2.0)) * (1.0 - _Burn * 0.8);
                float mandala = saturate(outerRing * 0.9 + ticks * 1.15 + hexStar * 0.9 + lockRing * (0.95 + _Charge * 0.5)) * outerFade;

                // Obsidian scorched crater + sharp glowing lava cracks + ripples
                float craterMask = smoothstep(0.92, 0.25, r) * _Burn;
                float crackPattern = abs(sin(ang * 9.0 + r * 6.5) * sin(ang * 15.0 - r * 11.5));
                float cracks = smoothstep(0.74, 0.97, crackPattern) * smoothstep(0.92, 0.18, r) * _Burn;
                float ripples = pow(0.5 + 0.5 * sin(r * 22.0 - t * 11.0), 6.0) * smoothstep(0.96, 0.12, r) * _Burn;
                float moltenCenter = exp(-r * r * 11.0) * _Burn;

                float darkAlpha = saturate(craterMask * _ScorchColor.a + _Charge * 0.22 * smoothstep(0.94, 0.3, r));
                half3 glowCol = _RingColor.rgb * (mandala * (1.0 - _Burn * 0.45))
                              + _EmberColor.rgb * (cracks * 1.45 + ripples * 0.8)
                              + _CoreColor.rgb * (moltenCenter * 1.35 + lockRing * _Charge * 0.4);

                half3 col = lerp(_ScorchColor.rgb, glowCol, saturate(mandala + cracks + ripples * 0.5 + moltenCenter));
                float alpha = saturate((darkAlpha + mandala * 0.78 + cracks * 0.9 + ripples * 0.45 + moltenCenter * 0.85) * outerFade * _Fade);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
