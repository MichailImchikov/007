Shader "FPS/HoloEnergy"
{
    Properties
    {
        [HDR] _ColorA ("Primary Color", Color) = (0.25, 2.2, 3.0, 1)
        [HDR] _ColorB ("Secondary Color", Color) = (2.6, 0.35, 2.2, 1)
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
            Blend SrcAlpha One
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

                float fresnel = pow(1.0 - ndotv, _FresnelPow);
                float irid = 0.5 + 0.5 * sin((1.0 - ndotv) * 6.0 + _Time.y * 3.0 + i.positionWS.y * 3.0);
                float scan = 0.65 + 0.35 * sin(i.positionWS.y * _ScanFreq - _Time.y * _ScrollSpeed);

                float3 col = lerp(_ColorA.rgb, _ColorB.rgb, irid);
                float energy = (0.28 + 1.05 * fresnel) * scan * _Fade;
                float alpha = saturate(energy * 0.9);
                return half4(col * energy, alpha);
            }
            ENDHLSL
        }
    }
}
