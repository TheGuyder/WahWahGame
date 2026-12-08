Shader "Shadows/ShadowMapGroundComposite"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ShadowMapTex ("Shadow Map Texture", 2D) = "black" {}
        _ShadowColor ("Shadow Color", Color) = (0.04, 0.07, 0.12, 0.34)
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
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "ShadowGroundComposite"

            HLSLPROGRAM
            #pragma vertex VertComposite
            #pragma fragment FragComposite
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_ShadowMapTex);
            SAMPLER(sampler_ShadowMapTex);

            half4 _ShadowColor;
            int _CampfireCount;
            float4 _CampfirePositions[16];
            float4 _CampfireRadii[16];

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
                float3 positionWS : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings VertComposite(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionHCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            half4 FragComposite(Varyings input) : SV_Target
            {
                half mask = SAMPLE_TEXTURE2D(_ShadowMapTex, sampler_ShadowMapTex, input.uv).r;
                half alpha = mask * _ShadowColor.a * input.color.a;

                // Яркий локальный свет костров мягко растворяет солнечную/лунную тень рядом с огнём
                [unroll]
                for (int i = 0; i < 16; i++)
                {
                    if (i >= _CampfireCount)
                        break;

                    float dist = distance(input.positionWS.xy, _CampfirePositions[i].xy);
                    half lit = 1.0h - smoothstep(_CampfireRadii[i].x * 0.45f, _CampfireRadii[i].y, dist);
                    alpha *= (1.0h - lit * 0.88h);
                }

                return half4(_ShadowColor.rgb * input.color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
