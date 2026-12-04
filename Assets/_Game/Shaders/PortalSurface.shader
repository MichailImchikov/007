Shader "FPS/PortalSurface"
{
    Properties
    {
        _PortalTex ("Portal View", 2D) = "black" {}
        [HDR] _RimColor ("Rim Color", Color) = (0.15, 1.5, 3.8, 1)
        [HDR] _CoreColor ("Unlinked Core Color", Color) = (0.05, 0.55, 1.4, 1)
        _Linked ("Is Linked", Range(0, 1)) = 0.0
        _Open ("Open Amount", Range(0, 1)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+14" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "PortalSurface"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_PortalTex);
            SAMPLER(sampler_PortalTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _RimColor;
                float4 _CoreColor;
                float _Linked;
                float _Open;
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
                float4 screenPos  : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                if (r > 1.0) discard;

                float ang = atan2(p.y, p.x);
                float t = _Time.y;
                float rimWobble = 0.035 * sin(ang * 7.0 - t * 6.5) + 0.02 * cos(ang * 13.0 + t * 9.0);
                float rimStart = 0.77 + rimWobble;

                float2 screenUV = i.screenPos.xy / max(0.0001, i.screenPos.w);
                half3 portalView = SAMPLE_TEXTURE2D(_PortalTex, sampler_PortalTex, screenUV).rgb;

                float swirl = 0.5 + 0.5 * sin(ang * 4.0 - log(max(r, 0.05)) * 7.5 - t * 4.5);
                float swirl2 = 0.5 + 0.5 * cos(ang * 6.0 + r * 10.0 - t * 3.2);
                float vortexMask = saturate(0.35 + swirl * 0.5 + swirl2 * 0.35) * (1.0 - r * 0.45);
                half3 unlinkedCol = _CoreColor.rgb * vortexMask + _RimColor.rgb * (pow(r, 2.2) * 0.45);

                half3 interior = lerp(unlinkedCol, portalView, saturate(_Linked));

                float innerEdge = smoothstep(rimStart - 0.08, rimStart + 0.03, r);
                float hotRing = exp(-pow((r - (rimStart + 0.04)) / 0.055, 2.0));
                float outerFeather = smoothstep(1.0, 0.90, r);
                float plasmaWisps = 0.75 + 0.45 * sin(ang * 11.0 + t * 8.0 + r * 14.0);

                half3 rimCol = _RimColor.rgb * (0.85 + 0.65 * plasmaWisps) + half3(1.6, 1.6, 1.6) * hotRing;
                half3 finalCol = lerp(interior, rimCol, innerEdge);

                float alpha = saturate(outerFeather * _Open * lerp(0.92, 1.0, saturate(_Linked + innerEdge)));
                return half4(finalCol, alpha);
            }
            ENDHLSL
        }
    }
}
