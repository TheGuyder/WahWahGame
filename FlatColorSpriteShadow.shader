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

        // Every visible pixel, including anti-aliased edges, claims the stencil bit.
        // Overlapping shadows therefore blend only once instead of becoming darker.
        // The first shadow drawn owns the overlap area.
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

                // Ignore fully transparent texels, but let anti-aliased edge pixels
                // write to stencil so they cannot accumulate with another shadow.
                clip(spriteAlpha - 0.001);

                return fixed4(_ShadowColor.rgb, _ShadowColor.a * spriteAlpha);
            }
            ENDCG
        }
    }
}
