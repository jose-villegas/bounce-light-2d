Shader "Bounce Light 2D/Mirror Ball"
{
    // A round sprite that reflects the scene around it, from SceneCapture's copy. Use it as it is, or as an example of
    // BL2D_BallReflection in a shader of your own.
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Radius     ("Radius (the sprite's units)", Float)   = 0.5
        _Reflection ("Reflection",  Range(0, 1))             = 0.9
        _Reach      ("Reach (radii)", Range(1, 6))           = 3
        _Wrap       ("Wrap",        Range(0, 1))             = 0.6
    }

    SubShader
    {
        // Batched sprites lose their own transform, and the ball's centre comes from it.
        Tags
        {
            "Queue"             = "Transparent"
            "RenderType"        = "Transparent"
            "IgnoreProjector"   = "True"
            "CanUseSpriteAtlas" = "True"
            "DisableBatching"   = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "../ShaderLibrary/LightField.cginc"

            sampler2D _MainTex;
            float _Radius;
            float _Reach;
            half  _Reflection;
            half  _Wrap;

            struct Attributes
            {
                float4 vertex : POSITION;
                float4 color  : COLOR;
                float2 uv     : TEXCOORD0;
            };

            struct Varyings
            {
                float4 vertex   : SV_POSITION;
                half4  color    : COLOR;
                float2 uv       : TEXCOORD0;
                float2 worldPos : TEXCOORD1;
                float3 ball     : TEXCOORD2; // xy = its centre in the world, z = its radius there
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.vertex   = UnityObjectToClipPos(IN.vertex);
                OUT.color    = IN.color;
                OUT.uv       = IN.uv;
                OUT.worldPos = mul(unity_ObjectToWorld, IN.vertex).xy;
                OUT.ball     = float3(unity_ObjectToWorld._m03_m13, _Radius * length(unity_ObjectToWorld._m00_m10));
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 color = tex2D(_MainTex, IN.uv) * IN.color;
                color.rgb *= BL2D_TintAt(IN.worldPos);

                // The scene in the copy is lit already, so its reflection isn't lit again.
                float4 reflected = BL2D_BallReflection(IN.worldPos, IN.ball.xy, IN.ball.z, _Reach, _Wrap);
                color.rgb = lerp(color.rgb, reflected.rgb, reflected.a * _Reflection);

                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}
