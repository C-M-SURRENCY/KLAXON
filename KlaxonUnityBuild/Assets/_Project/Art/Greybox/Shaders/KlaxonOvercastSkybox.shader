Shader "Klaxon/OvercastSovietSkybox"
{
    Properties
    {
        _ZenithColor ("Zenith Cloud Color", Color) = (0.14, 0.17, 0.18, 1)
        _CloudDarkColor ("Heavy Cloud Underside", Color) = (0.10, 0.12, 0.13, 1)
        _HorizonColor ("Horizon Slate Color", Color) = (0.31, 0.34, 0.32, 1)
        _TwilightBandColor ("Sickly Amber Horizon Band", Color) = (0.48, 0.43, 0.33, 1)
        _GroundColor ("Ground Haze Color", Color) = (0.12, 0.14, 0.13, 1)
        _SunColor ("Muted Low Sun Glow", Color) = (0.72, 0.65, 0.48, 1)
        _SunDirection ("Sun Direction", Vector) = (-0.25, 0.11, -0.96, 0)
        _CloudSpeed ("Cloud Drift Speed", Float) = 0.012
        _CloudScale ("Cloud Scale", Float) = 2.4
        _Exposure ("Exposure", Float) = 1.0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _ZenithColor;
                float4 _CloudDarkColor;
                float4 _HorizonColor;
                float4 _TwilightBandColor;
                float4 _GroundColor;
                float4 _SunColor;
                float4 _SunDirection;
                float _CloudSpeed;
                float _CloudScale;
                float _Exposure;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    v += a * vnoise(p);
                    p = p * 2.07 + float2(13.1, 7.7);
                    a *= 0.5;
                }
                return v;
            }

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.dirWS = input.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dirWS);
                float y = dir.y;

                // Base vertical overcast slate gradient (zero bright blue!).
                float upMask = saturate(y);
                float3 col = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(upMask, 0.55));

                // Faint sickly pale-amber Soviet twilight band right along the horizon.
                float horizonBand = exp(-abs(y - 0.03) * 14.0);
                col = lerp(col, _TwilightBandColor.rgb, horizonBand * 0.62);

                // Heavy drifting layered overcast clouds above horizon.
                if (y > 0.01)
                {
                    float2 cloudUv = dir.xz / (y + 0.16) * _CloudScale;
                    cloudUv += float2(_Time.y * _CloudSpeed, _Time.y * _CloudSpeed * 0.35);
                    float c1 = fbm(cloudUv);
                    float c2 = fbm(cloudUv * 1.9 - float2(_Time.y * _CloudSpeed * 0.6, 0.0));
                    float cloudDensity = saturate((c1 * 0.7 + c2 * 0.3 - 0.25) * 1.5);
                    float fadeHorizon = smoothstep(0.01, 0.22, y);
                    col = lerp(col, _CloudDarkColor.rgb, cloudDensity * fadeHorizon * 0.72);
                }

                // Muted low sun glow filtered through thick overcast stratus.
                float3 sunDir = normalize(_SunDirection.xyz);
                float sunDot = saturate(dot(dir, sunDir));
                float sunGlow = pow(sunDot, 16.0) * 0.35 + pow(sunDot, 96.0) * 0.30;
                col += _SunColor.rgb * sunGlow * smoothstep(-0.04, 0.14, y);

                // Below horizon blends cleanly into dark fog ground haze.
                if (y < 0.0)
                {
                    col = lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-y * 6.0));
                }

                return half4(col * _Exposure, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
