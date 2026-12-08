// Glowing additive particles (fire, embers).
Shader "LastTide/Additive"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} _Boost ("Brightness", Float) = 1 }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Boost;   // particle colours are clamped to 1: fire needs more than that to read as fire
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = v.uv; return o; }
            half4 frag(v2f i) : SV_Target { half4 c = tex2D(_MainTex, i.uv) * i.color; c.rgb *= _Boost; return c; }
            ENDCG
        }
    }
}
