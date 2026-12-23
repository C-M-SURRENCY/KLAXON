Shader "Klaxon/PosterizeDither"
{
    Properties
    {
        _EffectEnabled ("Effect Enabled", Float) = 1.0
        _PosterizeSteps ("Posterize Steps", Range(4, 24)) = 12.0
        _PosterizeStrength ("Posterize Strength", Range(0, 1)) = 0.70
        _DitherStrength ("4x4 Bayer Dither Strength", Range(0, 1)) = 0.40
        _DarkAnchorStrength ("Deep Ink Anchor Strength", Range(0, 1)) = 0.85
        _DeepShadowAnchor ("Deep Shadow Anchor Color", Color) = (0.0030, 0.0037, 0.0045, 1.0)
        _OutlineStrength ("Outline Strength", Range(0, 1)) = 0.82
        _OutlineDepthThreshold ("Outline Depth Threshold", Range(0.01, 0.5)) = 0.08
        _OutlineNormalThreshold ("Outline Normal Threshold", Range(0.05, 1.2)) = 0.38
        _OutlineFadeStart ("Outline Fade Start (m)", Float) = 4.0
        _OutlineFadeEnd ("Outline Fade End (m)", Float) = 18.0
        _InkColor ("Outline Ink Color", Color) = (0.0035, 0.0042, 0.0052, 1.0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        LOD 100
        ZWrite Off
        Cull Off
        ZTest Always

        Pass
        {
            Name "KlaxonCelDitherOutlinePass"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _EffectEnabled;
                float _PosterizeSteps;
                float _PosterizeStrength;
                float _DitherStrength;
                float _DarkAnchorStrength;
                float4 _DeepShadowAnchor;
                float _OutlineStrength;
                float _OutlineDepthThreshold;
                float _OutlineNormalThreshold;
                float _OutlineFadeStart;
                float _OutlineFadeEnd;
                float4 _InkColor;
            CBUFFER_END

            // 4x4 ordered Bayer threshold matrix normalized to [-0.5, +0.5]
            static const float Bayer4x4[16] =
            {
                 0.0 / 16.0 - 0.5,  8.0 / 16.0 - 0.5,  2.0 / 16.0 - 0.5, 10.0 / 16.0 - 0.5,
                12.0 / 16.0 - 0.5,  4.0 / 16.0 - 0.5, 14.0 / 16.0 - 0.5,  6.0 / 16.0 - 0.5,
                 3.0 / 16.0 - 0.5, 11.0 / 16.0 - 0.5,  1.0 / 16.0 - 0.5,  9.0 / 16.0 - 0.5,
                15.0 / 16.0 - 0.5,  7.0 / 16.0 - 0.5, 13.0 / 16.0 - 0.5,  5.0 / 16.0 - 0.5
            };

            float GetBayerThreshold(float2 pixelPos)
            {
                int x = ((int)floor(pixelPos.x)) & 3;
                int y = ((int)floor(pixelPos.y)) & 3;
                return Bayer4x4[y * 4 + x];
            }

            float LuminanceRec709(float3 c)
            {
                return dot(max(c, 0.0), float3(0.2126, 0.7152, 0.0722));
            }

            float SampleEyeDepth(float2 uv)
            {
                float raw = SampleSceneDepth(uv);
                return LinearEyeDepth(raw, _ZBufferParams);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float4 sceneSample = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                if (_EffectEnabled < 0.5)
                {
                    return sceneSample;
                }

                float3 hdrColor = max(sceneSample.rgb, 0.0);
                float lum = LuminanceRec709(hdrColor);

                // Compress HDR luminance cleanly to [0, 1) so emissive bulbs (>1.0) keep their HDR Bloom energy!
                float lumaMapped = lum / (1.0 + lum);

                // 4x4 ordered Bayer dithering strictly BEFORE quantization:
                // stronger in deep shadow transitions, lighter on bright bulb highlights.
                float shadowWeight = lerp(1.0, 0.22, saturate(lumaMapped * 1.45));
                float bayer = GetBayerThreshold(input.positionCS.xy);
                float stepCount = max(2.0, _PosterizeSteps);
                float ditherOffset = (bayer * _DitherStrength * shadowWeight) / stepCount;

                float dithered = saturate(lumaMapped + ditherOffset);
                float quantizedMapped = floor(dithered * stepCount + 0.5) / stepCount;

                // Re-expand HDR luminance proportionally, preserving original hue cleanly.
                float safeDenom = max(1.0 - quantizedMapped, 0.025);
                float quantizedLum = quantizedMapped / safeDenom;
                // Keep super-bright HDR emissive peaks untouched so Bloom sparkles crisply on bulbs/sparks.
                float hdrPreserve = smoothstep(0.82, 0.96, lumaMapped);
                quantizedLum = lerp(quantizedLum, lum, hdrPreserve);

                float3 posterColor = lum > 1e-5 ? hdrColor * (quantizedLum / lum) : hdrColor;
                float3 resultColor = lerp(hdrColor, posterColor, saturate(_PosterizeStrength));

                // Deep Ink-Black Anchor: bias ONLY near-zero shadow pockets toward cold ink-charcoal
                // so faint ambient silhouettes (0.018–0.026) stay legible and eerie instead of flat RGB(0,0,0)!
                float deepMask = 1.0 - smoothstep(0.0, 0.008, lum);
                resultColor = lerp(resultColor, _DeepShadowAnchor.rgb, deepMask * saturate(_DarkAnchorStrength));

                // Distance-faded 4-tap Roberts cross edge outlines (depth + camera normals).
                float2 texel = _BlitTexture_TexelSize.xy;
                if (texel.x <= 0.0 || texel.y <= 0.0)
                {
                    texel = 1.0 / _ScreenParams.xy;
                }

                float centerDepth = SampleEyeDepth(uv);
                float distFade = 1.0 - smoothstep(_OutlineFadeStart, max(_OutlineFadeStart + 0.5, _OutlineFadeEnd), centerDepth);

                if (distFade > 0.001 && _OutlineStrength > 0.001)
                {
                    float2 uv0 = uv + texel * float2(-0.5, -0.5);
                    float2 uv1 = uv + texel * float2( 0.5,  0.5);
                    float2 uv2 = uv + texel * float2( 0.5, -0.5);
                    float2 uv3 = uv + texel * float2(-0.5,  0.5);

                    float d0 = SampleEyeDepth(uv0);
                    float d1 = SampleEyeDepth(uv1);
                    float d2 = SampleEyeDepth(uv2);
                    float d3 = SampleEyeDepth(uv3);
                    float depthGrad = sqrt((d0 - d1) * (d0 - d1) + (d2 - d3) * (d2 - d3)) / max(centerDepth, 0.35);
                    float depthEdge = smoothstep(_OutlineDepthThreshold, _OutlineDepthThreshold * 2.2, depthGrad);

                    float3 n0 = SampleSceneNormals(uv0);
                    float3 n1 = SampleSceneNormals(uv1);
                    float3 n2 = SampleSceneNormals(uv2);
                    float3 n3 = SampleSceneNormals(uv3);
                    float3 ndA = n0 - n1;
                    float3 ndB = n2 - n3;
                    float normalGrad = sqrt(dot(ndA, ndA) + dot(ndB, ndB));
                    float normalEdge = smoothstep(_OutlineNormalThreshold, _OutlineNormalThreshold * 1.9, normalGrad);

                    float edge = saturate(max(depthEdge, normalEdge)) * distFade * _OutlineStrength;
                    resultColor = lerp(resultColor, _InkColor.rgb, edge);
                }

                return half4(max(resultColor, 0.0), sceneSample.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
