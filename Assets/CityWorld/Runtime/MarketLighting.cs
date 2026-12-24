using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShotgunNeko.World
{
    // Keep time of day out of the albedo maps. Only this scene's copy of the sky
    // and its live lights are changed. The editor material remains reusable.
    internal sealed class MarketLighting : IDisposable
    {
        readonly struct Hour
        {
            public readonly string Name;
            public readonly Color Zenith, Middle, Horizon, Rim, Haze, Ambient, Sun;
            public readonly float Intensity, Night, Angle;
            public Hour(string name, int zenith, int middle, int horizon, int rim, int haze, int ambient,
                int sun, float intensity, float night, float angle)
            {
                Name=name;
                Zenith=Rgb(zenith); Middle=Rgb(middle); Horizon=Rgb(horizon); Rim=Rgb(rim);
                Haze=Rgb(haze); Ambient=Rgb(ambient); Sun=Rgb(sun);
                Intensity=intensity; Night=night; Angle=angle;
            }
            static Color Rgb(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        }

        static readonly Hour[] hours =
        {
            new("노을시장",   0x092948,0x435589,0xe67794,0xffa88a,0x857699,0x8d9fc6,0xffedeb,1.07f,.47f,42f),
            new("물빛골목",   0x082748,0x135283,0x75bec7,0xcca4df,0x4e7e9a,0x92aec8,0xe6f6ff,1.09f,.74f,49f),
            new("달빛상가",   0x070e32,0x243568,0x8467ac,0xb468aa,0x4b5179,0x7e92bc,0xd1dbff,1.14f,1f,62f),
            new("심야 배송로", 0x071d3b,0x183d6d,0x386b8a,0x9771b8,0x456486,0x7893b1,0xc7e7ff,1.19f,.91f,31f),
            new("새벽시장",   0x243f72,0x818cc5,0xf09bb8,0xffcbbe,0xaf8eae,0xa5aac0,0xffeded,1.27f,.26f,24f)
        };

        readonly Material originalSky, sky;
        readonly Light sun;
        readonly Color oldSun, oldAmbient, oldFog;
        readonly float oldIntensity, oldNear, oldFar;
        readonly bool fogEnabled;
        readonly FogMode fogType;
        readonly AmbientMode ambientType;
        readonly Quaternion rotation;

        internal MarketLighting()
        {
            originalSky=RenderSettings.skybox;
            if (originalSky && originalSky.HasProperty("_Night"))
            {
                sky=new Material(originalSky) { name="Night market clock" };
                RenderSettings.skybox=sky;
            }
            sun=RenderSettings.sun;
            if (sun)
            {
                oldSun=sun.color;
                oldIntensity=sun.intensity;
                rotation=sun.transform.rotation;
            }
            ambientType=RenderSettings.ambientMode;
            oldAmbient=RenderSettings.ambientLight;
            fogEnabled=RenderSettings.fog;
            fogType=RenderSettings.fogMode;
            oldFog=RenderSettings.fogColor;
            oldNear=RenderSettings.fogStartDistance;
            oldFar=RenderSettings.fogEndDistance;
        }

        static Hour For(int stage) => hours[Mathf.Clamp(stage-1,0,hours.Length-1)];
        internal static string PlaceName(int stage) => For(stage).Name;

        internal void SetHour(int stage)
        {
            Hour h=For(stage);
            if (sky)
            {
                sky.SetColor("_Zenith",h.Zenith);
                sky.SetColor("_Twilight",h.Middle);
                sky.SetColor("_Horizon",h.Horizon);
                sky.SetColor("_Afterglow",h.Rim);
                sky.SetColor("_Ridge",Color.Lerp(h.Haze,h.Zenith,.6f));
                sky.SetColor("_StreetHaze",h.Haze);
                sky.SetFloat("_Night",h.Night);
            }
            if (sun)
            {
                sun.color=h.Sun;
                sun.intensity=h.Intensity;
                sun.transform.rotation=Quaternion.Euler(h.Angle,stage is 2 or 5 ? 132f : -38f,0f);
            }
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=h.Ambient;
            RenderSettings.fog=true;
            RenderSettings.fogMode=FogMode.Linear;
            RenderSettings.fogStartDistance=17f;
            RenderSettings.fogEndDistance=68f;
            RenderSettings.fogColor=h.Haze;
        }

        public void Dispose()
        {
            if (sun)
            {
                sun.color=oldSun;
                sun.intensity=oldIntensity;
                sun.transform.rotation=rotation;
            }
            if (!sky || RenderSettings.skybox==sky)
            {
                RenderSettings.skybox=originalSky;
                RenderSettings.ambientMode=ambientType;
                RenderSettings.ambientLight=oldAmbient;
                RenderSettings.fog=fogEnabled;
                RenderSettings.fogMode=fogType;
                RenderSettings.fogColor=oldFog;
                RenderSettings.fogStartDistance=oldNear;
                RenderSettings.fogEndDistance=oldFar;
            }
            if (sky) UnityEngine.Object.Destroy(sky);
        }
    }
}
