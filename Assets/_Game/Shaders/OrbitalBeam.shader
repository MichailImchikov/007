Shader "FPS/OrbitalBeam"
{
    Properties
    {
        [HDR] _CoreColor   ("Core Spine", Color) = (2.2, 1.85, 1.2, 1)
        [HDR] _OuterColor  ("Plasma Filament", Color) = (1.65, 0.52, 0.10, 1)
        [HDR] _AccentColor ("Ionized Magenta", Color) = (1.35, 0.18, 0.55, 1)
        _DarkColor   ("Trough Smoke Color", Color) = (0.14, 0.03, 0.05, 1)
        _ScrollSpeed ("Scroll Speed", Float) = 10.0
        _Intensity   ("Intensity", Float) = 1.0
        _RimOnly     ("Corona Rim Mode", Range(0, 1)) = 0.0
        _Fade        ("Fade", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+12" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "OrbitalBeam"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CoreColor;
                float4 _OuterColor;
                float4 _AccentColor;
                float4 _DarkColor;
                float _ScrollSpeed;
                float _Intensity;
                float _RimOnly;
                float _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float ndotv = saturate(dot(N, V));

                float bodyVol = pow(ndotv, 1.35);
                float rimVol = pow(1.0 - ndotv, 1.55) * smoothstep(0.02, 0.28, ndotv) * 2.2;
                float vol = lerp(bodyVol, rimVol, _RimOnly);

                float t = _Time.y;
                float h1 = 0.5 + 0.5 * sin(i.uv.x * 18.84955 + i.uv.y * 32.0 - t * _ScrollSpeed);
                float h2 = 0.5 + 0.5 * sin(i.uv.x * 12.56637 - i.uv.y * 22.0 - t * (_ScrollSpeed * 1.45));
                float streaks = 0.5 + 0.5 * sin(i.uv.x * 43.9823 + sin(i.uv.y * 9.0 - t * 5.0) * 1.8);
                float surges = pow(0.5 + 0.5 * sin(i.uv.y * 14.0 + t * (_ScrollSpeed * 1.9) + h1 * 2.0), 3.0);

                float rawPlasma = saturate(h1 * 0.45 + h2 * 0.35 + streaks * 0.25 + surges * 0.35);
                float filament = smoothstep(0.32, 0.88, rawPlasma);
                float spine = pow(ndotv, 4.0) * (1.0 - _RimOnly);

                float topFade = smoothstep(1.0, 0.85, i.uv.y);
                float groundWarmth = exp(-max(0.0, i.uv.y) * 18.0) * 0.55;

                float3 plasmaCol = lerp(_OuterColor.rgb, _AccentColor.rgb, saturate(h2 * 0.65 + (1.0 - ndotv) * 0.45));
                float3 col = lerp(_DarkColor.rgb, plasmaCol, filament);
                col = lerp(col, _CoreColor.rgb, saturate(spine * 0.85 + groundWarmth * (1.0 - _RimOnly) * 0.5));
                col *= _Intensity;
                col = col / (1.0 + col * 0.22); // soft tone compression prevents white washout

                float alpha = saturate((0.28 + 0.62 * filament + spine * 0.45 + groundWarmth * 0.35) * vol * topFade * _Fade);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
