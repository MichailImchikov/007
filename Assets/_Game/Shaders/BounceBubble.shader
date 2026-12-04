Shader "FPS/BounceBubble"
{
    Properties
    {
        [HDR] _RimColorA ("Primary Rim", Color) = (2.15, 1.35, 0.22, 1)
        [HDR] _RimColorB ("Secondary Rim", Color) = (0.85, 2.25, 0.28, 1)
        _BaseColor ("Tint", Color) = (0.18, 0.13, 0.03, 0.15)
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
                float3 posOS      : TEXCOORD2;
                float3 normalOS   : TEXCOORD3;
            };

            float HexDist(float2 p)
            {
                p = abs(p);
                float c = dot(p, normalize(float2(1.0, 1.7320508)));
                return max(c, p.x);
            }

            float HexBorder(float2 uv, float width)
            {
                float2 r = float2(1.0, 1.7320508);
                float2 h = r * 0.5;
                float2 a = uv - r * floor(uv / r) - h;
                float2 b = (uv - h) - r * floor((uv - h) / r) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                return smoothstep(width, 0.015, 0.5 - HexDist(gv));
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float t = _Time.y;
                // Elastic jelly wobble: gentle idle breathing + energetic ripple on bounce impact
                float idleWobble = sin(v.positionOS.y * 8.0 - t * 4.2) * cos(v.positionOS.x * 6.0 + t * 3.1) * 0.014;
                float hitWobble  = sin(v.positionOS.y * 16.0 - t * 22.0) * _Impact * 0.055;
                float3 displacedOS = v.positionOS.xyz + v.normalOS * (idleWobble + hitWobble);

                o.posOS = displacedOS;
                o.normalOS = v.normalOS;
                o.positionWS = TransformObjectToWorld(displacedOS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                float ndotv = abs(dot(N, V));

                float fresnel = pow(1.0 - ndotv, 2.2);
                float t = _Time.y;
                float3 pOS = normalize(i.posOS);
                float3 w = pow(abs(normalize(i.normalOS)), 4.0);
                w /= max(0.0001, w.x + w.y + w.z);

                // Triplanar elastic honeycomb lattice that flashes on impact
                float hex = HexBorder(pOS.zy * 5.2, 0.075) * w.x
                          + HexBorder(pOS.xz * 5.2, 0.075) * w.y
                          + HexBorder(pOS.xy * 5.2, 0.075) * w.z;

                float irid = 0.5 + 0.5 * sin(i.positionWS.y * 2.8 - t * 4.5 + (1.0 - ndotv) * 5.2);
                float risingBand = pow(0.5 + 0.5 * sin(i.positionWS.y * 4.2 - t * 6.5), 7.0);
                float impactRipple = pow(0.5 + 0.5 * sin(i.positionWS.y * 11.0 - t * 22.0), 5.0) * _Impact;

                // Subtle top-down glossy bubble highlight
                float3 L = normalize(float3(0.35, 0.85, 0.4));
                float spec = pow(saturate(dot(reflect(-L, N), V)), 24.0) * 0.65;

                half3 rimCol = lerp(_RimColorA.rgb, _RimColorB.rgb, irid);
                float hexEnergy = hex * (0.28 + fresnel * 0.75 + _Impact * 1.15 + risingBand * 0.5);
                half3 col = _BaseColor.rgb
                          + rimCol * (fresnel * (1.15 + _Impact * 0.85) + risingBand * 0.42 + impactRipple * 1.1 + hexEnergy)
                          + half3(1.0, 0.98, 0.85) * spec;

                col = col / (1.0 + col * 0.22);

                float alpha = saturate((_BaseColor.a + fresnel * 0.72 + hex * (0.22 + _Impact * 0.35) + risingBand * 0.16 + impactRipple * 0.32 + spec * 0.35) * _Fade);
                return half4(col * _Fade, alpha);
            }
            ENDHLSL
        }
    }
}
