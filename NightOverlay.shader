Shader "WahWah/2D Night Overlay With Campfire Cutouts"
{
    Properties
    {
        _Color ("Night Tint", Color) = (0.025, 0.045, 0.13, 0.52)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "PreviewType" = "Plane"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                int _CampfireCount;
                float4 _CampfirePositions[16];
                float4 _CampfireRadii[16];
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionHCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half alpha = _Color.a * input.color.a;
                [unroll]
                for (int i = 0; i < 16; i++)
                {
                    if (i >= _CampfireCount)
                        break;

                    float distanceToFire = distance(input.positionWS.xy, _CampfirePositions[i].xy);
                    half revealed = 1.0h - smoothstep(
                        _CampfireRadii[i].x,
                        _CampfireRadii[i].y,
                        distanceToFire
                    );
                    alpha *= 1.0h - revealed;
                }

                return half4(_Color.rgb * input.color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}