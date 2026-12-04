Shader "FPS/BlackHoleDisk"
{
    Properties
    {
        [HDR] _InnerColor ("Inner Photon Color", Color) = (3.2, 2.2, 0.95, 1)
        [HDR] _MidColor   ("Mid Accretion Color", Color)  = (1.8, 0.45, 0.85, 1)
        [HDR] _OuterColor ("Outer Swirl Color", Color)    = (0.45, 0.15, 1.35, 1)
        _InnerR    ("Inner Radius", Range(0.05, 0.7)) = 0.24
        _SwirlSpeed("Swirl Speed", Float) = 3.8
        _ArmCount  ("Spiral Arms", Float) = 3.0
        _Intensity ("Intensity", Float) = 1.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "BlackHoleDisk"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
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

                // Smooth inner event-horizon cutoff & soft outer fade
                float innerMask = smoothstep(_InnerR * 0.75, _InnerR * 1.18, r);
                float outerMask = smoothstep(1.0, 0.36, r);
                float radialMask = innerMask * outerMask;

                // Keplerian differential swirl: faster near center
                float logR = log(max(r, 0.05));
                float swirl1 = 0.5 + 0.5 * sin(ang * _ArmCount - logR * 10.0 + t * (1.2 + 0.35 / max(r, 0.15)));
                float swirl2 = 0.5 + 0.5 * sin(ang * (_ArmCount + 2.0) - logR * 16.0 + t * 1.65);
                float rings  = 0.5 + 0.5 * sin(r * 28.0 - t * 2.4 + swirl1 * 1.5);

                float filaments = saturate(swirl1 * 0.65 + swirl2 * 0.4 + rings * 0.25);
                float hotRing = exp(-pow((r - _InnerR * 1.15) / 0.08, 2.0));

                float radialNorm = saturate((r - _InnerR) / max(0.05, 1.0 - _InnerR));
                float3 col = lerp(_InnerColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.42, radialNorm));
                col = lerp(col, _OuterColor.rgb, smoothstep(0.35, 0.95, radialNorm));

                float energy = (0.32 + 0.95 * pow(filaments, 1.6)) * radialMask + hotRing * 1.35 * outerMask;
                float alpha = saturate(energy * 0.85);
                return half4(col * energy * _Intensity, alpha);
            }
            ENDHLSL
        }
    }
}
