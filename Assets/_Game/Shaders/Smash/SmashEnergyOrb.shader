Shader "FPS/Smash/EnergyOrb"
{
    Properties
    {
        [HDR] _BaseColor ("Core Color", Color) = (0.2, 0.9, 1.0, 1.0)
        [HDR] _RimColor ("Rim Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _Speed ("Swirl Speed", Float) = 4.5
        _Intensity ("HDR Intensity", Float) = 2.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Back

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float3 posOS : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                float _Speed;
                float _Intensity;
            CBUFFER_END

            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise3(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = hash31(i);
                float n100 = hash31(i + float3(1, 0, 0));
                float n010 = hash31(i + float3(0, 1, 0));
                float n110 = hash31(i + float3(1, 1, 0));
                float n001 = hash31(i + float3(0, 0, 1));
                float n101 = hash31(i + float3(1, 0, 1));
                float n011 = hash31(i + float3(0, 1, 1));
                float n111 = hash31(i + float3(1, 1, 1));
                return lerp(
                    lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                    lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y),
                    f.z
                );
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionHCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);
                o.posOS = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = normalize(i.viewDirWS);
                float ndotv = saturate(dot(n, v));
                float fresnel = pow(1.0 - ndotv, 2.6);

                float t = _Time.y * _Speed;
                // Domain-warped 3D plasma nebula with crisp lightning veins!
                float3 q = i.posOS * 3.6 + float3(t * 0.6, -t * 0.8, t * 0.4);
                float w1 = noise3(q);
                float w2 = noise3(q * 2.1 + float3(w1 * 1.8, -t * 0.9, w1 * 1.3));
                float veins = pow(1.0 - abs(w2 * 2.0 - 1.0), 4.0);

                float innerCore = pow(ndotv, 2.4) * (0.55 + 0.65 * w1);
                half3 deepCol = max(half3(_BaseColor.b * 0.45 + _BaseColor.r * 0.55, _BaseColor.g * 0.4, _BaseColor.b * 0.8 + _BaseColor.r * 0.35), _BaseColor.rgb * 0.35);
                half3 rgb = lerp(deepCol, _BaseColor.rgb, saturate(w1 * 0.85 + fresnel * 0.6));
                rgb = lerp(rgb, _RimColor.rgb, saturate(fresnel * 0.72 + veins * 0.85 + innerCore * 0.55)) * _Intensity;

                float alpha = saturate((0.22 + fresnel * 0.95 + veins * 0.65 + innerCore * 0.55) * _BaseColor.a);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
