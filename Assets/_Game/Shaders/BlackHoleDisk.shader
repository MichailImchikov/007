Shader "FPS/BlackHoleDisk"
{
    Properties
    {
        [HDR] _InnerColor ("Inner Photon Color", Color) = (2.3, 1.45, 0.45, 1)
        [HDR] _MidColor   ("Mid Accretion Color", Color)  = (1.45, 0.32, 0.72, 1)
        [HDR] _OuterColor ("Outer Swirl Color", Color)    = (0.42, 0.12, 1.15, 1)
        _DarkColor ("Dust Lane Color", Color) = (0.04, 0.01, 0.06, 1)
        _InnerR    ("Inner Radius", Range(0.05, 0.7)) = 0.24
        _SwirlSpeed("Swirl Speed", Float) = 3.8
        _ArmCount  ("Spiral Arms", Float) = 3.0
        _Intensity ("Intensity", Float) = 1.15
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "BlackHoleDisk"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _InnerColor;
                float4 _MidColor;
                float4 _OuterColor;
                float4 _DarkColor;
                float _InnerR;
                float _SwirlSpeed;
                float _ArmCount;
                float _Intensity;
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
                float t = _Time.y * _SwirlSpeed;

                float innerMask = smoothstep(_InnerR * 0.82, _InnerR * 1.16, r);
                float outerMask = smoothstep(1.0, 0.32, r);
                float radialMask = innerMask * outerMask;

                // Keplerian differential swirl with domain-warped turbulence
                float logR = log(max(r, 0.05));
                float warp = 0.55 * sin(ang * (_ArmCount + 1.0) - logR * 7.0 + t * 1.15);
                float swirl1 = 0.5 + 0.5 * sin(ang * _ArmCount - logR * 11.5 + t * (1.2 + 0.35 / max(r, 0.14)) + warp);
                float swirl2 = 0.5 + 0.5 * sin(ang * (_ArmCount * 2.0 + 1.0) - logR * 18.0 + t * 1.85 - warp * 1.4);
                float rings  = 0.5 + 0.5 * sin(r * 34.0 - t * 2.6 + swirl1 * 2.2);

                // Carve dark dust lanes between bright accretion filaments
                float rawPlasma = saturate(swirl1 * 0.55 + swirl2 * 0.32 + rings * 0.28);
                float filament = smoothstep(0.28, 0.86, rawPlasma);
                float dustLane = smoothstep(0.45, 0.12, rawPlasma) * radialMask;

                // Sharp golden photon ring right outside the event horizon
                float hotRing = exp(-pow((r - _InnerR * 1.12) / 0.055, 2.0));

                // Relativistic Doppler beaming: one side hotter & brighter
                float doppler = 0.72 + 0.42 * (0.5 + 0.5 * cos(ang - 0.65));

                float radialNorm = saturate((r - _InnerR) / max(0.05, 1.0 - _InnerR));
                float3 plasmaCol = lerp(_InnerColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.40, radialNorm));
                plasmaCol = lerp(plasmaCol, _OuterColor.rgb, smoothstep(0.32, 0.92, radialNorm));
                plasmaCol *= doppler;

                float3 col = lerp(_DarkColor.rgb, plasmaCol, saturate(filament * 1.1 + hotRing));
                col += _InnerColor.rgb * hotRing * 1.15 * doppler;
                col *= _Intensity;
                col = col / (1.0 + col * 0.25); // soft tone compression prevents white washout

                float alpha = saturate((filament * 0.85 + dustLane * 0.48) * radialMask + hotRing * 0.92 * outerMask);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
