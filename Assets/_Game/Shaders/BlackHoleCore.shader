Shader "FPS/BlackHoleCore"
{
    Properties
    {
        [HDR] _RimColor ("Photon Rim Color", Color) = (2.8, 1.85, 0.75, 1)
        [HDR] _OuterColor ("Outer Glow Color", Color) = (0.95, 0.35, 1.8, 1)
        _RimPower ("Rim Sharpness", Range(1, 10)) = 4.2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "BlackHoleCore"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _RimColor;
                float4 _OuterColor;
                float _RimPower;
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
                float ndotv = saturate(dot(N, V));

                // Pure pitch-black event horizon in the center; sharp photon ring at grazing edges
                float fresnel = pow(1.0 - ndotv, _RimPower);
                float innerHorizon = smoothstep(0.32, 0.04, ndotv);
                float shimmer = 0.85 + 0.15 * sin(_Time.y * 8.0 + i.positionWS.y * 12.0 + i.positionWS.x * 9.0);

                float3 col = _OuterColor.rgb * fresnel * 1.4 + _RimColor.rgb * pow(1.0 - ndotv, _RimPower * 1.8) * innerHorizon;
                col *= shimmer * innerHorizon;
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
