Shader "LootForLoop/TitleBackdrop"
{
    Properties
    {
        _MainTex ("Raid camera", 2D) = "black" {}
        _Blur ("Blur radius", Range(0, 5)) = 2.2
        _Brightness ("Shot fade", Range(0, 1)) = .88
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Blur, _Brightness;
            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }
            half4 frag(v2f i) : SV_Target
            {
                half3 color = 0;
                float total = 0;
                [unroll] for (int x = -2; x <= 2; x++)
                [unroll] for (int y = -2; y <= 2; y++)
                {
                    float weight = (3 - abs(x)) * (3 - abs(y));
                    color += tex2D(_MainTex, saturate(i.uv + float2(x,y) * _MainTex_TexelSize.xy * _Blur)).rgb * weight;
                    total += weight;
                }
                float vignette = 1 - .65 * smoothstep(.1, .7, length(i.uv - .5));
                return half4(color / total * vignette * _Brightness, 1);
            }
            ENDHLSL
        }
    }
}
