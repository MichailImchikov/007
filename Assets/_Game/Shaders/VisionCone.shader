Shader "FPS/VisionCone"
{
    Properties
    {
        [HDR] _ConeColor  ("Cone Fill Color", Color) = (0.14, 0.85, 1.15, 1)
        [HDR] _EdgeColor  ("Flank & LiDAR Edge", Color) = (0.45, 1.45, 1.85, 1)
        [HDR] _AlertColor ("Enemy Spotted Accent", Color) = (1.75, 0.25, 0.55, 1)
        _MaxRange ("Max Range", Float) = 22.0
        _Alert    ("Alert Blend", Range(0, 1)) = 0.0
        _Fade     ("Fade", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+3" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "VisionCone"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ConeColor;
                float4 _EdgeColor;
                float4 _AlertColor;
                float _MaxRange;
                float _Alert;
                float _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0; // x = signed angle [-1..1], y = world distance along ray (meters)
                float4 color      : COLOR;     // r = rayHitWall (0..1), g = normalized ray fraction (0 at player, 1 at ray end)
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float angNorm = i.uv.x; // -1 left flank, 0 center, +1 right flank
                float dist = i.uv.y;    // meters from player
                float distNorm = saturate(dist / max(1.0, _MaxRange));
                float rayFrac = i.color.g;
                float hitWall = i.color.r;
                float t = _Time.y;

                // Soft radial falloff (clearer near origin, feathers softly at max range unless stopped by a wall)
                float rangeFade = lerp(smoothstep(1.0, 0.72, distNorm), 1.0, hitWall * 0.78);
                float nearFade = smoothstep(0.18, 0.85, dist);

                // Crisp luminous flank boundary beams
                float absAng = abs(angNorm);
                float flankBeam = smoothstep(0.955, 0.998, absAng) * nearFade;
                float flankFlow = 0.72 + 0.28 * sin(dist * 1.4 - t * 7.0);

                // Outward-sweeping LiDAR / sonar arc wave
                float sweepPhase = frac(dist / max(1.0, _MaxRange) - t * 0.42);
                float sweepArc = exp(-pow(sweepPhase / 0.065, 2.0)) * nearFade * rangeFade;

                // Tactical concentric distance rings every 4m + radial degree spokes
                float ringMod = abs(frac(dist * 0.25 + 0.5) - 0.5);
                float rangeRings = smoothstep(0.036, 0.008, ringMod) * smoothstep(1.8, 3.2, dist) * rangeFade * 0.58;

                float spokeMod = abs(frac(angNorm * 3.0 + 0.5) - 0.5);
                float spokes = smoothstep(0.030, 0.006, spokeMod) * smoothstep(1.5, 3.0, dist) * (1.0 - smoothstep(0.92, 0.99, absAng)) * 0.30;

                // Outer arc border (for non-wall rays reaching max range)
                float outerArc = exp(-pow((distNorm - 0.985) / 0.018, 2.0)) * (1.0 - hitWall * 0.85);

                // Bright LiDAR contact highlight where the cone hits walls/cover
                float wallEdge = smoothstep(0.935, 0.998, rayFrac) * hitWall;

                // Base cone wash — crisp translucent cyan-teal highlight
                float baseWash = (0.16 + 0.11 * (1.0 - distNorm)) * nearFade * rangeFade;

                half3 activeEdge = lerp(_EdgeColor.rgb, _AlertColor.rgb, _Alert * 0.85);
                half3 activeFill = lerp(_ConeColor.rgb, _AlertColor.rgb, _Alert * 0.35);

                half3 col = activeFill * (baseWash * 1.3 + rangeRings * 1.15 + spokes)
                          + activeEdge * (flankBeam * flankFlow * 1.4 + sweepArc * 1.05 + outerArc * 1.05 + wallEdge * 1.5);
                col = col / (1.0 + col * 0.25);

                float alpha = saturate((baseWash + flankBeam * 0.78 + sweepArc * 0.38 + rangeRings * 0.52 + spokes * 0.28 + outerArc * 0.62 + wallEdge * 0.88) * _Fade);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
