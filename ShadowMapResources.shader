Shader "Shadows/ShadowMapResources"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Cull Off
        ZWrite Off
        ZTest Always

        // Pass 0: Рендер силуэта объекта в offscreen маску (R8/ARGB32).
        // BlendOp Max гарантирует, что перекрывающиеся тени никогда не складываются,
        // а сливаются в единую плоскую монотонную маску (max(a1, a2)) с сохранением сглаженных краёв!
        Pass
        {
            Name "ShadowCasterSilhouette"
            Blend One One
            BlendOp Max

            HLSLPROGRAM
            #pragma vertex VertCaster
            #pragma fragment FragCaster

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings VertCaster(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 FragCaster(Varyings input) : SV_Target
            {
                half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).a * input.color.a;
                // Слегка уплотняем внутреннюю часть спрайта, сохраняя антиалиасинг на границе
                half mask = saturate((a - 0.02h) / 0.35h);
                return half4(mask, mask, mask, mask);
            }
            ENDHLSL
        }

        // Pass 1: Сепарабельное гауссово размытие (9-tap через 5 билинейных выборок).
        Pass
        {
            Name "ShadowGaussianBlur"
            Blend Off

            HLSLPROGRAM
            #pragma vertex VertBlur
            #pragma fragment FragBlur

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            float4 _MainTex_TexelSize;
            float4 _ShadowBlurDirection; // xy = направление и радиус в пикселях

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

            Varyings VertBlur(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 FragBlur(Varyings input) : SV_Target
            {
                float2 stepUV = _ShadowBlurDirection.xy * _MainTex_TexelSize.xy;

                // Оптимизированные веса 9-tap Gaussian с билинейной фильтрацией
                half sum = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).r * 0.22702703h;
                sum += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + stepUV * 1.38461538f).r * 0.31621622h;
                sum += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv - stepUV * 1.38461538f).r * 0.31621622h;
                sum += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + stepUV * 3.23076923f).r * 0.07027027h;
                sum += SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv - stepUV * 3.23076923f).r * 0.07027027h;

                return half4(sum, sum, sum, sum);
            }
            ENDHLSL
        }
    }
}
