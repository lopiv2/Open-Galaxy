Shader "Custom/SequoiaLeafWind"
{
    Properties
    {
        _BaseMap ("Albedo (RGB) Alpha (A) Cutout", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _OpacityMap ("Opacity (R) Cutout", 2D) = "white" {}
        _UseOpacityMap ("Use Opacity Map (0=base alpha, 1=mask)", Float) = 0
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1.0
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _Smoothness ("Smoothness", Range(0,1)) = 0.2
        _DryColor ("Dry Tint", Color) = (1.12, 0.96, 0.58, 1)
        _VariationAmount ("Color Variation", Range(0,1)) = 0
        _WindDirection ("Wind Direction (XZ)", Vector) = (1,0,0,0)
        _WindStrength ("Wind Strength (m)", Float) = 0.06
        _WindSpeed ("Wind Speed (rad/s)", Float) = 2.2
        _WindFrequency ("Wind Spatial Frequency", Float) = 0.15
        _WindHeight ("Model Height (m)", Float) = 40.0
        _InstanceJitter ("Instance Phase Jitter (0=unison)", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" "RenderType"="Opaque" }
        LOD 100
        Cull Off
        ZWrite On

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 tangentWS : TEXCOORD2;
                float3 bitangentWS : TEXCOORD3;
                float3 worldPos : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_OpacityMap); SAMPLER(sampler_OpacityMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            float4 _BaseColor;
            float _UseOpacityMap;
            float _BumpScale;
            float _Cutoff;
            float _Smoothness;
            float4 _DryColor;
            float _VariationAmount;
            float4 _WindDirection;
            float _WindStrength;
            float _WindSpeed;
            float _WindFrequency;
            float _WindHeight;
            float _InstanceJitter;

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);

                float3 worldPos = mul(UNITY_MATRIX_M, float4(input.positionOS.xyz, 1)).xyz;
                float height01 = saturate(input.positionOS.y / max(0.001, _WindHeight));
                float bend = height01 * height01;
                float2 windDir = _WindDirection.xz;
                windDir /= max(0.0001, length(windDir));
                float instanceOffset = 0.0;
                #ifdef UNITY_INSTANCING_ENABLED
                    instanceOffset = (float)(unity_InstanceID % 97) * 0.7 * _InstanceJitter;
                #endif
                float phase = _Time.y * _WindSpeed
                    + dot(worldPos.xz, windDir) * _WindFrequency
                    + instanceOffset;
                float sway = sin(phase) * _WindStrength;
                float flutter = sin(phase * 2.7 + 1.3) * _WindStrength * 0.35;
                worldPos.xz += windDir * (sway + flutter) * bend;
                worldPos.y += cos(phase * 1.9) * _WindStrength * 0.2 * bend;

                o.positionCS = mul(UNITY_MATRIX_VP, float4(worldPos, 1));
                o.uv = input.uv;
                o.worldPos = worldPos;
                float3x3 m = (float3x3)UNITY_MATRIX_M;
                o.normalWS = normalize(mul(m, input.normalOS));
                o.tangentWS = normalize(mul(m, input.tangentOS.xyz));
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * input.tangentOS.w;
                return o;
            }

            half4 frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                float mask = SAMPLE_TEXTURE2D(_OpacityMap, sampler_OpacityMap, input.uv).r;
                float opacity = lerp(tex.a, mask, saturate(_UseOpacityMap));
                clip(opacity * _BaseColor.a - _Cutoff);
                float3 albedo = tex.rgb * _BaseColor.rgb;

                // Terrain-grass style per-instance tint: world-pos hash mixes
                // healthy green toward dry straw. 0 = off (trees unaffected).
                float varH = frac(sin(dot(floor(input.worldPos.xz * 3.0),
                    float2(12.9898, 78.233))) * 43758.5453);
                albedo = lerp(albedo, albedo * _DryColor.rgb,
                    varH * saturate(_VariationAmount));
                albedo *= 1.0 + (varH - 0.5) * 0.25 * saturate(_VariationAmount);

                float3 nT = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv));
                nT.xy *= _BumpScale;
                float3x3 TBN = float3x3(normalize(input.tangentWS), normalize(input.bitangentWS), normalize(input.normalWS));
                float3 normalWS = normalize(mul(nT, TBN));
                if (!IS_FRONT_VFACE(face, true, false))
                    normalWS = -normalWS;

                Light mainLight = GetMainLight();
                float ndl = dot(normalWS, mainLight.direction);
                float wrapped = saturate((ndl + 0.5) / 1.5);
                float3 diffuse = albedo * mainLight.color * wrapped;
                float3 viewDir = normalize(_WorldSpaceCameraPos - input.worldPos);
                float3 halfVec = normalize(mainLight.direction + viewDir);
                float spec = pow(saturate(dot(normalWS, halfVec)), exp2(1.0 + _Smoothness * 10.0)) * (1.0 - _Smoothness * 0.7) * 0.25;
                half3 ambientSH = SampleSH(normalWS);
                float lum = length(mainLight.color) * 0.57735;
                float nightDim = saturate(lum * 1.2 + 0.05);
                float3 ambient = albedo * ambientSH * nightDim;
                return half4(diffuse + ambient + spec * mainLight.color, 1);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
