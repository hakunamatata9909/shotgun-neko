Shader "Hidden/Shotgun Neko/Market Sparks"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct Vertex { float3 positionOS : POSITION; half4 tint : COLOR; };
            struct Screen { float4 position : SV_POSITION; half4 tint : COLOR; };
            Screen Vert(Vertex v)
            {
                Screen o;
                o.position = TransformObjectToHClip(v.positionOS);
                o.tint = v.tint;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint.rgb = SRGBToLinear(o.tint.rgb);
                #endif
                return o;
            }
            half4 Frag(Screen i) : SV_Target { return i.tint; }
            ENDHLSL
        }
    }
}
