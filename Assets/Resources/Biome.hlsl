#ifndef LITTLE_PLANET_BIOME
#define LITTLE_PLANET_BIOME

// Tile-independent transitions in local space. Smooth across the date line,
// including on both sides of a carved wall. See SurfaceBiome.At for the names.
half4 RegionWeights(float3 up)
{
    float wave=.045*sin(dot(up,float3(4,9,-3)));
    float2 compass=up.xz*rsqrt(max(.0001,dot(up.xz,up.xz)));
    return half4(smoothstep(.74,.89,dot(compass,float2(-.15,.98))-wave),
                 smoothstep(.56,.72,dot(compass,float2(.34,-.94))-wave),
                 1-smoothstep(-.08,.08,up.x),
                 smoothstep(.67,.822,abs(up.y)+wave));
}

half3 Regional(half4 w, float north, half3 steppe, half3 tropic, half3 desert,
               half3 woods, half3 tundra, half3 south)
{
    half3 c=lerp(steppe,woods,w.z);
    c=lerp(lerp(c,tropic,w.x),desert,w.y);
    return lerp(c,north>0?tundra:south,w.w);
}

half3 GroundTint(half4 w,float north)
{
    return Regional(w,north,half3(.54,.285,.118),half3(.315,.146,.066),half3(.89,.305,.075),
                    half3(.255,.173,.098),half3(.26,.32,.365),half3(.38,.26,.44));
}

half3 LeafTint(half4 w,float north)
{
    return Regional(w,north,half3(.46,.73,.077),half3(.04,.73,.32),half3(.62,.72,.115),
                    half3(.086,.532,.172),half3(.34,.62,.47),half3(.065,.71,.57));
}

half3 BedTint(half4 w,float north)
{
    return Regional(w,north,half3(.142,.297,.033),half3(.021,.23,.108),half3(.29,.312,.048),
                    half3(.025,.156,.053),half3(.104,.248,.177),half3(.039,.169,.196));
}

half3 RegionalFrost(half4 w,float north)
{
    return Regional(w,north,half3(.79,.90,1),half3(.52,.94,.93),half3(1,.768,.54),
                    half3(.59,.76,.94),half3(.53,.834,1),half3(.84,.66,1));
}
#endif
