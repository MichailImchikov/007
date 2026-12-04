Shader "FPS/VisionFog"
{
    Properties
    {
        _FogColor   ("Shadow Fog Color", Color) = (0.012, 0.028, 0.065, 0.54)
        _EdgeTint   ("Boundary Tint", Color) = (0.06, 0.22, 0.36, 1)
        _Fade       ("Fade", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+2" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "VisionFog"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _FogColor;
                float4 _EdgeTint;
                float _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR; // a = local fog opacity feather (0 at inner edge -> 1 deep in fog)
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 color      : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Subtle tactical blueprint diagonal hatch inside the fog of war
                float hatch = 0.5 + 0.5 * sin((i.positionWS.x + i.positionWS.z) * 3.8 + _Time.y * 0.6);
                float grid = smoothstep(0.86, 0.98, hatch) * 0.06;

                float edgeGlow = smoothstep(0.35, 0.0, i.color.a) * smoothstep(0.0, 0.14, i.color.a);
                half3 col = _FogColor.rgb + _EdgeTint.rgb * (grid + edgeGlow * 0.35);
                float alpha = saturate(_FogColor.a * i.color.a * _Fade);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
