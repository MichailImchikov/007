Shader "FPS/Smash/HexShield"
{
    Properties
    {
        [HDR] _BaseColor ("Shield Color", Color) = (0.15, 0.85, 1.0, 0.45)
        _HexScale ("Hex Scale", Float) = 9.0
        _FresnelPower ("Fresnel Power", Float) = 2.6
        _PulseSpeed ("Pulse Speed", Float) = 3.5
        _Overdrive ("Parry Overdrive", Range(0, 1)) = 0.0
        _UseWorldPos ("Use World Space", Float) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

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
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float3 posOS : TEXCOORD2;
                float3 posWS : TEXCOORD3;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _HexScale;
                float _FresnelPower;
                float _PulseSpeed;
                float _Overdrive;
                float _UseWorldPos;
            CBUFFER_END

            float hexEdgeDist(float2 p)
            {
                p = abs(p);
                float c = dot(p, normalize(float2(1.0, 1.7320508)));
                return max(c, p.x);
            }

            float hexGrid(float2 uv)
            {
                float2 r = float2(1.0, 1.7320508);
                float2 h = r * 0.5;
                float2 a = fmod(uv + 100.0, r) - h;
                float2 b = fmod(uv + 100.0 - h, r) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                float d = 0.5 - hexEdgeDist(gv);
                return smoothstep(0.08, 0.015, d);
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionHCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewDirWS = GetWorldSpaceNormalizeViewDir(posWS);
                o.posOS = v.positionOS.xyz;
                o.posWS = posWS;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = normalize(i.viewDirWS);
                float ndotv = abs(dot(n, v));
                float fresnel = pow(saturate(1.0 - ndotv), _FresnelPower);

                // Object-space hex on fighter domes, true world-space hex on tall arena barrier walls!
                float2 objHex = float2(i.posOS.x + i.posOS.z * 0.65, i.posOS.y) * _HexScale;
                float2 wsHex = float2(i.posWS.z, i.posWS.y) * _HexScale;
                float2 hexUv = lerp(objHex, wsHex, step(0.5, _UseWorldPos));
                float hex = hexGrid(hexUv);

                // Vertical holographic scanline ripple
                float scanCoord = lerp(i.posOS.y * 14.0, i.posWS.y * 2.2, step(0.5, _UseWorldPos));
                float scan = 0.5 + 0.5 * sin(scanCoord - _Time.y * _PulseSpeed * 2.5);
                float scanBand = pow(scan, 4.0);

                float energy = saturate(fresnel * 1.15 + hex * (0.28 + 0.55 * fresnel + 0.35 * scanBand) + scanBand * 0.15);
                half3 tint = lerp(_BaseColor.rgb, half3(1.0, 0.94, 0.45), _Overdrive * 0.85);
                half3 rgb = lerp(tint, half3(1.0, 1.0, 1.0), saturate(fresnel * 0.65 + hex * 0.35)) * (1.8 + _Overdrive * 1.6);

                float alpha = saturate(energy * _BaseColor.a * (1.25 + _Overdrive * 0.75));
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
