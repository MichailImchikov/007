Shader "FPS/OrbitalGround"
{
    Properties
    {
        [HDR] _CoreColor  ("Core Heat", Color) = (4.8, 3.6, 1.6, 1)
        [HDR] _RingColor  ("Mandala Color", Color) = (2.8, 0.95, 0.18, 1)
        [HDR] _EmberColor ("Outer Ember", Color) = (2.1, 0.22, 0.48, 1)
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
            Blend SrcAlpha One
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
                float outerFade = smoothstep(1.0, 0.82, r);

                // Sacred-geometry mandala lines + locking ring
                float outerRing = exp(-pow((r - 0.92) / 0.025, 2.0));
                float ticks = pow(0.5 + 0.5 * cos(ang * 12.0 + t * 1.6), 14.0) * smoothstep(0.65, 0.85, r) * smoothstep(0.95, 0.88, r);
                float hexStar = exp(-pow((r - (0.58 + 0.14 * cos(ang * 6.0 - t * 2.8))) / 0.022, 2.0));
                float lockR = lerp(0.92, 0.14, _Charge);
                float lockRing = exp(-pow((r - lockR) / 0.024, 2.0)) * (1.0 - _Burn * 0.7);
                float mandala = (outerRing * 0.9 + ticks * 1.1 + hexStar * 0.85 + lockRing * (1.1 + _Charge)) * outerFade;

                // Molten crater + shock ripples during/after orbital impact
                float coreBlast = exp(-r * r * 5.2);
                float ripples = pow(0.5 + 0.5 * sin(r * 24.0 - t * 12.0), 4.0) * smoothstep(0.98, 0.1, r);
                float cracks = pow(saturate(sin(ang * 9.0 + r * 6.0) * sin(ang * 15.0 - r * 11.0)), 3.0) * smoothstep(0.95, 0.15, r);
                float burnEnergy = _Burn * (coreBlast * 1.85 + ripples * 0.65 + cracks * 1.25) * outerFade;

                half3 col = _RingColor.rgb * mandala
                          + _CoreColor.rgb * (coreBlast * _Burn * 1.45 + lockRing * _Charge * 0.6)
                          + _EmberColor.rgb * ((cracks * 1.4 + ripples * 0.7) * _Burn + outerRing * 0.35);

                float alpha = saturate((mandala * 0.8 + burnEnergy) * _Fade);
                return half4(col * _Fade, alpha);
            }
            ENDHLSL
        }
    }
}
