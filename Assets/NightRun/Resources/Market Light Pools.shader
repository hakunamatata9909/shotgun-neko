Shader "Hidden/Shotgun Neko/Market Light Pools"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-45" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Input
            {
                float3 positionOS:POSITION;
                half4 data:TEXCOORD0;
                half4 tint:COLOR;
            };
            struct Screen
            {
                float4 positionCS:SV_POSITION;
                half3 data:TEXCOORD0;
                half4 tint:COLOR;
            };
            Screen Vert(Input v)
            {
                Screen o;
                float3 ws=TransformObjectToWorld(v.positionOS);
                float d=distance(ws,_WorldSpaceCameraPos);
                if (v.data.z>0.5)
                {
                    ws.z+=sin(v.data.w+_Time.y*1.93)*.035;
                    ws+=mul((float3x3)UNITY_MATRIX_I_V,float3(v.data.xy,.24)*v.data.z);
                }
                o.positionCS=TransformWorldToHClip(ws);
                o.data=v.data.xyz;
                o.tint=v.tint;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint.rgb=SRGBToLinear(o.tint.rgb);
                #endif
                o.tint.a*=1.0-smoothstep(14,31,d);
                if (v.data.z>0.5) o.tint.a*=smoothstep(2.25,4.65,d);
                return o;
            }

            half4 Frag(Screen i) : SV_Target
            {
                half f=saturate(1.0-dot(i.data.xy,i.data.xy));
                f*=f;
                if (i.data.z>0.5) f*=f;
                return half4(i.tint.rgb,i.tint.a*f);
            }
            ENDHLSL
        }
    }
}
