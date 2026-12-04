Shader "FPS/HoloEnergy"
{
    Properties
    {
        [HDR] _ColorA ("Primary Color", Color) = (0.25, 1.85, 2.45, 1)
        [HDR] _ColorB ("Secondary Color", Color) = (2.15, 0.35, 1.85, 1)
        _FresnelPow  ("Fresnel Power", Float) = 1.8
        _ScanFreq    ("Scanline Freq", Float) = 24.0
        _ScrollSpeed ("Scroll Speed", Float) = 5.0
        _Fade        ("Fade", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+8" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "HoloEnergy"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ColorA;
                float4 _ColorB;
                float _FresnelPow;
                float _ScanFreq;
                float _ScrollSpeed;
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
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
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

                float t = _Time.y;
                float fresnel = pow(1.0 - ndotv, _FresnelPow);
                float irid = 0.5 + 0.5 * sin((1.0 - ndotv) * 6.0 + t * 3.2 + i.positionWS.y * 3.0);

                // Crisp scanlines + traveling bright energy sweep + subtle diagonal holographic lattice
                float scan = 0.55 + 0.45 * sin(i.positionWS.y * _ScanFreq - t * _ScrollSpeed);
                float sweep = pow(0.5 + 0.5 * sin(i.positionWS.y * (_ScanFreq * 0.14) - t * (_ScrollSpeed * 0.85)), 8.0);
                float gridA = abs(frac((i.positionWS.x + i.positionWS.z) * 3.5 + i.positionWS.y * 2.0) - 0.5);
                float gridB = abs(frac((i.positionWS.x - i.positionWS.z) * 3.5 - i.positionWS.y * 2.0) - 0.5);
                float lattice = smoothstep(0.42, 0.49, max(gridA, gridB)) * 0.45;

                float3 darkTint = lerp(_ColorA.rgb, _ColorB.rgb, irid) * 0.10;
                float3 brightCol = lerp(_ColorA.rgb, _ColorB.rgb, irid);
                float energy = (0.32 + 1.15 * fresnel + sweep * 0.75 + lattice) * scan;

                float3 col = lerp(darkTint, brightCol * energy, saturate(0.35 + fresnel * 0.85 + sweep + lattice));
                col = col / (1.0 + col * 0.25); // soft tone compression prevents white washout

                float alpha = saturate((0.22 + fresnel * 0.72 + sweep * 0.32 + lattice * 0.25) * scan * _Fade);
                return half4(col * _Fade, alpha);
            }
            ENDHLSL
        }
    }
}
