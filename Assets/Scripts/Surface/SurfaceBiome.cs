using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    // Local direction, not the camera or the changing ice height, identifies a region.
    // These are the midpoints of the transition bands in Biome.hlsl.
    internal static class SurfaceBiome
    {
        internal enum Kind { Steppe, Tropics, Desert, Woodland, Tundra, PolarGarden }
        internal static Kind At(Vector3 local)
        {
            var p=local.normalized;
            float wave=.045f*Mathf.Sin(9*p.y+4*p.x-3*p.z);
            if (Mathf.Abs(p.y)+wave>.746f) return p.y>0 ? Kind.Tundra : Kind.PolarGarden;
            float horizon=Mathf.Sqrt(p.x*p.x+p.z*p.z);
            if (.98f*p.z-.15f*p.x>(.815f+wave)*horizon) return Kind.Tropics;
            if (.34f*p.x-.94f*p.z>(.64f+wave)*horizon) return Kind.Desert;
            return p.x<0 ? Kind.Woodland : Kind.Steppe;
        }

        internal static string Name(Vector3 local) => At(local) switch
        {
            Kind.Tropics=>"Тропики",
            Kind.Desert=>"Красная пустыня",
            Kind.Woodland=>"Лесостепь",
            Kind.Tundra=>"Тундра",
            Kind.PolarGarden=>"Полярный сад",
            _=>"Цветущая степь"
        };
    }
}
