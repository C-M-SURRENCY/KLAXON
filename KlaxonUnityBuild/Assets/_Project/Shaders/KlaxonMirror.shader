Shader "Klaxon/MirrorGlass"
{
    Properties
    {
        _MainTex ("Mirror RenderTexture", 2D) = "black" {}
        _Tint ("Cold-War Glass Tint", Color) = (0.78, 0.85, 0.81, 1)
        _Vignette ("Edge Grime Vignette", Range(0, 1)) = 0.36
        _FlipX ("Horizontal Mirror Flip", Float) = 1.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        LOD 100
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
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Vignette;
                float _FlipX;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                if (_FlipX > 0.5) uv.x = 1.0 - uv.x;

                half3 col = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                // Subtle Cold-War desaturated green-grey mirror glass tint + faint grime streaks
                half luma = dot(col, half3(0.2126, 0.7152, 0.0722));
                col = lerp(luma.xxx, col, 0.82) * _Tint.rgb;

                float2 centered = IN.uv * 2.0 - 1.0;
                float edge = saturate(dot(centered * float2(0.85, 0.78), centered * float2(0.85, 0.78)));
                float streak = frac(sin(dot(floor(IN.uv * float2(180.0, 24.0)), float2(12.9898, 78.233))) * 43758.5453) * 0.035;
                col *= lerp(1.0, 1.0 - _Vignette, edge);
                col += streak * edge * half3(0.06, 0.07, 0.065);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
