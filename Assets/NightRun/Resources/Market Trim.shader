Shader "Hidden/Shotgun Neko/Market Trim"
{
    Properties
    {
        [MainTexture] _BaseMap ("Market shops", 2D) = "white" {}
        _SideStreet ("Side street shops", 2D) = "white" {}
        _Murals ("Local neighbourhood signs", 2D) = "white" {}
        _Window ("Window light", Color) = (0.85, 0.91, 1, 1)
        _Lamp ("Lantern light", Color) = (1, 0.96, 0.96, 1)
        _SkyFill ("Street fill", Color) = (0.66, 0.71, 0.82, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+30" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_SideStreet);
            TEXTURE2D(_Murals);

            CBUFFER_START(UnityPerMaterial)
                half4 _Window, _Lamp, _SkyFill;
            CBUFFER_END
            struct App
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                float4 data : TEXCOORD0;
                half4 color : COLOR;
            };
            struct Screen
            {
                float4 positionCS : SV_POSITION;
                float3 uv : TEXCOORD0;
                half4 tint : COLOR;
                half fog : TEXCOORD1;
                float cameraGap : TEXCOORD2;
            };
            Screen Vert(App input)
            {
                Screen o;
                float3 positionWS=TransformObjectToWorld(input.positionOS);
                o.uv=input.data.xyz;
                // End caps and paper of each lantern swing together, in world space.
                if(input.data.w>0)
                {
                    float3 pivot=positionWS-input.data.xyz;
                    float space=distance(pivot,_WorldSpaceCameraPos);
                    positionWS=pivot+input.data.xyz*smoothstep(2.25,4.65,space);
                    positionWS.z += sin(input.data.w+_Time.y*1.93)*.035;
                    o.uv=float3(0,0,2);
                }
                o.positionCS=TransformWorldToHClip(positionWS);
                o.cameraGap=distance(positionWS,_WorldSpaceCameraPos)-(input.data.w<0 ? 1.95 : 0);
                o.fog=ComputeFogFactor(o.positionCS.z);
                half3 tint=input.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    tint=SRGBToLinear(tint);
                #endif
                Light sun=GetMainLight();
                half d=saturate(dot(TransformObjectToWorldNormal(input.normalOS),sun.direction));
                half3 light=_SkyFill.rgb+sun.color*(.10h+.44h*d);
                half3 glow=o.uv.z>1.5 && o.uv.z<2.5 ? _Lamp.rgb : _Window.rgb;
                o.tint=half4(tint*lerp(light,glow,input.color.a),1);
                return o;
            }
            half4 Frag(Screen input) : SV_Target
            {
                // The handful of hanging ornaments are deliberately non-solid.
                // Hide them near the eye, so a vault cannot fill the camera.
                clip(input.cameraGap-.68);
                half3 color=input.tint.rgb;
                if (input.uv.z>.5 && input.uv.z<1.5)
                    color*=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv.xy).rgb;
                else if (input.uv.z>3.5)
                    color*=SAMPLE_TEXTURE2D(_Murals,sampler_BaseMap,input.uv.xy).rgb;
                else if (input.uv.z>2.5)
                    color*=SAMPLE_TEXTURE2D(_SideStreet,sampler_BaseMap,input.uv.xy).rgb;
                return half4(MixFog(color,input.fog),1);
            }
            ENDHLSL
        }
    }
}
