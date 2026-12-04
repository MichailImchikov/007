Shader "FPS/BlackHoleCore"
{
    Properties
    {
        [HDR] _RimColor   ("Photon Rim Color", Color) = (2.4, 1.55, 0.55, 1)
        [HDR] _OuterColor ("Outer Lensing Halo", Color) = (0.95, 0.25, 1.65, 1)
        _RimPower ("Rim Sharpness", Range(1, 10)) = 4.6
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
                float3 normalOS   : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.normalOS = v.normalOS;
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float ndotv = saturate(dot(N, V));

                float t = _Time.y;
                float ang = atan2(i.normalOS.z, i.normalOS.x);

                // Pitch-black event horizon center with razor-sharp double photon ring at the limb
                float innerHorizon = smoothstep(0.30, 0.02, ndotv);
                float razorRing = exp(-pow((ndotv - 0.14) / 0.042, 2.0));
                float outerHalo = pow(1.0 - ndotv, _RimPower) * innerHorizon;

                // Subtle gravitational distortion shimmer & Doppler brightness bias
                float shimmer = 0.82 + 0.18 * sin(t * 7.5 + ang * 5.0 + i.normalOS.y * 8.0);
                float doppler = 0.8 + 0.35 * sin(ang + t * 1.4);

                float3 col = _OuterColor.rgb * outerHalo * 1.15
                           + _RimColor.rgb * razorRing * (1.25 * doppler);
                col *= shimmer;
                col = col / (1.0 + col * 0.22); // preserve saturated gold-violet contrast under URP Bloom

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
