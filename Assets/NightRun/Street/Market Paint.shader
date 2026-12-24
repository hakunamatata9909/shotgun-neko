Shader "Shotgun Neko/Market Paint"
{
    Properties
    {
        [MainTexture] _BaseMap ("Colour atlas", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint and hit feedback", Color) = (1,1,1,1)
        _EmissionMap ("Signal mask", 2D) = "black" {}
        [HDR] _EmissionColor ("Signal", Color) = (0,0,0,1)
        _Fur ("Soft coat", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _EmissionColor;
                half _Fur;
            CBUFFER_END

            struct Vertex
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };
            struct Surface
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half3 view : TEXCOORD2;
                half fog : TEXCOORD3;
            };
            Surface Vert(Vertex v)
            {
                Surface p;
                float3 w = TransformObjectToWorld(v.positionOS);
                p.positionCS = TransformWorldToHClip(w);
                p.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                p.normal = TransformObjectToWorldNormal(v.normalOS);
                p.view = GetWorldSpaceNormalizeViewDir(w);
                p.fog = ComputeFogFactor(p.positionCS.z);
                return p;
            }
            half4 Frag(Surface p) : SV_Target
            {
                // One mobile pass for the skinned character and the small machine parts.
                // A broad key and a soft outline keep them readable against each district.
                half3 n = normalize(p.normal);
                half3 view = normalize(p.view);
                Light key = GetMainLight();
                half light = dot(n,key.direction);
                half band = smoothstep(-.22h,.16h,light);
                half top = saturate(.53h+.47h*n.y);
                half3 sky = max(SampleSH(n),half3(.28h,.31h,.39h));
                half3 fill = sky * (.46h+.29h*top) + (.085h+.12h*top);
                half3 direct = key.color * (.25h*band+.38h*saturate(light));
                half3 paint = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.uv).rgb;
                half3 tint = paint*_BaseColor.rgb;
                half3 albedo = tint * (fill+direct+_Fur*.125h);
                half edge = smoothstep(.50h,.93h,1.0h-saturate(dot(n,view)));
                half3 rim = lerp(half3(.048h,.073h,.10h),
                                 (.18h+tint)*(.24h+.26h*top),_Fur);
                albedo += edge*rim*top*_BaseColor.g;
                half3 signal = SAMPLE_TEXTURE2D(_EmissionMap,sampler_EmissionMap,p.uv).rgb;
                albedo += signal*_EmissionColor.rgb;
                return half4(MixFog(albedo,p.fog),1);
            }
            ENDHLSL
        }
    }
}
