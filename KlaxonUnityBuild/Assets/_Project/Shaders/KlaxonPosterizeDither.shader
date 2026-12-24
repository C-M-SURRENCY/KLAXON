Shader "Klaxon/PosterizeDither"
{
    Properties
    {
        _EffectEnabled ("Effect Enabled", Float) = 1.0
        _PosterizeSteps ("Posterize Steps", Range(4, 24)) = 10.0
        _PosterizeStrength ("Posterize Strength", Range(0, 1)) = 0.56
        _BandSharpness ("Shadow Band Tightening", Range(0.02, 0.30)) = 0.11
        _DitherStrength ("4x4 Bayer Dither Strength", Range(0, 1)) = 0.44
        _RimCrispness ("Stepped Metallic/Edge Rim Crispness", Range(0, 0.25)) = 0.05
        _DarkAnchorStrength ("Deep Ink Anchor Strength", Range(0, 1)) = 0.18
        _DeepShadowAnchor ("Deep Shadow Anchor Color (#161514)", Color) = (0.0078, 0.0073, 0.0068, 1.0)
        _OutlineStrength ("Outline Strength", Range(0, 1)) = 0.90
        _OutlineDepthThreshold ("Outline Depth Threshold", Range(0.01, 0.5)) = 0.064
        _OutlineNormalThreshold ("Outline Normal Threshold", Range(0.05, 1.2)) = 0.304
        _OutlineFadeStart ("Outline Fade Start (m)", Float) = 4.0
        _OutlineFadeEnd ("Outline Fade End (m)", Float) = 19.0
        _InkColor ("Outline Ink Color (#181615 Charcoal)", Color) = (0.0088, 0.0078, 0.0072, 1.0)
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
                float _BandSharpness;
                float _DitherStrength;
                float _RimCrispness;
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

                // Phase 5: 4x4 ordered Bayer dithering strictly across mid-to-shadow ramp transitions
                // (never speckles bright lit faces or clean UI!).
                float transitionMask = smoothstep(0.012, 0.14, lumaMapped) * (1.0 - smoothstep(0.42, 0.74, lumaMapped));
                float bayer = GetBayerThreshold(input.positionCS.xy);
                float stepCount = max(3.0, _PosterizeSteps);
                float ditherOffset = (bayer * _DitherStrength * lerp(0.18, 1.0, transitionMask)) / stepCount;

                // Tightened cel-band terminator step (-0.05 transition width) keeping 3 crisp readable zones (lit, mid, shadow)
                float scaled = saturate(lumaMapped + ditherOffset) * stepCount;
                float bandIdx = floor(scaled);
                float bandFrac = frac(scaled);
                float halfW = clamp(_BandSharpness, 0.02, 0.25);
                float steppedFrac = smoothstep(0.5 - halfW, 0.5 + halfW, bandFrac);
                float quantizedMapped = saturate((bandIdx + steppedFrac) / stepCount);

                // Re-expand HDR luminance proportionally, preserving original hue cleanly.
                float safeDenom = max(1.0 - quantizedMapped, 0.025);
                float quantizedLum = quantizedMapped / safeDenom;
                // Keep super-bright HDR emissive peaks untouched so Bloom sparkles crisply on bulbs/sparks.
                float hdrPreserve = smoothstep(0.80, 0.95, lumaMapped);
                quantizedLum = lerp(quantizedLum, lum, hdrPreserve);

                float3 posterColor = lum > 1e-5 ? hdrColor * (quantizedLum / lum) : hdrColor;
                float3 resultColor = lerp(hdrColor, posterColor, saturate(_PosterizeStrength));

                // Phase 5 Hard Readability Guardrail: minimum shadow floor stays strictly >= #141312 (linear ~0.0072,0.0068,0.0064)
                // ZERO #000000 gamma-dark crush in any corridor corner!
                float3 minShadowFloor = max(_DeepShadowAnchor.rgb, float3(0.0072, 0.0068, 0.0064));
                float deepMask = 1.0 - smoothstep(0.0, 0.008, lum);
                resultColor = lerp(resultColor, minShadowFloor, deepMask * saturate(_DarkAnchorStrength));
                resultColor = max(resultColor, float3(0.0072, 0.0068, 0.0064));

                // Distance-faded 4-tap Roberts cross edge outlines (depth + camera normals) + tight stepped silhouette rim.
                float2 texel = _BlitTexture_TexelSize.xy;
                if (texel.x <= 0.0 || texel.y <= 0.0)
                {
                    texel = 1.0 / _ScreenParams.xy;
                }

                float centerDepth = SampleEyeDepth(uv);
                float distFade = 1.0 - smoothstep(_OutlineFadeStart, max(_OutlineFadeStart + 0.5, _OutlineFadeEnd), centerDepth);

                if (distFade > 0.001 && _OutlineStrength > 0.001)
                {
                    float2 uv0 = uv + texel * float2(-0.55, -0.55);
                    float2 uv1 = uv + texel * float2( 0.55,  0.55);
                    float2 uv2 = uv + texel * float2( 0.55, -0.55);
                    float2 uv3 = uv + texel * float2(-0.55,  0.55);

                    float d0 = SampleEyeDepth(uv0);
                    float d1 = SampleEyeDepth(uv1);
                    float d2 = SampleEyeDepth(uv2);
                    float d3 = SampleEyeDepth(uv3);
                    float depthGrad = sqrt((d0 - d1) * (d0 - d1) + (d2 - d3) * (d2 - d3)) / max(centerDepth, 0.35);
                    float depthEdge = smoothstep(_OutlineDepthThreshold, _OutlineDepthThreshold * 2.0, depthGrad);

                    float3 n0 = SampleSceneNormals(uv0);
                    float3 n1 = SampleSceneNormals(uv1);
                    float3 n2 = SampleSceneNormals(uv2);
                    float3 n3 = SampleSceneNormals(uv3);
                    float3 ndA = n0 - n1;
                    float3 ndB = n2 - n3;
                    float normalGrad = sqrt(dot(ndA, ndA) + dot(ndB, ndB));
                    float normalEdge = smoothstep(_OutlineNormalThreshold, _OutlineNormalThreshold * 1.8, normalGrad);

                    // Subtle stepped rim highlight (+0.05 crispness) along grazing lit metallic/concrete edges!
                    float3 nCenter = normalize(n0 + n1 + n2 + n3 + float3(0.0, 0.0, 1e-4));
                    float rimStep = smoothstep(0.68, 0.78, 1.0 - saturate(abs(nCenter.z))) * smoothstep(0.03, 0.25, lumaMapped);
                    resultColor += resultColor * (rimStep * _RimCrispness * distFade);

                    float edge = saturate(max(depthEdge, normalEdge)) * distFade * _OutlineStrength;
                    // Clean 2-texel border guard so outlines never draw dark screen-corner artifacts.
                    float2 borderDist = min(uv, 1.0 - uv) / max(texel * 2.0, 1e-5);
                    float borderFade = saturate(min(borderDist.x, borderDist.y));
                    // Warm dark charcoal outline (#181615 minimum — NEVER pure #000000!)
                    float3 safeInk = max(_InkColor.rgb, float3(0.0085, 0.0076, 0.0070));
                    resultColor = lerp(resultColor, safeInk, edge * borderFade);
                }

                return half4(max(resultColor, 0.0), sceneSample.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
