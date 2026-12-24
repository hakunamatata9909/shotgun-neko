Shader "Hidden/Shotgun Neko/Market Walls"
{
    Properties
    {
        [MainTexture] _BaseMap ("Neutral city atlas", 2D) = "white" {}
        [MainColor] _BaseColor ("Paint", Color) = (1,1,1,1)
        _Sunset ("Light on upper floors", Color) = (0.98,0.86,0.92,1)
        _Cool ("Bounce from alley", Color) = (0.55,0.65,0.86,1)
        _Ground ("Street height", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _Sunset, _Cool;
                float _Ground;
            CBUFFER_END
            struct Geometry
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };
            struct View
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half height : TEXCOORD1;
                half3 ambient : TEXCOORD2;
                half3 sun : TEXCOORD3;
                half fog : TEXCOORD4;
            };
            View Vert(Geometry v)
            {
                View o;
                float3 ws=TransformObjectToWorld(v.positionOS);
                o.positionCS=TransformWorldToHClip(ws);
                o.height=ws.y-_Ground;
                o.uv=TRANSFORM_TEX(v.uv,_BaseMap);
                half3 normal=TransformObjectToWorldNormal(v.normalOS);
                Light source=GetMainLight();
                half direct=dot(source.direction,normal);
                half skylight=saturate(.58h+.42h*normal.y);
                half lit=saturate(.46h*direct+.23h*smoothstep(-.18h,.19h,direct));
                o.ambient=max(SampleSH(normal),half3(.19h,.23h,.32h))*(.38h+.38h*skylight)
                    +_Cool.rgb*(.29h+.23h*skylight);
                o.sun=source.color*lit;
                o.fog=ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(View input) : SV_Target
            {
                half3 paint=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv).rgb*_BaseColor.rgb;
                // Low floors receive cool reflected sky. The upper storeys gradually
                // emerge into the key light. No lighting is baked into the atlas.
                half sky=smoothstep(1.1h,8.4h,input.height);
                half foot=lerp(.54h,1.0h,smoothstep(-.1h,1.35h,input.height));
                half3 bounce=input.ambient*lerp(.86h,1.11h,sky);
                half3 spill=input.sun*lerp(.49h,.99h,sky);
                half3 surface=paint*(bounce+spill)*foot;
                surface+=sky*(_Sunset.rgb*.052h);
                return half4(MixFog(surface,input.fog),1);
            }
            ENDHLSL
        }
    }
}

