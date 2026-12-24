Shader "Hidden/Shotgun Neko/Compactor Floor"
{
    Properties
    {
        _Timing ("Pattern Time", Vector) = (1,0,0,0)
        _Gate ("Gap and travelling edge",Vector) = (.425,.035,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-12" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Timing, _Gate;
            CBUFFER_END
            struct Vertex { float3 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct Pixel { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.positionCS = TransformObjectToHClip(v.positionOS);
                o.uv = v.uv;
                return o;
            }
            half band(float distance, float width)
            {
                return 1 - smoothstep(width, width + max(.001, fwidth(distance)), abs(distance));
            }
            half4 Frag(Pixel i) : SV_Target
            {
                float2 p = i.uv;
                bool lane = _Timing.x > 1.5 && _Timing.x < 2.5;
                bool twin = _Timing.x > 3.5;
                bool seal = _Timing.x > 2.5 && !twin;
                bool acting = _Timing.y >= 1;
                float time = _Timing.y - (acting ? 1 : 0);
                float radius = length(p);
                float border = lane ? max(abs(p.x),abs(p.y)) : radius;
                clip(1 - border);
                half3 heat = lerp(half3(1,.34,.15),half3(1,.10,.31),_Timing.z);
                half3 high = half3(1,.91,.64);
                half3 rgb = heat;
                half alpha = .13;
                float stripe = frac((p.x + p.y) * (lane ? 5 : seal ? 3 : 17));
                half edge = band(1-border, seal ? .055 : lane ? .035 : .009);
                half marks = 0;
                if (!acting)
                {
                    half pulse = .52 + .48 * cos(time * 18.85);
                    half hatch = twin ? 0 : step(.58,stripe);
                    alpha += .09 * time + .055*hatch;
                    if (lane)
                    {
                        float repeat = frac((p.y + abs(p.x)*.19 - time*.28)*3.5);
                        marks = smoothstep(.87,.94,repeat) * (1-step(.75,abs(p.x)));
                        marks += band(abs(p.x) - .8,.02);
                        marks += band(p.y - time*2 + 1,.013);
                    }
                    else
                    {
                        marks = band(radius - (1-time), seal ? .037 : .007);
                        marks += step(.89,radius) * hatch * .67;
                        if (seal)
                        {
                            marks += band(abs(p.x) - abs(p.y), .066) * (1-step(.39,radius));
                        }
                    }
                    alpha = max(alpha, saturate(edge + marks) * (.67 + .33*pulse));
                    rgb = lerp(heat, high, saturate(edge*.43 + marks*.61 + pulse*time*.24));
                }
                else
                {
                    float front = lane ? .5*p.y+.5 : radius;
                    float wave = front-_Timing.w;
                    half core = band(wave, twin ? _Gate.y : lane ? .045 : .017);
                    half glow = 1-smoothstep(.01,.14,abs(wave));
                    if (seal)
                    {
                        core = band(radius - time*1.45,.09);
                        glow = 1-time;
                    }
                    alpha = saturate(.04 + glow*.61 + core + edge*.47);
                    rgb = lerp(heat,high,saturate(core + glow*.27));
                }
                if (twin)
                {
                    // Mark the route even in grayscale. Arrows and two continuous
                    // rails stay still for the entire warning and both beats.
                    float distanceToRail = abs(p.x) - p.y * _Gate.x;
                    half rail = band(distanceToRail,.005);
                    float repeat = (p.y - abs(p.x)*.78)*4.0;
                    float blur = clamp(fwidth(repeat),.003,.14);
                    half arrow = (1-smoothstep(.047,.047+blur,abs(frac(repeat)-.37)))
                        * (1-smoothstep(.115,.124,abs(p.x))) * step(.06,p.y);
                    if (distanceToRail < 0)
                    {
                        rgb = lerp(half3(.08,.94,.79),half3(.91,1,.99),arrow);
                        alpha = .26 + .68*arrow;
                    }
                    rgb = lerp(rgb,half3(.50,1,.89),rail);
                    alpha = max(alpha,rail*.98);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = SRGBToLinear(rgb);
                #endif
                return half4(rgb,alpha);
            }
            ENDHLSL
        }
    }
}
