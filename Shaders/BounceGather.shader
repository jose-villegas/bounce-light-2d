Shader "Hidden/BounceLight2D/BounceGather"
{
    // The bounce light's buffer with no hooks: see BounceGather.cginc.
    Properties
    {
        _MainTex ("Scene copy", 2D) = "black" {}
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment BounceGatherFrag
            #pragma target 3.0
            #pragma multi_compile_local _ BL2D_LOW_QUALITY
            #include "../ShaderLibrary/BounceGather.cginc"
            ENDCG
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment BounceSoftenFrag
            #pragma target 3.0
            #include "../ShaderLibrary/BounceGather.cginc"
            ENDCG
        }
    }
}
