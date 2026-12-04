Shader "FPS/PortalSurface"
{
    Properties
    {
        _PortalTex ("Portal View", 2D) = "black" {}
        [HDR] _RimColor ("Rim Color", Color) = (0.15, 1.35, 2.6, 1)
        [HDR] _CoreColor ("Unlinked Core Color", Color) = (0.06, 0.55, 1.35, 1)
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

                // Multi-frequency curling plasma flame border
                float rimWobble = 0.030 * sin(ang * 7.0 - t * 6.5)
                                + 0.018 * cos(ang * 13.0 + t * 9.5)
                                + 0.010 * sin(ang * 21.0 - t * 13.0);
                float rimStart = 0.78 + rimWobble;

                // Subtle heat-shimmer distortion near the rim for the live portal camera view
                float edgeWarp = smoothstep(0.55, rimStart, r) * 0.008;
                float2 warpOff = float2(sin(ang * 9.0 + t * 8.0), cos(ang * 11.0 - t * 7.0)) * edgeWarp;
                float2 screenUV = i.screenPos.xy / max(0.0001, i.screenPos.w) + warpOff;
                half3 portalView = SAMPLE_TEXTURE2D(_PortalTex, sampler_PortalTex, screenUV).rgb;

                // Rich dark-centered swirling vortex when portal is not yet linked
                float logR = log(max(r, 0.04));
                float swirl1 = 0.5 + 0.5 * sin(ang * 4.0 - logR * 8.5 - t * 4.8);
                float swirl2 = 0.5 + 0.5 * cos(ang * 7.0 + r * 12.0 - t * 3.6 + swirl1 * 1.5);
                float arms = smoothstep(0.28, 0.88, saturate(swirl1 * 0.55 + swirl2 * 0.45));
                float abyss = smoothstep(0.0, 0.42, r);
                half3 darkVoid = _CoreColor.rgb * 0.06;
                half3 unlinkedCol = lerp(darkVoid, _CoreColor.rgb * (0.65 + arms * 0.95) + _RimColor.rgb * (pow(r, 2.6) * 0.45), saturate(arms * 0.85 * abyss + pow(r, 2.2) * 0.65));

                half3 interior = lerp(unlinkedCol, portalView, saturate(_Linked));

                // Crisp dark inner bezel right inside the glowing plasma rim for sharp readability
                float bezelMask = exp(-pow((r - (rimStart - 0.035)) / 0.032, 2.0)) * saturate(_Linked);
                interior = lerp(interior, _CoreColor.rgb * 0.08, bezelMask * 0.55);

                float innerEdge = smoothstep(rimStart - 0.055, rimStart + 0.025, r);
                float hotRing = exp(-pow((r - (rimStart + 0.035)) / 0.042, 2.0));
                float outerFeather = smoothstep(1.0, 0.89, r);
                float plasmaTongues = 0.65 + 0.55 * sin(ang * 12.0 + t * 8.5 + r * 16.0) * cos(ang * 5.0 - t * 5.0);

                half3 rimCol = _RimColor.rgb * (0.9 + 0.55 * plasmaTongues) + (_RimColor.rgb * 0.65 + half3(0.75, 0.75, 0.75)) * hotRing;
                rimCol = rimCol / (1.0 + rimCol * 0.24); // preserve vivid blue/orange saturation under Bloom

                half3 finalCol = lerp(interior, rimCol, innerEdge);

                float alpha = saturate(outerFeather * _Open * lerp(0.95, 1.0, saturate(_Linked + innerEdge)));
                return half4(finalCol, alpha);
            }
            ENDHLSL
        }
    }
}
