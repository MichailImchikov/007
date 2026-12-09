Shader "FPS/Smash/ArenaSurface"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.12, 0.15, 0.22, 1.0)
        [HDR] _GridColor ("Grid Accent", Color) = (0.10, 0.85, 1.0, 1.0)
        _GridScale ("Grid Scale", Float) = 1.0
        _GridStrength ("Grid Strength", Range(0, 1)) = 0.28
        _PulseSpeed ("Pulse Speed", Float) = 1.2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _GridColor;
                float _GridScale;
                float _GridStrength;
                float _PulseSpeed;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionHCS = TransformWorldToHClip(o.posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                Light mainLight = GetMainLight();
                float ndotl = saturate(dot(n, mainLight.direction));
                half3 lit = _BaseColor.rgb * (0.48 + 0.65 * ndotl * mainLight.color);

                // Subtle sci-fi/architectural world-space grid on top surfaces
                float topMask = saturate(n.y * 1.4 - 0.2);
                float2 gp = abs(frac(i.posWS.xz * _GridScale - 0.5) - 0.5) / max(0.001, fwidth(i.posWS.xz * _GridScale));
                float lineDist = min(gp.x, gp.y);
                float grid = 1.0 - saturate(lineDist * 0.65);

                // Travelling subtle energy wave across the stage
                float wave = 0.65 + 0.35 * sin(i.posWS.x * 0.35 - _Time.y * _PulseSpeed);
                half3 em = _GridColor.rgb * (grid * _GridStrength * topMask * wave);

                // Crisp specular highlight on rim
                float3 viewDir = GetWorldSpaceNormalizeViewDir(i.posWS);
                float3 halfVec = normalize(mainLight.direction + viewDir);
                float spec = pow(saturate(dot(n, halfVec)), 32.0) * 0.22;

                return half4(lit + em + spec * mainLight.color, 1.0);
            }
            ENDHLSL
        }
    }
}
