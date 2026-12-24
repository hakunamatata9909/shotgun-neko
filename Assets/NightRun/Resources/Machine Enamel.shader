Shader "Hidden/Shotgun Neko/Machine Enamel"
{
    Properties
    {
        _BaseColor ("Flash", Color) = (1,1,1,1)
        _Status ("Charge, opening, overload, asleep", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _Status;
            CBUFFER_END
            struct App { float3 positionOS : POSITION; half3 normalOS : NORMAL; half4 color : COLOR; };
            struct Screen { float4 positionCS : SV_POSITION; half3 color : COLOR; half fog : TEXCOORD0; };
            Screen Vert(App input)
            {
                Screen o;
                o.positionCS = TransformObjectToHClip(input.positionOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                half3 n = TransformObjectToWorldNormal(input.normalOS);
                Light key = GetMainLight();
                half3 tint = input.color.rgb;
                half glow = input.color.a;
                if (glow > .9)
                {
                    // An unlit status light, turquoise only during the opening.
                    tint = lerp(tint,half3(1,.19,.08),_Status.z);
                    tint = lerp(tint,half3(1,.88,.54),_Status.x);
                    tint = lerp(tint,half3(.34,1,.86),_Status.y);
                    tint *= 1 - .82 * _Status.w;
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    tint = SRGBToLinear(tint);
                #endif
                half3 lit = max(SampleSH(n), half3(.43,.46,.53)) + key.color * (.08 + .64 * saturate(dot(n,key.direction)));
                half3 enamel = tint * lerp(lit, half3(1,1,1), glow);
                o.color = lerp(_BaseColor.rgb,enamel,saturate(_BaseColor.g*1.2));
                return o;
            }
            half4 Frag(Screen input) : SV_Target { return half4(MixFog(input.color,input.fog),1); }
            ENDHLSL
        }
    }
}
