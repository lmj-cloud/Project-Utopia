Shader "Utopia/Title/Fluorescent Tube"
{
    Properties
    {
        [NoScaleOffset] _Mask("Tube Mask", 2D) = "black" {}
        [NoScaleOffset] _BaseDetail("Tube Surface Detail", 2D) = "black" {}
        _TubePower("Tube Power", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+10" }

        Pass
        {
            Name "FluorescentTube"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            Cull Back
            ZWrite Off
            ZTest LEqual
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Mask);
            SAMPLER(sampler_Mask);
            TEXTURE2D(_BaseDetail);
            SAMPLER(sampler_BaseDetail);

            CBUFFER_START(UnityPerMaterial)
                float _TubePower;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 발광 맵으로 형광관 영역을 제한하고 꺼진 유리에도 원본 질감을 남긴다.
                half3 maskSample = SAMPLE_TEXTURE2D(_Mask, sampler_Mask, input.uv).rgb;
                half tubeMask = smoothstep(0.08, 0.65, max(maskSample.r, max(maskSample.g, maskSample.b)));
                half baseDetail = SAMPLE_TEXTURE2D(_BaseDetail, sampler_BaseDetail, input.uv).r;
                half darkGlass = 0.016 * (0.63 + baseDetail * 0.5);

                float power = saturate(_TubePower);
                half luminance = lerp(darkGlass, 1.0, pow(power, 1.9));
                half3 tubeColor = luminance * half3(0.97, 0.995, 1.0);

                // 완전히 켜지면 덧그리기를 걷어내고 기존 램프의 발광이 보이게 한다.
                half opacity = tubeMask * (1.0 - smoothstep(0.90, 1.0, power));
                return half4(tubeColor, opacity);
            }
            ENDHLSL
        }
    }
}
