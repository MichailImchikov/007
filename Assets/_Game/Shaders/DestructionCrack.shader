Shader "FPS/DestructionCrack"
{
    Properties
    {
        _CrackTex ("Crack Map", 2D) = "black" {}
        _Tint ("Edge Tint", Color) = (0.72, 0.70, 0.66, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+5" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "DestructionCrack"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -2, -2

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CrackTex);
            SAMPLER(sampler_CrackTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _CrackTex_ST;
                half4 _Tint;
            CBUFFER_END

            float4 _ObjScale;
            int _HitCount;
            float4 _Hits[8];
            float4 _HitParams[8];

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posMetric  : TEXCOORD0;
                float3 normMetric : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                float3 sc = max(_ObjScale.xyz, float3(0.001, 0.001, 0.001));
                o.posMetric = v.positionOS.xyz * sc;
                float3 n = v.normalOS;
                float nLen2 = dot(n, n);
                if (nLen2 < 1e-6) n = float3(0.0, 1.0, 0.0);
                o.normMetric = normalize(n / sc);
                return o;
            }

            half4 SampleCrackPlane(float2 planarCoord, float angle)
            {
                float s = sin(angle);
                float c = cos(angle);
                float2 rot = float2(planarCoord.x * c - planarCoord.y * s, planarCoord.x * s + planarCoord.y * c) + 0.5;
                if (rot.x <= 0.0 || rot.x >= 1.0 || rot.y <= 0.0 || rot.y >= 1.0)
                    return half4(0.0, 0.0, 1.0, 0.0);
                return SAMPLE_TEXTURE2D(_CrackTex, sampler_CrackTex, rot);
            }

            half4 frag(Varyings i) : SV_Target
            {
                if (_HitCount <= 0) discard;

                float3 nw = pow(abs(i.normMetric), 4.0);
                float nwSum = max(nw.x + nw.y + nw.z, 1e-4);
                nw /= nwSum;

                half3 fissureCol = half3(0.04, 0.035, 0.03);
                half3 chipCol = _Tint.rgb;

                half3 totalCol = half3(0.0, 0.0, 0.0);
                float totalWeight = 0.0;
                float maxMask = 0.0;

                [unroll]
                for (int k = 0; k < 8; k++)
                {
                    if (k >= _HitCount) break;

                    float3 d = i.posMetric - _Hits[k].xyz;
                    float invR = _Hits[k].w;
                    float r = length(d) * invR;
                    if (r >= 1.0) continue;

                    float3 p = d * (invR * 0.5);
                    float ang = _HitParams[k].y;

                    half4 crack;
                    if (nw.x >= 0.85)
                        crack = SampleCrackPlane(p.zy, ang);
                    else if (nw.y >= 0.85)
                        crack = SampleCrackPlane(p.xz, ang);
                    else if (nw.z >= 0.85)
                        crack = SampleCrackPlane(p.xy, ang);
                    else
                    {
                        half4 cx = nw.x > 0.02 ? SampleCrackPlane(p.zy, ang) : half4(0.0, 0.0, 1.0, 0.0);
                        half4 cy = nw.y > 0.02 ? SampleCrackPlane(p.xz, ang) : half4(0.0, 0.0, 1.0, 0.0);
                        half4 cz = nw.z > 0.02 ? SampleCrackPlane(p.xy, ang) : half4(0.0, 0.0, 1.0, 0.0);
                        crack = cx * nw.x + cy * nw.y + cz * nw.z;
                    }

                    float prog = saturate(_HitParams[k].x);
                    float reveal = smoothstep(crack.b - 0.14, crack.b + 0.03, prog * 1.12);
                    float radialMask = smoothstep(1.0, 0.68, r);

                    float core = crack.r * reveal;
                    float chip = crack.g * reveal * 0.85;
                    float impactBruise = exp(-r * r * 16.0) * smoothstep(0.02, 0.5, prog) * 0.45;

                    float heat = _HitParams[k].z;
                    half3 ember = half3(3.2, 0.85, 0.15) * (heat * crack.r * reveal);
                    half3 hitCol = lerp(chipCol, fissureCol, saturate(core * 1.35 + impactBruise)) + ember;

                    float hitMask = saturate(max(core * 0.96, chip * 0.65) + impactBruise) * radialMask * crack.a;
                    if (hitMask > 0.005)
                    {
                        totalCol += hitCol * hitMask;
                        totalWeight += hitMask;
                        maxMask = max(maxMask, hitMask);
                    }
                }

                float globalAlpha = _ObjScale.w > 0.001 ? saturate(_ObjScale.w) : 1.0;
                float finalAlpha = maxMask * globalAlpha;
                if (finalAlpha < 0.01 || totalWeight < 1e-4) discard;

                return half4(totalCol / totalWeight, finalAlpha);
            }
            ENDHLSL
        }
    }
}
