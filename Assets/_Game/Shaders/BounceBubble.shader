Shader "FPS/BounceBubble"
{
    Properties
    {
        [HDR] _RimColorA ("Primary Rim", Color) = (2.6, 1.65, 0.25, 1)
        [HDR] _RimColorB ("Secondary Rim", Color) = (1.1, 2.8, 0.35, 1)
        _BaseColor ("Tint", Color) = (0.25, 0.18, 0.04, 0.12)
        _Impact ("Impact Pulse", Range(0, 1)) = 0.0
        _Fade ("Fade", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+7" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "BounceBubble"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _RimColorA;
                float4 _RimColorB;
                float4 _BaseColor;
                float _Impact;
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

                float fresnel = pow(1.0 - ndotv, 2.1);
                float t = _Time.y;
                float irid = 0.5 + 0.5 * sin(i.positionWS.y * 3.0 - t * 4.5 + (1.0 - ndotv) * 4.0);
                float wave = pow(0.5 + 0.5 * sin(i.positionWS.y * 5.0 - t * 6.0), 6.0);
                float impactRipple = pow(0.5 + 0.5 * sin(i.positionWS.y * 10.0 - t * 20.0), 5.0) * _Impact;

                half3 rimCol = lerp(_RimColorA.rgb, _RimColorB.rgb, irid);
                half3 col = _BaseColor.rgb
                          + rimCol * (fresnel * (1.1 + _Impact * 0.9) + wave * 0.45 + impactRipple * 1.4);

                float alpha = saturate((_BaseColor.a + fresnel * 0.72 + wave * 0.16 + impactRipple * 0.35) * _Fade);
                return half4(col * _Fade, alpha);
            }
            ENDHLSL
        }
    }
}
