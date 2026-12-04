Shader "FPS/OrbitalBeam"
{
    Properties
    {
        [HDR] _CoreColor   ("Core Plasma", Color) = (4.6, 3.8, 2.2, 1)
        [HDR] _OuterColor  ("Outer Solar", Color) = (3.1, 0.78, 0.14, 1)
        [HDR] _AccentColor ("Ionized Accent", Color) = (2.5, 0.25, 0.85, 1)
        _ScrollSpeed ("Scroll Speed", Float) = 10.0
        _Intensity   ("Intensity", Float) = 1.45
        _Fade        ("Fade", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+12" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "OrbitalBeam"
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
                float4 _OuterColor;
                float4 _AccentColor;
                float _ScrollSpeed;
                float _Intensity;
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
                float ndotv = abs(dot(N, V));
                float vol = pow(ndotv, 1.75);

                float t = _Time.y;
                float h1 = 0.5 + 0.5 * sin(i.uv.x * 18.84955 + i.uv.y * 32.0 - t * _ScrollSpeed);
                float h2 = 0.5 + 0.5 * sin(i.uv.x * 12.56637 - i.uv.y * 22.0 - t * (_ScrollSpeed * 1.45));
                float surges = pow(0.5 + 0.5 * sin(i.uv.y * 14.0 + t * (_ScrollSpeed * 1.9) + h1 * 2.0), 3.0);
                float streaks = 0.5 + 0.5 * sin(i.uv.x * 43.9823 + sin(i.uv.y * 9.0 - t * 5.0) * 1.8);
                float topFade = smoothstep(1.0, 0.85, i.uv.y);
                float groundFlare = exp(-max(0.0, i.uv.y) * 22.0) * 2.1;

                float plasma = saturate(h1 * 0.48 + h2 * 0.36 + streaks * 0.3 + surges * 0.45);
                float coreMask = pow(ndotv, 2.8);
                float chromaticEdge = pow(1.0 - ndotv, 2.2) * ndotv * 2.4;

                float3 col = lerp(_OuterColor.rgb, _AccentColor.rgb, saturate(h2 * 0.65 + chromaticEdge));
                col = lerp(col, _CoreColor.rgb, saturate(coreMask * 0.85 + groundFlare * 0.45));

                float energy = (0.32 + 0.95 * pow(plasma, 1.35) + groundFlare) * vol * topFade * _Intensity * _Fade;
                float alpha = saturate(energy * 0.85);
                return half4(col * energy, alpha);
            }
            ENDHLSL
        }
    }
}
