Shader "Shotgun Neko/Namsan Dusk"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.22, 0.37, 0.53, 1)
        _Twilight ("Twilight", Color) = (0.48, 0.54, 0.65, 1)
        _Horizon ("Horizon", Color) = (0.80, 0.72, 0.71, 1)
        _Afterglow ("Afterglow", Color) = (1, 0.73, 0.54, 1)
        _Ridge ("Namsan ridge", Color) = (0.35, 0.37, 0.48, 1)
        _TowerAzimuth ("Tower compass angle", Range(-180, 180)) = 9
        _TowerHeight ("Tower height", Range(0.12, 0.34)) = 0.245
        _Night ("Lantern hour", Range(0, 1)) = 0
        _StreetHaze ("Street haze", Color) = (0.54, 0.46, 0.61, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Twilight, _Horizon, _Afterglow, _Ridge, _StreetHaze;
                float _TowerAzimuth, _TowerHeight, _Night;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.direction = positionOS.xyz;
                return output;
            }

            float Lattice(float2 cell)
            {
                float3 p = frac(cell.xyx * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise(float2 coordinates)
            {
                float2 cell = floor(coordinates);
                float2 t = frac(coordinates);
                t = t * t * (3.0 - 2.0 * t);
                return lerp(lerp(Lattice(cell), Lattice(cell + float2(1, 0)), t.x),
                            lerp(Lattice(cell + float2(0, 1)), Lattice(cell + float2(1, 1)), t.x), t.y);
            }

            float Profile(float2 p, float bottom, float top, float lowerWidth, float upperWidth, float2 aa)
            {
                float width = lerp(lowerWidth, upperWidth, saturate((p.y - bottom) / (top - bottom)));
                return (1.0 - smoothstep(width - aa.x, width + aa.x, abs(p.x)))
                    * smoothstep(bottom - aa.y, bottom + aa.y, p.y)
                    * (1.0 - smoothstep(top - aa.y, top + aa.y, p.y));
            }

            half3 DrawTower(half3 color, float2 p, float2 aa)
            {
                float base = Profile(p, -0.042, 0.060, 0.106, 0.098, aa);
                float shaft = Profile(p, 0.008, 0.665, 0.048, 0.029, aa);
                float deckFoot = Profile(p, 0.584, 0.638, 0.054, 0.116, aa);
                float deck = Profile(p, 0.623, 0.736, 0.116, 0.116, aa);
                float roof = Profile(p, 0.735, 0.768, 0.118, 0.075, aa);
                float neck = Profile(p, 0.758, 0.838, 0.032, 0.021, aa);
                float mast = Profile(p, 0.812, 1.0, 0.017, 0.008, aa);
                float silhouette = max(max(base, shaft), max(max(deckFoot, deck), max(roof, max(neck, mast))));
                half lightSide = smoothstep(-0.094, 0.052, p.x);
                half3 metal = lerp(half3(0.30, 0.25, 0.30), half3(0.10, 0.105, 0.16), lightSide);
                float glass = Profile(p, 0.664, 0.696, 0.107, 0.107, aa);
                float mullions = smoothstep(0.12, 0.28, frac((p.x + 0.12) * 35.0));
                float cornice = Profile(p, 0.725, 0.735, 0.112, 0.112, aa);
                float beacon = Profile(p, 0.982, 1.009, 0.008, 0.008, aa);
                color = lerp(color, metal, silhouette);
                color = lerp(color, half3(1.0, 0.70, 0.35), glass * lerp(0.35, 0.85, mullions));
                color = lerp(color, half3(0.78, 0.59, 0.48), cornice * 0.68);
                return lerp(color, half3(1.0, 0.20, 0.09), beacon * (0.75 + 0.25*sin(_Time.y*3.5)));
            }

            // A quiet line of apartments below the ridge. Match the seam at
            // +/- pi and filter the roof edges in screen space. These are distant
            // silhouettes only, never additional grapple targets.
            half3 Blocks(half3 sky, float angle, float height, float2 footprint)
            {
                float plot = (angle * .15915494 + .5) * 112;
                float lot = floor(plot);
                float seed = Lattice(float2(lot,7.0));
                float x = frac(plot);
                float edge = max(.014,footprint.x*9.2);
                float aa = max(.0008,footprint.y*.62);
                float roof = .012 + .066 * seed * seed;
                float crown = (1.0 - smoothstep(.20-edge,.20+edge,abs(x-.57))) * step(.52,seed);
                float top = roof + crown*.011;
                float face = 1.0-smoothstep(top-aa,top+aa,height);
                float side = smoothstep(.68-edge,.68+edge,x);
                half3 facade = lerp(_Ridge.rgb*.56, _Twilight.rgb, .14+.15*seed-.11*side);
                half3 tint = lerp(_Twilight.rgb, _Horizon.rgb, .43);
                // Wide bands stay legible on the lowest world resolution.
                float strip = 1.0-smoothstep(.002-aa,.002+aa,abs(height-roof+.010));
                float band = 1.0-smoothstep(.215-edge,.215+edge,abs(x-.34));
                facade += tint*strip*band*step(.30,seed)*(.26+.26*_Night);
                float lower = 1.0-smoothstep(.002-aa,.002+aa,abs(height-roof+.033));
                facade += tint*lower*band*step(.60,seed)*(.18+.17*_Night);
                float haze = 1.0-smoothstep(-.13,.061,height);
                facade = lerp(facade,_StreetHaze.rgb,.10+.90*haze);
                return lerp(sky,facade,face);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(input.direction);
                float height = ray.y;
                float2 axis;
                sincos(radians(_TowerAzimuth), axis.x, axis.y);
                float across = dot(ray.xz, float2(axis.y, -axis.x));
                float forward = dot(ray.xz, axis);
                float angle = dot(ray.xz, ray.xz) > 0.000001 ? atan2(across, forward) : 0.0;
                float glow = pow(saturate(dot(ray, normalize(float3(-0.61, 0.12, 0.78)))), 5.0);
                half3 color = lerp(_Horizon.rgb, _Afterglow.rgb, glow * 0.75);
                color = lerp(color, _Twilight.rgb, smoothstep(0.045, 0.345, height));
                color = lerp(color, _Zenith.rgb, smoothstep(0.23, 0.6, height));

                // Use the angular pixel footprint to avoid blinking, single-pixel stars.
                float2 skyUV = ray.xz / max(.35, height+1.0);
                float2 stars = skyUV * 65;
                float starSeed = Lattice(floor(stars));
                float pixel = clamp(length(fwidth(stars))*.5,.025,.20);
                float spark = 1.0-smoothstep(.025-pixel,.112+pixel,length(frac(stars)-.5));
                color += half3(.55,.63,.84)*spark*step(.967,starSeed)*_Night*smoothstep(.16,.5,height);
                float moonDistance = distance(ray, normalize(float3(-.145,.426,.94)));
                float disk = 1.0 - smoothstep(.043,.046,moonDistance);
                float cutOut = 1.0 - smoothstep(.039,.041,distance(ray,normalize(float3(-.127,.446,.94))));
                color += half3(.095,.13,.16)*exp2(-moonDistance*22)*_Night;
                color = lerp(color,half3(1.0,.88,.61),disk*(1.0-cutOut)*saturate(_Night*1.3));

                // Project wispy clouds onto a plane so their detail wraps around the whole sky.
                float2 cloudUV = ray.xz / (max(height, 0.0) + 0.32) * float2(1.6, 6.5);
                cloudUV.y *= 1.42;
                cloudUV.x += _Time.y*.002;
                float vapor = 0.60 * Noise(cloudUV) + 0.27 * Noise(cloudUV * 2.14) + 0.13 * Noise(cloudUV * 5.31);
                float cloud = smoothstep(0.55, 0.76, vapor) * smoothstep(0.10, 0.23, height)
                    * (1.0 - smoothstep(0.52, 0.88, height));
                half3 cloudTint = lerp(_Twilight.rgb*1.3, _Afterglow.rgb, saturate(1.08-height*2.4+glow*.20));
                color = lerp(color, cloudTint, cloud * .58);

                float distant = 0.028 + 0.024 * sin(ray.x * 7.5 + ray.z * 5.4)
                    + 0.016 * sin(ray.z * 14.0 - ray.x * 9.5);
                float hill = 0.006 + 0.142 * exp2(-12.0 * angle * angle)
                    + 0.035 * exp2(-18.0 * (angle + 0.38) * (angle + 0.38));
                hill += 0.006 * sin(angle * 26.0) * exp2(-4.0 * angle * angle);
                float horizonAA = max(fwidth(height), 0.001);
                color = lerp(color, lerp(_Horizon.rgb, _Ridge.rgb, 0.58),
                    smoothstep(-horizonAA, horizonAA, distant - height));
                color = lerp(color, _Ridge.rgb * lerp(0.75, 1.0, saturate(height / 0.18)),
                    smoothstep(-horizonAA, horizonAA, hill - height));
                float2 footprint = float2(length(fwidth(ray.xz)),horizonAA);
                float2 cell = float2(angle*53,height*89);
                float2 cut = clamp(footprint*float2(29,50),.03,.36);
                float2 lit = 1.0-smoothstep(float2(.22,.14)-cut,float2(.22,.14)+cut,abs(frac(cell)-.5));
                float homes = step(.67,Lattice(floor(cell)))*lit.x*lit.y;
                color += homes*smoothstep(.02,.07,height)*step(height,hill-.01)*_Night*half3(.22,.18,.17);
                if(height<.13) color = Blocks(color,angle,height,footprint);

                const float summit = 0.151;
                float2 tower = float2(angle, height - summit) / _TowerHeight;
                // Compute the pixel footprint on the view ray to keep the narrow mast stable.
                float2 aa = max(float2(fwidth(across), fwidth(height)) * 0.48 / _TowerHeight, 0.001);
                color = DrawTower(color, tower, aa);
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
