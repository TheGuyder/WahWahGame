Shader "Shadows/Flat Color Sprite Mask"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _ShadowColor ("Shadow Color", Color) = (0.03, 0.08, 0.18, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "RenderType"="Transparent"
            "IgnoreProjector"="True"
            "PreviewType"="Plane"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        // Каждый видимый пиксель тени занимает stencil-бит.
        // Пересекающиеся тени не смешиваются повторно.
        Pass
        {
            Stencil
            {
                Ref 128
                ReadMask 128
                WriteMask 128
                Comp NotEqual
                Pass Replace
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _ShadowColor;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                return output;
            }

            fixed4 frag(v2f input) : SV_Target
            {
                fixed spriteAlpha = tex2D(_MainTex, input.uv).a;

                // Отбрасываем только полностью прозрачные пиксели.
                // Полупрозрачные края тоже записываются в stencil.
                clip(spriteAlpha - 0.001);

                return fixed4(_ShadowColor.rgb, _ShadowColor.a * spriteAlpha);
            }
            ENDCG
        }
    }
}
