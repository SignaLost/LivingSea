// Living Sea's water: everything LivingSeaWater.shader's blocks share.
//
// The waves are a sum of Gerstner trains laid out each frame by the mod (core/Waves.cs) and sent as the lists
// _LS_WaveRuns and _LS_WaveShapes. Gerstner() below must stay the same arithmetic, in the same order, as
// Waves.Displace in the mod, or boats will float on a different sea from the one drawn.
//
// Toward the shore each train shrinks with the water under it, read from the sea floor the mod keeps around the
// camera (core/SeaFloor.cs) as the texture _LS_Ground; the shore foam lies where that floor meets the water, so
// plants and objects in the water make none.
//
// The look keeps the game's water material values (colors, depth fade, shore fade, foam color, refraction, the
// Ashlands colors), so the game's materials and the mods that restyle them still decide the palette. What is
// Living Sea's own is drawn on a grid of square pixels laid on the water at rest: ripples, glints and foam keep that
// grid as the camera moves, and swing back and forth with it as each wave passes. The light and the colors are
// smooth, as the game's are.
//
// The game lights the world in deferred shading, where see-through things get no shadows. The mod copies the sun's
// shadow map and the values that place it in the world each frame (modules/SunShadows.cs, LivingSeaSunShadowData
// .shader), and SunShadow() below reads them the way Unity's own shadow collector does.

#ifndef LIVING_SEA_WATER_INCLUDED
#define LIVING_SEA_WATER_INCLUDED

#include "Lighting.cginc"
#include "UnityPBSLighting.cginc"
#include "Tessellation.cginc"

sampler2D _BackgroundTex;
// Where the local player is on screen (modules/PlayerMask.cs); black when the mod draws no mask.
sampler2D _LS_PlayerMask;
UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

fixed4 _ColorTop;
fixed4 _ColorBottom;
fixed4 _ColorBottomShallow;
fixed4 _SurfaceColor;
fixed4 _FoamColor;
half _Glossiness;
half _Metallic;
float _DepthFade;
float _ShoreFade;
float _FoamDepth;
float _RefractionScale;
float _RefractionMax;
float _Tess;
float _IsLod;
float _VisibleMaxDistance;
float _WaterEdge;

float _AshlandsDistance;
float _AshlandsYOffset;
fixed4 _AshlandsSurfaceColor;
fixed4 _AshlandsFoamColor;
fixed4 _AshlandsColorTop;
fixed4 _AshlandsColorBottom;
fixed4 _AshlandsColorBottomShallow;

// Set by the game on each water tile.
float _WaterTime;
float _UseGlobalWind;
float _depth[4];

// Set by the game for the whole scene.
float4 _GlobalWind1;
float4 _GlobalWind2;
float _GlobalWindAlpha;
float4 _SunDir;
float4 _SunFogColor;

// The fog values the game's own water reads; Unity fills them from the scene's fog settings.
float unity_FogDensity;
float unity_FogStart;
float unity_FogEnd;

// Set by Living Sea for the whole scene.
float4 _LS_WaveRuns[24];
float4 _LS_WaveShapes[24];
float _LS_WaveShores[24];
float _LS_WaveCount;
float _LS_SeaLevel;
// The sea floor around the camera: heights a meter apart, measured from the game's sea level (w), with how open the
// water is to the ocean (green) and the share of the waves left at the shore there (blue) beside each; xy is where the
// first one lies, z how many there are across (0 while there is none), and the edge the meters it fades out over.
sampler2D _LS_Ground;
float4 _LS_GroundArea;
float _LS_GroundEdge;
float _LS_Pixel;
float _LS_PixelDistance;
// The fine moving detail on the surface, worked out by the mod (core/SurfaceDetail.cs): the surface's slopes along x
// (red) and z (green) over a repeating square, one texel per pixel of the water's pixel grid, point-sampled with its
// mipmaps; and 1 / meters across the square, and texels along its side.
sampler2D _LS_Detail;
float4 _LS_DetailArea;
float _LS_Sparkle;
// The sun's glints: the cosine of the tilt off a perfect mirror within which a pixel glints fully (x) and dimly (y),
// and how bright the dim halo is (z).
float4 _LS_Glint;
// Reflections of what the camera sees, by the mod's render quality: steps taken along a reflected ray (0 for none, the
// sky probe alone), steps narrowing down where it meets something, how much each step lengthens, and meters of the first.
float4 _LS_Reflect;
float _LS_FoamSize;
float _LS_FoamOpacity;
float _LS_FoamTint;
// The brightness and cover of the freshest, most solid foam (tint, opacity); foam dims toward _LS_FoamTint and
// _LS_FoamOpacity as it ages and fizzles out.
float4 _LS_FoamFresh;
// How bright the foam is in the light falling now against full daylight (1 by day, lower at night), so it does not
// stand out in the dark; set each frame by the mod.
float _LS_FoamLight;
// The foam's shape and layers: meters its thickest parts stand above its thinnest, the share of the water's own color
// in the thinnest foam, how much darker its hollows are than its tops, and how much its brightness varies from one
// pixel to the next.
float4 _LS_FoamShape;
// The share of that shape solid, fresh foam keeps; it gains the rest as it breaks up into lace.
float _LS_FoamSolidShape;
// Whitecaps, as shares of their wave's period: how far their solid foam reaches over the front ahead of the top, how far
// it stays solid behind the top, how white it is (z), and when its trail has fizzled out (0.5 is the trough behind).
float4 _LS_Whitecap;
// More of the whitecaps: the share of the period ahead of the top where the foam hanging over the front has fizzled out,
// and how squarely another train must run with the wind waves (cosine) to start shaping their crests and to shape them
// fully.
float4 _LS_Crests;
// Surf where the water is too shallow for the waves: the share of their height held back where the crests start
// breaking along their whole length and where they all do, and the share of the period behind a crest its lace lasts.
float4 _LS_Surf;
// Waves at the shore: the facing toward the land (cosine) below which a wave mostly glides along the shore, the facing at
// which it crashes fully, and the share of the swash a shore the waves only glide along still gets.
float4 _LS_ShoreWaves;
// The swash, the water each wave sends running up the shore: meters it climbs (straight up) for small and heavy waves,
// and the most meters across the ground it may reach for each, as Valheim's beaches are narrow.
float4 _LS_Swash;
// Its cycle: the share of each wave's period it spends running in (the rest pulling back), how far below the still
// water the backwash drains as a share of the run-up, and how much of the water's run the foam on it is carried.
float4 _LS_SwashCycle;
// Sand the backwash has just left: seconds it keeps a film of water, seconds the foam stranded there takes to fizzle,
// and meters the film stands over the sand.
float4 _LS_SwashBeach;
// Meters of water the swash's sheet over the sand holds behind its leading edge, for small and for heavy waves.
float4 _LS_SwashSheet;
// Where the swash meets the sand: meters of lip its sheet keeps at the leading edge, and meters under the sand the surface
// lies just past it, so between the water's corners the edge falls where it is worked out rather than short of it.
float4 _LS_SwashLip;
// The swash's edge warbling along the shore: its share while running in (it is whole as the water drains), meters
// across each lobe, and meters it wanders for small and for heavy waves.
float4 _LS_SwashEdge;
// The swash's foam: the share of the cycle behind the leading edge the broken wave's thick white covers as it starts in,
// the share the thin line covers once it runs up the shore, and meters across the band at the receding edge as the
// backwash starts and as it ends.
float4 _LS_SwashFoam;
// The surf by the size of the waves reaching the shore: meters out it reaches and seconds its lace lasts for small
// waves, and the wave height (meters) counted as heavy, which reaches the full band and lace of _LS_Wash.
float4 _LS_SurfCalm;
// Thin streaks of foam rushing up the face of a breaking crest, from the trough ahead of it: the share of the period
// ahead of the top where they end (inside the foam hanging over the front), meters across and along each streak, and
// how strong they are at their end.
float4 _LS_Rush;
// Pockets of thin foam scattered over the open sea: the share of their places holding one on a calm sea and on the
// heaviest, the waves' total height (meters) counted heaviest, and seconds a pocket lives on a calm sea.
float4 _LS_SeaFoam;
// The pockets: meters between their places (x), and seconds over which their wisps turn about on a calm sea (z).
float4 _LS_SeaFoamShape;
// How the pockets look: how much of the water's color their light foam covers on a calm sea and on the heaviest, the
// sea's energy from which their middles thicken into rough foam, and how thick at most.
float4 _LS_SeaFoamLook;
// How far the waves' own drift has carried the pockets (xy, meters), and the pockets' clock (z, seconds, running
// faster the heavier the weather), both added up by the mod so neither jumps when the weather changes.
float4 _LS_SeaFoamFlow;
// Meters across the calm foam line at the water's edge, meters across the surf on the roughest sea, meters of water in
// front of something standing in it that its foam reaches down to, and how rough the sea is now (0 to 1).
float _LS_CalmWidth;
// Breaking: the breaker index (wave height over the depth it breaks in), the share of the wind waves' crests breaking
// at sea in the strongest wind, nothing (z), and how strongly the bubbles under breaking foam whiten the water around it.
float4 _LS_Breakers;
// The sea now: which wave train stands tallest, meters of all the waves' heights together, nothing (z), and how much
// less of the sky a patch roughened by a gust reflects.
float4 _LS_Sea;
// Whitecaps: which wave train raised by the wind stands tallest, the wind strength at which crests start breaking, the
// wind at which foam is blown into streaks, and how gradually a whitecap fades toward the lower ends of its crest.
float4 _LS_Caps;
// Breaking foam: nothing (x), how thick the lace left behind a breaking wave starts out (below solid, so it shows as
// lace), seconds the lace left in the surf by heavy waves takes to fade, and meters out from the waterline that heavy
// waves break.
float4 _LS_Wash;
// The rough foam's pattern: meters between the holes of its net, meters across its thicker and thinner patches, and
// how many of the net's holes across its larger, burst holes are.
float4 _LS_Lace;
float _LS_ContactDepth;
float _LS_Rough;
// Wakes behind creatures, kept by the mod around the camera (modules/Wakes.cs): the ripples' height in red (the middle
// value flat, the ends _LS_WakeRange meters either way) and the churned trail in green; xy where the first value
// lies, z the meters across (0 while there is none), w the values across.
sampler2D _LS_Wakes;
float4 _LS_WakeArea;
float _LS_WakeRange;
// The sun's shadow map as the mod copied it (raw depth), how many texels it has across, the values that place it
// (one to a pixel, see LivingSeaSunShadowData.shader), the frame stamp that tells whether they are this frame's, and
// how Unity picks the cascades.
sampler2D _LS_SunShadowMap;
sampler2D _LS_SunShadowData;
float _LS_SunShadowSize;
float _LS_FrameStamp;
float _LS_ShadowSpheres;
float _LS_ShadowCascades;
// How far the gusts' patches (xy) have drifted with the wind, in widths of their noise; added up frame by frame by the
// mod, so a turning wind changes where they go from now on rather than where they have been. Foam never drifts: it
// sits on the water and moves only with it.
float4 _LS_Drift;
// 1 / meters across a patch the ripples vary in (x).
float4 _LS_Gusts;
// The sea's surface: the wind at which its rough look starts and is full, the share of its ripples it shows outside
// heavy weather, and how much less of them its calmest patches show.
float4 _LS_Roughness;
// Ponds and lakes: the share of the sea's ripples they show in a light wind, the wind over which they rise, and the most
// of the sea's they reach.
float4 _LS_Still;

struct Input
{
    float3 worldPos;
    float4 screenPos;
    // r: how pinched the crest is, g: the wave's height (0.5 is the water's level), b: the tile's depth share.
    float4 color : COLOR;
};

struct SurfaceOutputLivingSea
{
    fixed3 Albedo;
    fixed3 Normal;
    half3 Emission;
    half Metallic;
    half Smoothness;
    half Occlusion;
    fixed Alpha;
    // What is seen through the water, tinted by it: everything of it that the surface does not reflect instead.
    half3 Through;
    // What the camera sees mirrored in the water, and how much of the mirror it found (the sky probe gives the rest).
    half3 Mirror;
    half MirrorFound;
    // How much of the water is drawn at all, for the fading out of the far tiles.
    half Fade;
    // How much of the surface is foam, which takes no glints or reflections.
    half Foam;
    // How much of the sun reaches the surface: 0 in its shadow, 1 in full sun.
    half Sun;
    // How roughened by a gust the surface is here: 0 glassy, 1 ruffled.
    half Ruffle;
    // How far off the surface is, from 0 near to 1 at 150 m, where its finest tilts are averaged away.
    half Far;
};

// Repeats every 289 cells, so the mod can wrap the drift without a jump.
float Hash(float2 p)
{
    p = p - 289.0 * floor(p / 289.0);
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
}

// How far a point is from the nearest and the second-nearest of a field of scattered points, one to a cell. Foam
// gathers along the borders between them, where the two are nearly equal, which gives it its web of streaks.
float2 Cells(float2 p)
{
    float2 cell = floor(p);
    float2 inside = frac(p);
    float nearest = 8.0;
    float second = 8.0;

    [unroll]
    for (int y = -1; y <= 1; y++)
    {
        [unroll]
        for (int x = -1; x <= 1; x++)
        {
            float2 offset = float2(x, y);
            float2 seed = float2(Hash(cell + offset), Hash(cell + offset + 17.0));
            float2 to = offset + seed - inside;
            float d = dot(to, to);

            if (d < nearest)
            {
                second = nearest;
                nearest = d;
            }
            else if (d < second)
            {
                second = d;
            }
        }
    }

    return sqrt(float2(nearest, second));
}

// Rough foam, for breaking waves, the wash on the shore and wakes, drawn as real whitewater ages: solid when fresh,
// then a net of foam strands around holes that open and widen as it fades, strands bursting so neighboring holes run
// together, until only broken threads are left. Larger patches run ahead of or behind the average, so the mat is
// thicker in places and thinner in others. Where the pixel grows too large to draw the net, its average shows instead.
// Also gives the foam's thickness (0 at the edge of a strand, 1 at the middle of a fresh mat, with a little grain of
// bubbles), its age (0 fresh, 1 old) and how much of the net is drawn rather than averaged.
float Churn(float2 center, float amount, float streaks, float pixel, out float height, out float age, out float drawn)
{
    float net = max(_LS_Lace.x, 0.02);
    float2 at = center;
    // In a gale the wind blows the foam into streaks along itself: the pattern is drawn out along the wind.
    float2 wind = lerp(_GlobalWind1.xz, _GlobalWind2.xz, _GlobalWindAlpha);
    float2 along = length(wind) > 1e-4 ? normalize(wind) : float2(0, 1);
    float2 across = float2(-along.y, along.x);
    at = along * dot(at, along) * lerp(1.0, 0.25, streaks) + across * dot(at, across);

    float2 patchAt = at / max(_LS_Lace.y, 0.1);
    float patch = Noise(patchAt) * 0.6 + Noise(patchAt * 2.3 + 4.1) * 0.4;
    float local = saturate(amount + (patch - 0.5) * 0.55);
    // The net stops thinning once it is down to its last threads; from there it fades out as a whole, each pixel into
    // the water's color, as it also fades in. Its strands' edges are soft for the same reason: a pixel at an edge
    // dims as the edge passes rather than blinking out.
    float form = max(local, 0.3);
    float opacity = smoothstep(0.0, 0.3, local);

    float2 p = at / net;
    p += (float2(Noise(p * 0.45 + 1.3), Noise(p * 0.45 + 8.9)) - 0.5) * 0.9;
    float2 cells = Cells(p);
    float width = 0.04 + 1.1 * pow(form, 1.6);
    float strands = 1.0 - smoothstep(width - 0.14, width + 0.14, cells.y - cells.x);

    float2 big = at / (net * max(_LS_Lace.z, 1.0));
    big += (float2(Noise(big * 0.5 + 5.5), Noise(big * 0.5 - 2.2)) - 0.5) * 0.8 + 40.0;
    float2 bigCells = Cells(big);
    float bigWidth = 0.1 + 1.6 * pow(form, 1.3);
    float burst = 1.0 - smoothstep(bigWidth - 0.16, bigWidth + 0.16, bigCells.y - bigCells.x + (Noise(big * 1.7) - 0.5) * 0.3);
    burst = max(burst, smoothstep(0.55, 0.8, local));
    float threads = smoothstep(0.15, 0.55, Noise(p * 0.7 + 21.0) + form * 0.6);
    float shade = 0.8 + 0.2 * Noise(p * 1.9 + 3.3);
    float solid = smoothstep(0.82, 0.95, local);
    float lace = max(strands * threads * burst, solid) * shade;

    // A strand is thickest along its middle and thins to its edges. A solid mat is a crowd of soft cushions, sagging
    // where its holes will later open, and thickest where it is freshest.
    float middle = saturate(1.0 - (cells.y - cells.x) / max(width + 0.06, 0.02));
    float cushion = saturate(1.0 - (cells.y - cells.x) * 1.6);
    float grain = (Hash(center * 31.7 + 5.3) - 0.5) * 2.0;
    float shaped = lerp(0.35 + 0.65 * middle * middle, (0.55 + 0.45 * cushion) * (0.7 + 0.3 * local), solid);
    height = saturate(lace * shaped * (0.75 + 0.25 * shade) + grain * _LS_FoamShape.w * lace);
    age = 1.0 - local;

    // The net's share of the surface for this age, measured from the pattern itself.
    float average = 0.9 * smoothstep(0.05, 0.75, local);
    float blur = smoothstep(0.25, 0.5, pixel / net);
    drawn = 1.0 - blur;
    height = lerp(height, average * 0.6, blur);
    return lerp(lace, average, blur) * opacity * smoothstep(0.0, 0.12, amount);
}

// Calm foam, for ponds, quiet shores and around things standing in the water: a thin line along the edge, softly
// broken here and there.
float Calm(float2 center, float edge)
{
    float breaks = Noise(center / 0.6);
    return edge * smoothstep(0.25, 0.55, breaks + edge * 0.35);
}

// What the sea floor carries at a point (red: the height from the game's sea level; green: how open the water is;
// blue: the share of the waves left at the shore), and how much it counts there: 1 well inside the area the mod keeps,
// fading to 0 at its edge and outside it. Must match SeaFloor.Sample in the mod.
float4 SeaFloorRead(float2 xz, out float weight)
{
    float size = _LS_GroundArea.z;
    float2 at = xz - _LS_GroundArea.xy;
    float inside = min(min(at.x, size - 1.0 - at.x), min(at.y, size - 1.0 - at.y));
    weight = size > 0.0 ? saturate(inside / max(_LS_GroundEdge, 1e-3)) : 0.0;
    float2 uv = (at + 0.5) / max(size, 1.0);
    return size > 0.0 ? tex2Dlod(_LS_Ground, float4(uv, 0, 0)) : float4(-1000.0, 1.0, 1.0, 0.0);
}

// The sea floor's height under a point, and how much it counts there.
float SeaFloorAt(float2 xz, out float weight)
{
    return SeaFloorRead(xz, weight).r + _LS_GroundArea.w;
}

// The ground's height as the game's terrain mesh draws it rather than smoothed: its triangles split each meter square
// from the corner along x to the corner along z, so the swash lies on the sand that is drawn. Must match
// SeaFloor.GroundAt in the mod.
float GroundAt(float2 xz)
{
    float size = max(_LS_GroundArea.z, 1.0);
    float2 at = xz - _LS_GroundArea.xy;
    float2 cell = floor(at);
    float2 f = at - cell;
    float2 uv = (cell + 0.5) / size;
    float texel = 1.0 / size;
    float h00 = tex2Dlod(_LS_Ground, float4(uv, 0, 0)).r;
    float h10 = tex2Dlod(_LS_Ground, float4(uv + float2(texel, 0.0), 0, 0)).r;
    float h01 = tex2Dlod(_LS_Ground, float4(uv + float2(0.0, texel), 0, 0)).r;
    float h11 = tex2Dlod(_LS_Ground, float4(uv + float2(texel, texel), 0, 0)).r;
    float h = f.x + f.y <= 1.0 ? h00 + (h10 - h00) * f.x + (h01 - h00) * f.y : h11 + (h01 - h11) * (1.0 - f.x) + (h10 - h11) * (1.0 - f.y);
    return h + _LS_GroundArea.w;
}

// How open the water at a point is to the ocean; open sea where it is not known.
float SeaOpenAt(float2 xz)
{
    float weight;
    return SeaFloorRead(xz, weight).g;
}

// Meters across from a point of the water to where it meets the land, from the water over the ground there and how
// steeply the ground rises; far out where the bottom lies flat, so a shallow pond is not all edge.
float ShoreDistance(float2 xz, float over)
{
    float weight;
    float slopeX = SeaFloorAt(xz + float2(0.5, 0), weight) - SeaFloorAt(xz - float2(0.5, 0), weight);
    float slopeZ = SeaFloorAt(xz + float2(0, 0.5), weight) - SeaFloorAt(xz - float2(0, 0.5), weight);
    return max(over, 0.0) / max(length(float2(slopeX, slopeZ)), 0.02);
}

// The swash at a point of the sea's shores: each crest of the tallest waves that faces the shore breaks at the surf's
// outer edge, runs in and up the sand, slowing as it climbs, then drains back down, faster as it goes. Heights are
// meters over the still water, measured straight up, so the water's edge follows the shape of the shore. Must match
// Waves.SwashAt in the mod.
struct SwashState
{
    // The ground's height over the still water (below it under water), that height as the swash's edge meets it, warbled
    // so the edge runs unevenly, how steeply it rises, and the way inland.
    float ground;
    float above;
    float steep;
    float2 inland;
    // How heavy the waves reaching the shore are, and how squarely they face it.
    float heavy;
    float crashes;
    // How high the water runs up, how deep the surf starts, and how far below the still water the backwash drains.
    float runUp;
    float surf;
    float backwash;
    // Seconds per wave, the share of the wave's cycle (0 as it starts in from the surf's edge), and the height of the
    // water's leading edge now.
    float period;
    float cycle;
    float front;
};

SwashState SwashAt(float2 xz)
{
    SwashState s = (SwashState)0;
    float weight;
    float4 ground = SeaFloorRead(xz, weight);
    float slopeWeight;
    float slopeX = SeaFloorAt(xz + float2(0.5, 0), slopeWeight) - SeaFloorAt(xz - float2(0.5, 0), slopeWeight);
    float slopeZ = SeaFloorAt(xz + float2(0, 0.5), slopeWeight) - SeaFloorAt(xz - float2(0, 0.5), slopeWeight);
    s.steep = max(length(float2(slopeX, slopeZ)), 0.02);
    s.inland = float2(slopeX, slopeZ) / s.steep;
    s.ground = GroundAt(xz) - _LS_SeaLevel;
    s.above = s.ground;
    s.front = -1.0;
    int tallest = (int)_LS_Sea.x;

    if (tallest < 0 || tallest >= (int)_LS_WaveCount)
    {
        return s;
    }

    float4 run = _LS_WaveRuns[tallest];
    // A wave running along the shore, as on a river, mostly glides past it; every sea shore still gets some swash, and
    // still water none.
    float facing = smoothstep(_LS_ShoreWaves.x, max(_LS_ShoreWaves.y, _LS_ShoreWaves.x + 0.01), dot(run.xy, s.inland));
    s.crashes = lerp(_LS_ShoreWaves.z, 1.0, facing) * smoothstep(0.05, 0.25, ground.g) * saturate(_UseGlobalWind) * weight;
    // As big as the waves reaching the shore from the open sea.
    float height = _LS_Sea.y * ground.b * ground.g;
    s.heavy = smoothstep(0.1, max(_LS_SurfCalm.z, 0.2), height);
    s.runUp = min(lerp(_LS_Swash.x, _LS_Swash.y, s.heavy), s.steep * lerp(_LS_Swash.z, _LS_Swash.w, s.heavy)) * s.crashes;
    s.surf = lerp(_LS_SurfCalm.x, _LS_Wash.w, s.heavy) * s.steep * s.crashes;
    s.backwash = s.runUp * _LS_SwashCycle.y;
    s.period = 6.2831853 / max(run.w, 1e-3);
    // Every stretch of shore starts its run together, so nothing sweeps along it.
    float turn = run.w * _WaterTime;
    s.cycle = frac(turn / 6.2831853);
    float rising = clamp(_LS_SwashCycle.x, 0.05, 0.95);

    if (s.cycle < rising)
    {
        float u = 1.0 - s.cycle / rising;
        s.front = -s.surf + (s.runUp + s.surf) * (1.0 - u * u);
    }
    else
    {
        float v = (s.cycle - rising) / (1.0 - rising);
        s.front = s.runUp - (s.runUp + s.backwash) * v * v;
    }

    // The water's edge never runs evenly: it warbles along the shore in lobes that shift as it moves, a little as it runs
    // in and more as it drains, different for every wave, and still at the turn of the cycle so nothing jumps.
    float crest = floor(turn / 6.2831853);
    float drained = s.cycle < rising ? 0.0 : (s.cycle - rising) / (1.0 - rising);
    float swing = smoothstep(0.0, 0.1, s.cycle) * (1.0 - smoothstep(0.9, 1.0, s.cycle)) * lerp(_LS_SwashEdge.x, 1.0, drained);
    float warble = (Noise(xz / max(_LS_SwashEdge.y, 0.1) + float2(crest * 7.31, crest * 3.17) + s.cycle * 0.8) - 0.5) * 2.0;
    s.above = s.ground - warble * swing * lerp(_LS_SwashEdge.z, _LS_SwashEdge.w, s.heavy) * s.steep * s.crashes;
    return s;
}

// Seconds since the draining water left a point of the shore it had covered, or -1 while it is under water or where
// the swash never reaches.
float SwashUncovered(SwashState s)
{
    if (s.above <= -s.backwash || s.above >= s.runUp || s.front > s.above)
    {
        return -1.0;
    }

    float rising = clamp(_LS_SwashCycle.x, 0.05, 0.95);
    float left = rising + (1.0 - rising) * sqrt(saturate((s.runUp - s.above) / max(s.runUp + s.backwash, 1e-4)));
    float cycle = s.cycle < rising ? s.cycle + 1.0 : s.cycle;
    return max(cycle - left, 0.0) * s.period;
}

// The height of the water's surface over a point with the swash, in meters over the still water, from the waves'
// height there: the swash holds a thin sheet up the sand behind its leading edge, thickening toward the sea where the
// waves take over, and lowers the water below the still level as the backwash drains. Past the leading edge it lies
// level with it, under the sand. Sand the backwash has just left keeps a film for a moment. Where no wave faces the
// shore the waves alone stand. Must match Waves.Blend in the mod.
float SwashSurface(SwashState s, float waves)
{
    float edge = max(s.front, -s.backwash);
    float active = saturate((s.runUp + s.surf) / 0.02);
    float low = min(edge, 0.0);
    // The waves give way to the swash toward the water's edge.
    float holds = smoothstep(low - (s.runUp + s.surf + 0.05), low, s.above) * active;
    // The still water, drawn down toward the edge while the backwash drains below it.
    float level = low * smoothstep(low - max(s.backwash * 2.0, 0.02), low, s.above);
    // Behind the edge a thin sheet over the ground, thinning to nothing at it, so the water never humps up by the shore.
    float sheet = lerp(_LS_SwashSheet.x, _LS_SwashSheet.y, s.heavy);
    // At the edge the sheet keeps a small lip and just past it the surface lies only a little under the sand, so between
    // the water's corners the edge falls where it is worked out; farther up it sinks away to lie level under the sand.
    float rise = s.above < edge
        ? max(level, s.ground + max(sheet * saturate((edge - s.above) / max(sheet, 1e-3)), _LS_SwashLip.x))
        : min(s.ground - min(s.above - edge, _LS_SwashLip.y), edge + 0.25);
    float since = SwashUncovered(s);

    if (since >= 0.0 && since < _LS_SwashBeach.x)
    {
        rise = max(rise, s.ground + _LS_SwashBeach.z);
    }

    return waves * (1.0 - holds) + rise * active;
}

// The foam the swash carries at a point, and how fresh it is: the broken wave's white as it starts in, a thin line at
// its edge as it runs up the shore with a tail of lace blending out behind it, which fades away as the water turns back;
// a thin band at the receding edge, and the foam it leaves stranded on the sand, which fizzles fast.
float SwashFoam(SwashState s, float tailSeconds, out float fresh)
{
    fresh = 0.0;

    if (s.surf + s.runUp < 1e-4 || s.above < -s.surf)
    {
        return 0.0;
    }

    float rising = clamp(_LS_SwashCycle.x, 0.05, 0.95);
    float coveredAt = rising * (1.0 - sqrt(saturate(1.0 - (s.above + s.surf) / max(s.runUp + s.surf, 1e-4))));
    float age = s.cycle - coveredAt;
    age = age < 0.0 ? age + 1.0 : age;
    float lace = _LS_Wash.y * exp(-age * s.period / max(tailSeconds, 0.05));
    bool water = s.front > s.above || s.above <= -s.backwash;

    if (water && s.cycle < rising)
    {
        float band = lerp(_LS_SwashFoam.x, _LS_SwashFoam.y, s.cycle / rising);
        fresh = 1.0 - smoothstep(band * 0.3, max(band, 1e-3), age);
        return lerp(lace, 1.0, fresh);
    }

    float drained = saturate((s.cycle - rising) / (1.0 - rising));

    if (water)
    {
        float width = lerp(_LS_SwashFoam.z, lerp(_LS_SwashFoam.z, _LS_SwashFoam.w, s.heavy), drained) * s.steep;
        float behind = s.front - s.above;
        float edge = (1.0 - smoothstep(width * 0.5, max(width, 1e-4), behind)) * lerp(0.6, 0.4, drained) * step(0.0, behind);
        return max(edge, lace * (1.0 - smoothstep(0.0, 0.5, drained)));
    }

    float since = SwashUncovered(s);

    if (since < 0.0)
    {
        return 0.0;
    }

    float leftAt = sqrt(saturate((s.runUp - s.above) / max(s.runUp + s.backwash, 1e-4)));
    return lerp(0.75, 0.5, leftAt) * exp(-since / max(_LS_SwashBeach.y, 0.05));
}

// The wakes at a point: the ripples' height in meters, and how churned the trail is; nothing where none is kept.
float2 WakeAt(float2 xz)
{
    float size = _LS_WakeArea.z;

    if (size <= 0.0)
    {
        return 0.0;
    }

    float2 uv = (xz - _LS_WakeArea.xy) / size + 0.5 / max(_LS_WakeArea.w, 1.0);

    if (any(uv < 0.0) || any(uv > 1.0))
    {
        return 0.0;
    }

    float2 wake = tex2Dlod(_LS_Wakes, float4(uv, 0, 0)).rg;
    return float2((wake.r * 2.0 - 1.0) * _LS_WakeRange, wake.g);
}

// The tile's four corner depths, as the game blends them; far tiles count as deep.
float DepthShare(float2 uv)
{
    float low = lerp(_depth[3], _depth[2], uv.x);
    float high = lerp(_depth[0], _depth[1], uv.x);
    return _IsLod > 0.5 ? 1.0 : lerp(low, high, uv.y);
}

// The game's Deep North wave fade (WorldGenerator.DeepNorthWaveFade), taking its border from the material.
float BigShare(float2 xz)
{
    float angle = sin(atan2(xz.x, xz.y) * 20.0);
    float length2 = length(float2(xz.x, xz.y + _AshlandsYOffset));
    return 1.0 - saturate((length2 - (_AshlandsDistance + angle * 100.0)) / 200.0);
}

// How far into the Ashlands' sea a point is, from 0 to 1 over 25 m past its border.
float AshlandsShare(float2 xz)
{
    float2 from = float2(xz.x, xz.y - _AshlandsYOffset);
    float angle = sin(atan2(from.x, from.y) * 20.0);
    return saturate((length(from) - (_AshlandsDistance - 12.5 + angle * 100.0)) * 0.04);
}

// One of the values that place the sun's shadow map, by the order LivingSeaSunShadowData.shader writes them.
float4 SunShadowDatum(int index)
{
    return tex2Dlod(_LS_SunShadowData, float4((index + 0.5) / 32.0, 0.5, 0, 0));
}

// Whether a point of the copied shadow map lets the sun through to a depth in the light's view.
float SunReaches(float2 uv, float depth)
{
    float caster = tex2Dlod(_LS_SunShadowMap, float4(uv, 0, 0)).r;
#if defined(UNITY_REVERSED_Z)
    return depth >= caster ? 1.0 : 0.0;
#else
    return depth <= caster ? 1.0 : 0.0;
#endif
}

// How much of the sun reaches a point, as Unity's shadow collector works it out (Internal-ScreenSpaceShadows:
// the cascade by split spheres or by view depth, the shadow strength, the fade toward the shadow distance), with a
// blend of the four nearest texels for soft edges. Fully lit when the sun cast no shadows this frame.
float SunShadow(float3 worldPos)
{
    if (_LS_SunShadowSize < 1.0 || abs(SunShadowDatum(26).x - _LS_FrameStamp) > 0.5)
    {
        return 1.0;
    }

    float4 at = float4(worldPos, 1.0);
    float eye = -UnityWorldToViewPos(worldPos).z;
    float4 weights;

    if (_LS_ShadowCascades < 1.5)
    {
        weights = float4(1, 0, 0, 0);
    }
    else if (_LS_ShadowSpheres > 0.5)
    {
        float3 from0 = worldPos - SunShadowDatum(16).xyz;
        float3 from1 = worldPos - SunShadowDatum(17).xyz;
        float3 from2 = worldPos - SunShadowDatum(18).xyz;
        float3 from3 = worldPos - SunShadowDatum(19).xyz;
        float4 distances = float4(dot(from0, from0), dot(from1, from1), dot(from2, from2), dot(from3, from3));
        weights = float4(distances < SunShadowDatum(20));
        weights.yzw = saturate(weights.yzw - weights.xyz);
    }
    else
    {
        weights = float4(eye >= SunShadowDatum(21)) * float4(eye < SunShadowDatum(22));
    }

    float4 data = SunShadowDatum(23);
    float4 fadeCenter = SunShadowDatum(24);
    float fade = saturate(lerp(eye, distance(worldPos, fadeCenter.xyz), fadeCenter.w) * data.z + data.w);

    if (dot(weights, float4(1, 1, 1, 1)) < 0.5)
    {
        return 1.0;
    }

    // The weights pick exactly one cascade; only its matrix is read.
    int cascade = (int)round(dot(weights, float4(0, 1, 2, 3)));
    float4x4 toShadow = float4x4(SunShadowDatum(cascade * 4), SunShadowDatum(cascade * 4 + 1), SunShadowDatum(cascade * 4 + 2), SunShadowDatum(cascade * 4 + 3));
    float3 coord = mul(toShadow, at).xyz;

    float texel = 1.0 / _LS_SunShadowSize;
    float2 grid = coord.xy * _LS_SunShadowSize - 0.5;
    float2 part = frac(grid);
    float2 first = (floor(grid) + 0.5) * texel;
    float low = lerp(SunReaches(first, coord.z), SunReaches(first + float2(texel, 0), coord.z), part.x);
    float high = lerp(SunReaches(first + float2(0, texel), coord.z), SunReaches(first + float2(texel, texel), coord.z), part.x);
    float reaches = lerp(low, high, part.y);

    return saturate(lerp(data.r, 1.0, reaches) + fade);
}

// Must match Waves.Displace and Waves.Taper in the mod.
// How strongly the waves count at a point: near the camera, where the sea floor is known, wherever the water takes the
// world's wind, since the floor and the water's depth shape them there; farther off, by the game's depths at the tile's
// corners, which sees only four points of each tile.
float WaveShare(float weight, float depth, float wind)
{
    return lerp(depth, wind, weight);
}

// The waves' movement of the surface at a point. No wave stands taller than the water under it allows: past 0.78 of the
// depth it breaks (McCowan), so all are held to that together, and the share held back is how hard they break there.
// Must match Waves.Displace in the mod.
void Gerstner(float2 p, float time, float depth, float wind, float big, out float3 move, out float3 normal, out float pinch, out float breaking)
{
    move = 0;
    float3 tilt = 0;
    int count = (int)_LS_WaveCount;
    float weight;
    float4 seaFloor = SeaFloorRead(p, weight);
    float water = _LS_SeaLevel - (seaFloor.r + _LS_GroundArea.w);
    float keep = seaFloor.b;
    float counts = WaveShare(weight, depth, wind);
    float total = 0.0;

    [loop]
    for (int i = 0; i < 24; i++)
    {
        if (i >= count)
        {
            break;
        }

        float shore = saturate(water / _LS_WaveShores[i]);
        shore = shore * shore * (3.0 - 2.0 * shore);
        total += counts * (_LS_WaveShapes[i].w > 0.5 ? big : 1.0) * (1.0 - weight + weight * (keep + (1.0 - keep) * shore)) * _LS_WaveShapes[i].x;
    }

    float allowed = _LS_Breakers.x * 0.5 * max(water, 0.0);
    float held = lerp(1.0, saturate(allowed / max(total, 1e-4)), weight);
    breaking = 1.0 - held;

    [loop]
    for (int j = 0; j < 24; j++)
    {
        if (j >= count)
        {
            break;
        }

        float4 run = _LS_WaveRuns[j];
        float4 shape = _LS_WaveShapes[j];
        float shore = saturate(water / _LS_WaveShores[j]);
        shore = shore * shore * (3.0 - 2.0 * shore);
        float share = counts * (shape.w > 0.5 ? big : 1.0) * (1.0 - weight + weight * (keep + (1.0 - keep) * shore)) * held;
        float angle = run.z * (run.x * p.x + run.y * p.y) - run.w * time + shape.z;
        float s, c;
        sincos(angle, s, c);

        move.x += share * shape.y * run.x * c;
        move.z += share * shape.y * run.y * c;
        move.y += share * shape.x * s;

        float lean = run.z * share * shape.x * c;
        tilt.x += run.x * lean;
        tilt.z += run.y * lean;
        tilt.y += run.z * share * shape.y * s;
    }

    normal = normalize(float3(-tilt.x, 1.0 - tilt.y, -tilt.z));
    pinch = tilt.y;
}

// Moves the water's mesh with the waves; with tessellation it runs on every new point as well.
void LivingSeaWaves(inout appdata_full v)
{
    float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
    float wind = saturate(_UseGlobalWind);
    float depth = DepthShare(v.texcoord.xy) * wind;
    float3 move, normal;
    float pinch, breaking;

    Gerstner(world.xz, _WaterTime, depth, wind, BigShare(world.xz), move, normal, pinch, breaking);
    float weight;
    SeaFloorRead(world.xz, weight);
    float waves = move.y;

    // The swash holds the water up the sand behind its leading edge and below the still water as it drains; near the
    // camera only, as far off the ground's coarser mesh could show the surface lying under the sand.
    SwashState swash = SwashAt(world.xz);
    move.y = lerp(SwashSurface(swash, waves), waves, smoothstep(80.0, 120.0, length(world - _WorldSpaceCameraPos)));

    world += move;
    v.vertex.xyz = mul(unity_WorldToObject, float4(world, 1.0)).xyz;
    v.normal = normalize(mul(normal, (float3x3)unity_ObjectToWorld));
    float3 tangent = normalize(float3(1, 0, 0) - normal * normal.x);
    v.tangent = float4(normalize(mul((float3x3)unity_WorldToObject, tangent)), 1.0);
    // r: nothing; g: how high the waves stand; b: how strongly they count here; a: the game's depth at the tile.
    v.color = float4(0.0, saturate(waves * 0.125 + 0.5), WaveShare(weight, depth, wind), depth);
}

float4 LivingSeaTessellation(appdata_full v0, appdata_full v1, appdata_full v2)
{
    return UnityDistanceBasedTess(v0.vertex, v1.vertex, v2.vertex, 10.0, 150.0, _Tess);
}

// The far plane stops at the world's edge.
void ClipLod(float3 worldPos)
{
    clip(_IsLod > 0.5 && length(worldPos.xz) > _WaterEdge ? -1.0 : 1.0);
}

// The pixel the surface's small detail is drawn on: square on the world, larger with each doubling of the distance.
float2 PixelCenter(float3 worldPos, out float size)
{
    float distance = length(worldPos - _WorldSpaceCameraPos);
    float first = max(_LS_PixelDistance, 1.0);
    size = max(_LS_Pixel, 0.01) * exp2(floor(log2(max(distance / first, 1.0))));
    return (floor(worldPos.xz / size) + 0.5) * size;
}

// The fine detail's tilt at a point, in the surface's own space, from the moving slope field the mod sends.
float3 Detail(float2 at, out float ruffle)
{
    // Smooth fields over meters, turned off the world's axes so the lattice under them never lines up with anything.
    const float2x2 turn = float2x2(0.8, -0.6, 0.6, 0.8);
    float2 gustAt = mul(turn, at) * _LS_Gusts.x + _LS_Drift.xy;
    float gust = Noise(gustAt) * 0.65 + Noise(mul(turn, gustAt) * 2.3 + 17.1) * 0.35;
    // Outside heavy weather the sea shows a calm share of its ripples, varying gently from patch to patch so it is
    // never quite uniform. The rough look comes in only toward a gale: all of the ripples, with darker patches
    // ruffled by gusts over them.
    float wind = saturate(lerp(_GlobalWind1.w, _GlobalWind2.w, _GlobalWindAlpha));
    float rough = smoothstep(_LS_Roughness.x, _LS_Roughness.y, wind);
    float gentle = 1.0 - _LS_Roughness.w * (1.0 - smoothstep(0.35, 0.65, gust));
    ruffle = rough * smoothstep(0.38, 0.62, gust);
    float patch = lerp(_LS_Roughness.z * gentle, 1.0, rough) * lerp(1.0, 1.3, ruffle);
    // Ponds and lakes lie glassy in a light wind and ripple as it rises, but never as much as the sea: the wind has
    // little open water to build their ripples over.
    float still = 1.0 - saturate(_UseGlobalWind);
    patch *= lerp(1.0, lerp(_LS_Still.x, _LS_Still.w, smoothstep(_LS_Still.y, _LS_Still.z, wind)), still);

    // Two copies of the square, shifted by whole texels so both stay on the same pixel grid, blended over meters so
    // its repeat every few meters does not show; the blend keeps the roughness the same.
    float2 uv = at * _LS_DetailArea.x;
    float blend = smoothstep(0.3, 0.7, Noise(mul(turn, at) / 9.0 + 3.7));
    float2 first = tex2D(_LS_Detail, uv).rg;
    float2 second = tex2D(_LS_Detail, uv + float2(53.0, 89.0) / max(_LS_DetailArea.y, 1.0)).rg;
    float2 slope = (first * (1.0 - blend) + second * blend) / sqrt((1.0 - blend) * (1.0 - blend) + blend * blend);

    slope *= patch;
    return normalize(float3(-slope.x, slope.y, 1.0));
}

// Screen position for the grabbed background, which Direct3D keeps the other way up when drawing to the screen.
float2 GrabUV(float4 screenPos)
{
    float2 uv = screenPos.xy / screenPos.w;
#if UNITY_UV_STARTS_AT_TOP
    if (_ProjectionParams.x > 0)
    {
        uv.y = 1.0 - uv.y;
    }
#endif
    return uv;
}

// How far a screen position lies inside the screen's edges, so what is found near them fades rather than cut off.
float ScreenEdge(float2 uv)
{
    return saturate(min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y)) / 0.06);
}

// What the camera sees along a ray reflected off the water, and how much of it was found (0 where the ray leaves the
// screen or is hidden behind something, so the sky probe stands in). The ray is stepped across the depth of what is
// already drawn (the land, rocks, trees), each step longer than the last so the far shores are reached; where it
// passes behind something the crossing is narrowed down and counts only if it truly meets that surface. A ray that
// meets nothing shows what the camera sees far along it, where that is sky, so the sky and clouds are mirrored too.
float3 ScreenReflection(float3 from, float3 dir, out float found)
{
    found = 0.0;
    int steps = (int)_LS_Reflect.x;

    if (steps < 1 || dir.y <= 0.0)
    {
        return 0;
    }

    float t = max(_LS_Reflect.w, 0.01);
    float before = 0.0;

    [loop]
    for (int i = 0; i < 64; i++)
    {
        if (i >= steps)
        {
            break;
        }

        float4 clip = mul(UNITY_MATRIX_VP, float4(from + dir * t, 1.0));

        if (clip.w <= 0.0)
        {
            break;
        }

        float2 uv = ComputeScreenPos(clip).xy / clip.w;

        if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
        {
            return 0;
        }

        float sceneEye = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0)));

        if (clip.w > sceneEye)
        {
            float lo = before;
            float hi = t;

            [loop]
            for (int j = 0; j < 8; j++)
            {
                if (j >= (int)_LS_Reflect.y)
                {
                    break;
                }

                float mid = (lo + hi) * 0.5;
                float4 midClip = mul(UNITY_MATRIX_VP, float4(from + dir * mid, 1.0));
                float2 midUV = ComputeScreenPos(midClip).xy / midClip.w;
                float midScene = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(midUV, 0, 0)));
                hi = midClip.w > midScene ? mid : hi;
                lo = midClip.w > midScene ? lo : mid;
            }

            float4 hitClip = mul(UNITY_MATRIX_VP, float4(from + dir * hi, 1.0));
            float4 hitScreen = ComputeScreenPos(hitClip);
            float2 hitUV = hitScreen.xy / hitScreen.w;
            float hitScene = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(hitUV, 0, 0)));

            if (hitClip.w - hitScene > max(0.5, (hi - lo) * 2.0 + hi * 0.02))
            {
                return 0;
            }

            if (tex2Dlod(_LS_PlayerMask, float4(hitUV, 0, 0)).r > 0.5)
            {
                return 0;
            }

            found = ScreenEdge(hitUV);
            return tex2Dlod(_BackgroundTex, float4(GrabUV(hitScreen), 0, 0)).rgb;
        }

        before = t;
        t *= max(_LS_Reflect.z, 1.01);
    }

    float4 away = mul(UNITY_MATRIX_VP, float4(dir, 0.0));

    if (away.w <= 0.0)
    {
        return 0;
    }

    float4 awayScreen = ComputeScreenPos(away);
    float2 awayUV = awayScreen.xy / awayScreen.w;

    if (awayUV.x < 0.0 || awayUV.x > 1.0 || awayUV.y < 0.0 || awayUV.y > 1.0
        || Linear01Depth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(awayUV, 0, 0))) < 0.999)
    {
        return 0;
    }

    found = ScreenEdge(awayUV);
    return tex2Dlod(_BackgroundTex, float4(GrabUV(awayScreen), 0, 0)).rgb;
}

// Meters of water straight down from the surface to whatever the camera sees through it at a screen position.
float StraightDown(float3 worldPos, float surfaceEye, float2 screenUV, out float sceneEye)
{
    sceneEye = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, screenUV));
    float3 ray = worldPos - _WorldSpaceCameraPos;
    float3 scene = _WorldSpaceCameraPos + ray * (sceneEye / max(surfaceEye, 1e-4));
    return worldPos.y - scene.y;
}

// Where a wave train is in its cycle at a point: which of its crests last passed, the seconds since it did (returned),
// and the seconds until the next one arrives.
float CrestTiming(int index, float2 xz, out float crestNumber, out float until)
{
    float4 run = _LS_WaveRuns[index];
    float angle = run.z * dot(run.xy, xz) - run.w * _WaterTime + _LS_WaveShapes[index].z;
    float behind = 1.5707963 - angle;
    crestNumber = floor(behind / 6.2831853);
    float speed = max(run.w, 1e-3);
    float since = (behind - crestNumber * 6.2831853) / speed;
    until = 6.2831853 / speed - since;
    return since;
}

// A wind wave train and its neighbors at a point now (the waves at least a third its length running the same way)
// taken together as one wave, as the eye sees its crests: returns its angle in the cycle, the train's own bent to where
// their combined crests lie, so the crests curve and bend with the sea and nearby crests merge into one rather than
// running straight; also how far their combined crest there stands above the train's own height, in the spread of the
// neighbors. Short chop riding on the crests and waves crossing them do not shape them and are left out.
float LongWave(int train, float2 at, float depth, out float rise)
{
    float weight;
    float4 seaFloor = SeaFloorRead(at, weight);
    float water = _LS_SeaLevel - (seaFloor.r + _LS_GroundArea.w);
    float keep = seaFloor.b;
    float big = BigShare(at);
    float4 ownRun = _LS_WaveRuns[train];
    float ownAngle = ownRun.z * dot(ownRun.xy, at) - ownRun.w * _WaterTime + _LS_WaveShapes[train].z;
    float own = 0.0;
    float along = 0.0;
    float aside = 0.0;
    float spread = 0.0;
    int count = (int)_LS_WaveCount;

    [loop]
    for (int i = 0; i < 24; i++)
    {
        if (i >= count)
        {
            break;
        }

        float4 run = _LS_WaveRuns[i];
        float4 shape = _LS_WaveShapes[i];

        float with = smoothstep(_LS_Crests.y, max(_LS_Crests.z, _LS_Crests.y + 0.01), dot(run.xy, ownRun.xy));

        if (run.z <= ownRun.z * 3.0 && (i == train || with > 0.0))
        {
            float shore = saturate(water / _LS_WaveShores[i]);
            shore = shore * shore * (3.0 - 2.0 * shore);
            float height = (i == train ? 1.0 : with) * shape.x * depth * (shape.w > 0.5 ? big : 1.0) * (1.0 - weight + weight * (keep + (1.0 - keep) * shore));
            // Each wave's place in its cycle against the train's, so the sum keeps the train's cycle and only bends it.
            float s, c;
            sincos(run.z * dot(run.xy, at) - run.w * _WaterTime + shape.z - ownAngle, s, c);
            along += height * c;
            aside += height * s;
            own = i == train ? height : own;
            spread += i == train ? 0.0 : height * height * 0.5;
        }
    }

    rise = (sqrt(along * along + aside * aside) - own) / max(sqrt(spread), 1e-3);
    // Kept within a quarter cycle of the train's own, so where the other waves outweigh it the crests bend smoothly
    // instead of jumping a whole cycle.
    return ownAngle + atan2(aside, max(along, own * 0.25));
}

// How much of a whitecap the crest of a wind wave train carries at a point: it breaks along the head of the crest,
// where it stands tallest, for the given share of the crests' length, and fades toward the crest's lower ends.
float WhitecapHead(float rise, float share)
{
    // The height a crest's head must reach for that share of crests to break, for heights spread as a bell curve
    // (a close approximation of its inverse).
    float s = clamp(share, 1e-4, 0.5);
    float level = log((1.0 - s) / s) / 1.702;
    return smoothstep(level, level + max(_LS_Caps.w, 0.05), rise);
}

// One layer of the pockets of light foam scattered over the open sea, at most one pocket to each place of a grid so they
// never crowd, more of them and a little larger the heavier the weather: a soft-edged patch of wispy streaks, drawn out
// a way of its own (never the wind's), whose wisps slowly turn about. Each forms and fades over its life. Returns how
// dense it is at a pixel, 0 to 1.
float SeaFoamPocket(float2 at, float energy, float layer)
{
    float spacing = max(_LS_SeaFoamShape.x, 1.0);
    at += layer * spacing * float2(0.5, 0.37);
    float2 cell = floor(at / spacing);
    float lived = _LS_SeaFoamFlow.z / max(_LS_SeaFoam.w, 1.0) + Hash(cell * 0.913 + 7.1 + layer * 3.1);
    float cycle = floor(lived);
    float life = lived - cycle;
    float2 key = cell + cycle * float2(17.0, 31.0) + layer * float2(53.0, 71.0);

    float holds = step(Hash(key * 1.37 + 2.9), lerp(_LS_SeaFoam.x, _LS_SeaFoam.y, energy));
    float radius = spacing * lerp(0.16, 0.24, Hash(key * 2.11 + 5.3)) * lerp(0.85, 1.3, energy);
    // Kept inside its own place with room for its swirling, so no neighbor is ever needed.
    float2 middle = (cell + 0.5) * spacing + (float2(Hash(key * 3.7 + 1.1), Hash(key * 5.3 + 8.2)) - 0.5) * max(spacing - 3.2 * radius, 0.0);
    float2 off = at - middle;
    float turn = _LS_SeaFoamFlow.z / max(_LS_SeaFoamShape.z, 1.0);
    float2 swirl = float2(Noise(off / radius * 0.9 + key + turn), Noise(off / radius * 0.9 + key * 1.3 + 11.0 - turn)) - 0.5;
    float2 bent = off + swirl * radius * 0.6;
    float shape = smoothstep(0.0, 0.7, 1.0 - length(bent) / radius);
    float angle = Hash(key * 7.7 + 3.3) * 6.2831853;
    float2 way = float2(cos(angle), sin(angle));
    float2 streakAt = float2(dot(bent, way) / (radius * 0.6), dot(bent, float2(-way.y, way.x)) / (radius * 0.25));
    float thread = 1.0 - abs(Noise(streakAt + key * 0.7) * 2.0 - 1.0);
    float fine = Noise(bent / 0.45 + key);
    float wisps = smoothstep(0.35, 0.95, thread) * lerp(0.5, 1.0, fine);
    float grows = smoothstep(0.0, 0.3, life) * (1.0 - smoothstep(0.5, 1.0, life));
    return holds * grows * shape * wisps;
}

// Light foam scattered over the open sea, left by earlier breaking: two offset layers of pockets, so they lie scattered
// rather than in rows. They ride the water and are carried only by the waves' own drift, never laid out by the wind.
// Worked out once for each of the surface's pixels, so each pixel fades into and out of the water's color as a whole.
float SeaFoamAt(float2 center, float energy)
{
    float2 at = center - _LS_SeaFoamFlow.xy;
    return saturate(SeaFoamPocket(at, energy, 0.0) + SeaFoamPocket(at, energy, 1.0));
}

void LivingSeaSurface(Input IN, inout SurfaceOutputLivingSea o)
{
    ClipLod(IN.worldPos);

    float distance = length(IN.worldPos - _WorldSpaceCameraPos);
    // Where this bit of water rests when no wave passes. What rides on the water (its fine detail, the foam, which
    // crest it belongs to) is drawn there, so it swings back and forth with each passing wave as the water itself does
    // rather than the waves sliding under it.
    float3 move, restNormal;
    float restPinch, restBreaking;
    Gerstner(IN.worldPos.xz, _WaterTime, IN.color.a, saturate(_UseGlobalWind), BigShare(IN.worldPos.xz), move, restNormal, restPinch, restBreaking);
    float2 rest = IN.worldPos.xz - move.xz;
    float size;
    float2 center = PixelCenter(float3(rest.x, IN.worldPos.y, rest.y), size);
    // The surface's fine detail, one value for each of its pixels, for the light and for what is seen through it.
    float ruffle;
    float3 ripples = Detail(rest, ruffle);

    // The ripples of the wakes tilt the surface as well; their slope from the values either side.
    float wakeStep = _LS_WakeArea.z / max(_LS_WakeArea.w, 1.0);
    float2 wake = WakeAt(IN.worldPos.xz);
    float wakeX = (WakeAt(IN.worldPos.xz + float2(wakeStep, 0)).x - WakeAt(IN.worldPos.xz - float2(wakeStep, 0)).x) / (2.0 * max(wakeStep, 1e-3));
    float wakeZ = (WakeAt(IN.worldPos.xz + float2(0, wakeStep)).x - WakeAt(IN.worldPos.xz - float2(0, wakeStep)).x) / (2.0 * max(wakeStep, 1e-3));
    ripples = normalize(ripples + float3(-wakeX, wakeZ, 0.0));
    o.Normal = ripples;

    float depthShare = IN.color.b;
    // The game's own crest tint: rising over 6 m from 1 m below the water's level.
    float crest = smoothstep(0.0, 1.0, ((IN.color.g - 0.5) * 8.0 + 1.0) / 6.0);

    float2 screenUV = IN.screenPos.xy / IN.screenPos.w;
    float surfaceEye = IN.screenPos.w;
    float sceneEye;
    float under = StraightDown(IN.worldPos, surfaceEye, screenUV, sceneEye);
    // A wave standing above the eye is seen looking up, so what the camera sees behind it (the sky, the land) lies above
    // the water and says nothing of the water there. The water is as deep as it stands over the sea floor, or open
    // sea where the floor is not known; otherwise the wave's top would draw as see-through as the water's edge. The
    // change is spread over the last two degrees below level, where looking straight down means little either, so no
    // line shows across the water at the eye's height.
    float lookingUp = smoothstep(-0.035, 0.0, normalize(IN.worldPos - _WorldSpaceCameraPos).y);
    float columnWeight;
    float column = lerp(1000.0, IN.worldPos.y - SeaFloorAt(IN.worldPos.xz, columnWeight), columnWeight);
    float seen = lerp(under, column, lookingUp);

    // What lies under the water, bent by the surface's tilt unless that would show something in front of the water.
    // The bottom moves sideways by about a quarter of the slope times the water's depth (light turning at the surface),
    // which looks smaller the farther away it is: a fine, quick wavering, not a lens. The material's refraction limit
    // still applies. Looking up there is nothing under the water to see.
    float shift = 0.25 * clamp(seen, 0.0, 3.0) * unity_CameraProjection._m11 * 0.5 / max(surfaceEye, 0.5);
    float2 bend = clamp(ripples.xy * shift, -_RefractionMax, _RefractionMax);
    float bentEye;
    float bentUnder = StraightDown(IN.worldPos, surfaceEye, screenUV + bend, bentEye);

    if (lookingUp > 0.99 || bentEye < surfaceEye)
    {
        bend = 0;
        bentUnder = under;
    }
    bentUnder = lerp(bentUnder, column, lookingUp);

    fixed3 background = tex2D(_BackgroundTex, GrabUV(IN.screenPos) + bend).rgb;

    float ashlands = AshlandsShare(IN.worldPos.xz);
    ashlands = step(Hash(center * 0.37), ashlands);

    fixed3 shallow = lerp(_ColorBottomShallow.rgb, _AshlandsColorBottomShallow.rgb, ashlands);
    fixed3 deep = lerp(_ColorBottom.rgb, _AshlandsColorBottom.rgb, ashlands);
    fixed3 top = lerp(_ColorTop.rgb, _AshlandsColorTop.rgb, ashlands);
    fixed3 surface = lerp(_SurfaceColor.rgb, _AshlandsSurfaceColor.rgb, ashlands);
    fixed4 foamColor = lerp(_FoamColor, _AshlandsFoamColor, ashlands);

    // How much of the color is the water's own rather than what lies under it.
    float fade = sqrt(saturate(max(bentUnder, 0.0) / max(_DepthFade, 1e-3)));
    fixed3 color = lerp(shallow, deep, IN.color.a) * fade;
    color = lerp(color, top * fade, crest * depthShare);

    // Foam, off-white, letting the water show through its gaps and itself, and covering what lies under the water
    // where it lies. Its widths are measured across the water, not down into it, so a gently sloping beach or a
    // shallow pond gets a line at its edge rather than a sheet. By kind:
    // - the calm line: on ponds and quiet shores, along the edge of the ground, taken from the sea floor so plants
    //   lying on the water and land seen through the surface from below make none;
    // - around things standing in the water (rocks, posts, hulls, creatures, players): the same line, taken from what
    //   the camera sees behind the water, but only where that stands up out of it rather than lying flat;
    // - breakers: each crest of the tallest waves breaks where the water under it grows shallower than its height
    //   over the breaker index, within a narrow band along the waterline, and leaves a wash of foam behind it that thins
    //   to lace and fades;
    // - the edge of the wash: on a rough sea, foam piled along the water's edge as it runs up and back;
    // - whitecaps: out at sea, from a gentle breeze up, a share of the crests break along part of their length and
    //   leave foam that fades the same way; in a gale the foam is blown into streaks along the wind;
    // - the churned trail right behind a swimming creature.
    float floorWeight;
    float overFloor = IN.worldPos.y - SeaFloorAt(IN.worldPos.xz, floorWeight);
    float acrossToShore = ShoreDistance(IN.worldPos.xz, overFloor);
    float onWater = floorWeight * step(-0.3, overFloor);
    float rough = _LS_Rough * SeaOpenAt(IN.worldPos.xz) * saturate(_UseGlobalWind);

    float3 sceneAt = _WorldSpaceCameraPos + (IN.worldPos - _WorldSpaceCameraPos) * (sceneEye / max(surfaceEye, 1e-4));
    float3 sceneNormal = normalize(cross(ddy(sceneAt), ddx(sceneAt)));
    float upright = 1.0 - smoothstep(0.55, 0.8, abs(sceneNormal.y));
    // At the outline of something (the rim of a lily pad against the bottom) the neighbors lie on different things and
    // the slope means nothing; no foam there.
    float jump = length(float2(ddx(sceneEye), ddy(sceneEye)));
    float joined = 1.0 - step(0.25 + 0.01 * sceneEye, jump);
    // Only what the water actually touches gets a line: the thing seen must lie within reach of this bit of water, not
    // merely a little lower somewhere far behind it, which is how the thing behind a wave, and anything at all seen
    // level with the eye, would otherwise draw its line on the water in front.
    float gap = length(sceneAt - IN.worldPos);
    float contact = (1.0 - saturate(gap / max(_LS_ContactDepth, 1e-3))) * step(-0.02, under) * upright * joined;

    float shoreLine = (1.0 - smoothstep(0.0, max(_LS_CalmWidth, 1e-3), acrossToShore)) * onWater;
    float calm = Calm(center, max(shoreLine * (1.0 - SeaOpenAt(IN.worldPos.xz) * saturate(_UseGlobalWind)), contact));

    float broken = 0.0;
    float shoreHeavy = 0.0;
    float brokenFresh = 0.0;
    float breaking = 0.0;
    float2 carried = 0.0;
    // Across from the water's edge: from the swash's moving edge where it runs, as the sheet behind it is all thin water.
    float fromEdge = acrossToShore;
    int tallest = (int)_LS_Sea.x;

    if (tallest >= 0 && tallest < (int)_LS_WaveCount)
    {
        float floorCounts;
        float4 seaFloor = SeaFloorRead(IN.worldPos.xz, floorCounts);
        float still = _LS_SeaLevel - (seaFloor.r + _LS_GroundArea.w);
        SwashState swash = SwashAt(rest);

        // Where the waves break: the share of their height the water under them holds back.
        breaking = restBreaking * step(0.0, still) * saturate(_UseGlobalWind);
        shoreHeavy = swash.heavy * swash.crashes;
        // The surf's foam rides the swash, its tail longer for heavy waves.
        broken = SwashFoam(swash, lerp(_LS_SurfCalm.y, _LS_Wash.z, swash.heavy), brokenFresh) * floorCounts;
        // The foam's pattern is carried in and out with the water, by whole pixels so it stays on the grid.
        // Measured from the run-up's reach, which changes smoothly along the shore, so the pattern is not stretched.
        float zone = smoothstep(-1.5 * swash.surf, -0.5 * swash.surf, swash.above) * (1.0 - smoothstep(swash.runUp, swash.runUp + 0.1, swash.above));
        float reach = min(lerp(_LS_Swash.z, _LS_Swash.w, swash.heavy), lerp(_LS_Swash.x, _LS_Swash.y, swash.heavy) / max(swash.steep, 0.05));
        float run = reach * clamp(max(swash.front, -swash.backwash) / max(swash.runUp, 1e-3), -0.5, 1.0) * _LS_SwashCycle.z * zone * swash.crashes;
        carried = round(swash.inland * run / max(size, 1e-4)) * size;
        // Sand the water has just left keeps only a film, which carries stranded foam but not the band.
        float behindEdge = (max(swash.front, -swash.backwash) - swash.above) / swash.steep;
        behindEdge = behindEdge < 0.0 ? 1e3 : behindEdge;
        fromEdge = lerp(acrossToShore, behindEdge, saturate((swash.runUp + swash.surf) / 0.02));
    }

    // Whitecaps follow the wind, not the height of the swell: from a gentle breeze up, short stretches of the wind
    // waves' crests break, whether a stretch breaks drawn once per crest so a whitecap travels with its wave.
    float wind = saturate(lerp(_GlobalWind1.w, _GlobalWind2.w, _GlobalWindAlpha)) * SeaOpenAt(IN.worldPos.xz) * saturate(_UseGlobalWind);
    float capped = 0.0;
    float cappedFresh = 0.0;
    float rush = 0.0;
    // With no wind waves, breaking swell still carries its white water on the tallest train's crests.
    int windTrain = (int)_LS_Caps.x >= 0 ? (int)_LS_Caps.x : (int)_LS_Sea.x;

    if (windTrain >= 0 && windTrain < (int)_LS_WaveCount)
    {
        float4 run = _LS_WaveRuns[windTrain];
        // How much of the sea's crests break grows with the wind's speed to the power 3.41, as measured on real seas
        // (Monahan), from the first scattered whitecaps of a gentle breeze.
        float share = _LS_Breakers.y * pow(saturate(wind), 3.41) * smoothstep(_LS_Caps.y, _LS_Caps.y + 0.1, wind);
        // A breaking crest carries its white foam along with it, the whole length of the crest's head and following its
        // bends. Our waves never roll over, so the solid foam sits forward of the top and hangs a little over the front,
        // fizzling out ahead of it; behind the top a short solid part, then a trail that has fizzled out by the trough.
        // Each part is as wide along the crest as the head that left it.
        float rise;
        float behindAngle = 1.5707963 - LongWave(windTrain, rest, depthShare, rise);
        float crestNumber = floor(behindAngle / 6.2831853);
        float behind = behindAngle / 6.2831853 - crestNumber;
        float ahead = 1.0 - behind;
        float period = 6.2831853 / max(run.w, 1e-3);
        float speed = run.w / max(run.z, 1e-4);
        float front = _LS_Whitecap.x;
        float overhang = max(_LS_Crests.x, front + 0.005);
        float solid = _LS_Whitecap.y;
        // Where the water is too shallow for the waves, every crest breaks along its whole length, and its white water
        // lingers as lace until the next one comes.
        float surf = smoothstep(_LS_Surf.x, _LS_Surf.y, breaking);
        float gone = lerp(max(_LS_Whitecap.w, solid + 0.01), _LS_Surf.z, surf);
        float keeps = depthShare * _LS_Whitecap.z;
        float passedRise, comingRise;
        LongWave(windTrain, rest + run.xy * speed * behind * period, depthShare, passedRise);
        LongWave(windTrain, rest - run.xy * speed * ahead * period, depthShare, comingRise);
        float passed = max(WhitecapHead(passedRise, share), surf) * keeps;
        float coming = max(WhitecapHead(comingRise, share), surf) * keeps;
        float trailing = 1.0 - saturate((behind - solid) / (gone - solid));
        float onFront = 1.0 - saturate((ahead - front) / (overhang - front));
        onFront *= onFront;
        float freshBack = 1.0 - smoothstep(solid, solid + (gone - solid) * 0.25, behind);
        float freshFront = 1.0 - smoothstep(front, front + (overhang - front) * 0.3, ahead);
        capped = max(passed * trailing * trailing * trailing, coming * onFront);
        // Bright foam only at the head's core by the top; down the front and the sides it is the dimmer foam.
        cappedFresh = max(passed * passed * freshBack, coming * coming * freshFront);
        // On the face of a breaking crest, water rushing up toward the top is streaked with thin lines of foam, from the
        // trough ahead to inside the foam hanging over the front. The streaks stay with the water, so the crest runs up
        // through them and they seem to rush up its face.
        float2 streakAt = float2(dot(float2(-run.y, run.x), center) / max(_LS_Rush.y, 0.02), dot(run.xy, center) / max(_LS_Rush.z, 0.1));
        float streak = smoothstep(0.78, 0.86, Noise(streakAt + crestNumber * 1.7));
        float rising = smoothstep(0.5, _LS_Rush.x, ahead) * step(_LS_Rush.x * 0.5, ahead);
        rush = coming * rising * rising * rising * streak * _LS_Rush.w;
    }

    // Along the sea's own shores a band of foam always lies where the water touches the land: thin and light for small
    // waves, wider and solid for heavy ones, like rapids; the surf beyond it reaches out and lasts by the waves' size.
    float seaShore = SeaOpenAt(IN.worldPos.xz) * saturate(_UseGlobalWind);
    // A thin band at the water's edge; where the swash runs, its own foam carries the heavier surf.
    float swashWidth = _LS_CalmWidth * (0.8 + 0.4 * Noise(rest / 1.7 + 3.1));
    float swash = (1.0 - smoothstep(swashWidth * 0.5, max(swashWidth, 1e-3), fromEdge)) * onWater * seaShore
        * lerp(0.6, 1.0, shoreHeavy);
    float trail = saturate(wake.y * 1.5);
    float streaks = smoothstep(_LS_Caps.z, 1.0, wind);
    // Pockets of foam scattered over the open sea, more as the waves and the wind build.
    float seaEnergy = max(saturate(_LS_Sea.y / max(_LS_SeaFoam.z, 0.1)), saturate(lerp(_GlobalWind1.w, _GlobalWind2.w, _GlobalWindAlpha)))
        * SeaOpenAt(IN.worldPos.xz) * saturate(_UseGlobalWind);
    float seaDensity = SeaFoamAt(center, seaEnergy) * depthShare * onWater * step(0.01, seaEnergy);
    // Mostly a light veil; in heavy weather the pockets' middles thicken into rough foam, which stays as spread out.
    float seaLight = seaDensity * lerp(_LS_SeaFoamLook.x, _LS_SeaFoamLook.y, seaEnergy);
    float seaAmount = smoothstep(_LS_SeaFoamLook.z, 1.0, seaEnergy) * _LS_SeaFoamLook.w * seaDensity * seaDensity;

    // Foam of different kinds is not laid one over another: where they meet, what each brings adds up to a denser
    // foam, which thins back to each one's own as they part.
    float churnAmount = saturate(broken + capped + swash + trail + contact * rough + seaAmount);
    float foamHeight, foamAge, foamDrawn;
    float2 churnAt = center - carried;
    float churned = Churn(churnAt, churnAmount, streaks, size, foamHeight, foamAge, foamDrawn);
    foamHeight = max(foamHeight, rush * (1.0 - churned));
    churned = saturate(churned + rush);

    // The foam's shape: its thickness one pixel along each way gives the slope of its surface, so the sun lights the
    // sides of its strands and clumps that face it and leaves the far sides and the hollows between in shade.
    float2 foamSlope = 0.0;
    if (churned > 0.01 && foamDrawn > 0.01)
    {
        float aheadX, aheadZ, unused1, unused2;
        Churn(churnAt + float2(size, 0.0), churnAmount, streaks, size, aheadX, unused1, unused2);
        Churn(churnAt + float2(0.0, size), churnAmount, streaks, size, aheadZ, unused1, unused2);
        foamSlope = float2(aheadX - foamHeight, aheadZ - foamHeight) * (_LS_FoamShape.x / max(size, 1e-3)) * foamDrawn;
    }
    // Fully shaped, a solid fresh mat reads as noise; it is kept calmer and takes on its full shape as it breaks up.
    float foamKeep = lerp(1.0, _LS_FoamSolidShape, smoothstep(0.55, 0.95, 1.0 - foamAge));
    foamSlope *= foamKeep;
    // Calm foam is a thin line: no relief, and as thin as it is faint.
    float calmWins = step(churned, calm);
    foamHeight = lerp(foamHeight, calm * 0.5, calmWins);
    foamSlope *= 1.0 - calmWins;
    foamAge = lerp(foamAge, 0.5, calmWins);

    // The freshest, most solid foam is the brightest and covers most; it dims as it fizzles out.
    float foamTint = lerp(_LS_FoamFresh.x, _LS_FoamTint, foamAge);
    float foam = saturate(calm + churned + seaLight) * foamColor.a * lerp(_LS_FoamFresh.y, _LS_FoamOpacity, foamAge);
    // Only the sun, moon and sky are dimmed at night; a torch or fire still lights the foam fully.
#ifdef UNITY_PASS_FORWARDADD
    float foamLight = 1.0;
#else
    float foamLight = _LS_FoamLight;
#endif
    // Under and around the white foam, bubbles still rising whiten the water in a soft haze that hides the bottom, so
    // the foam sits in the water rather than on it (the "bubble foam" layer of the Crest ocean system).
    float bubbles = saturate(max(max(brokenFresh, cappedFresh), max(swash * shoreHeavy, trail)) * 1.5);
    float clouds = Noise(center / (max(_LS_FoamSize, 0.1) * 3.0));
    float haze = bubbles * smoothstep(0.3, 0.7, clouds + bubbles * 0.2) * _LS_Breakers.w;
    color = lerp(color, lerp(top, foamColor.rgb, 0.5) * _LS_FoamTint * foamLight, haze);
    // Layers of the foam itself: where it is thin the water's own color shows through it, its body is the foam color,
    // and its thickest tops are the brightest; its hollows sit in shade and old foam has lost some of its whiteness.
    float through = smoothstep(0.0, 0.45, foamHeight);
    float3 foamBody = lerp(lerp(top, foamColor.rgb, 1.0 - _LS_FoamShape.y), foamColor.rgb, through);
    float hollow = lerp(1.0, lerp(1.0 - _LS_FoamShape.z, 1.0, smoothstep(0.1, 0.8, foamHeight)), foamKeep);
    float3 aged = lerp(float3(1.0, 1.0, 1.0), float3(0.94, 0.94, 0.9), foamAge * 0.6);
    color = lerp(color, foamBody * hollow * aged * foamTint * foamLight, foam);

    float shore = saturate(max(seen, 0.0) / max(_ShoreFade, 1e-3));
    float alpha = max(shore * shore, foam);

    float shown = 1.0 - saturate((length(IN.worldPos.xz - _WorldSpaceCameraPos.xz) - 300.0) * 0.002);
    if (_IsLod > 0.5)
    {
        shown *= saturate((length(IN.worldPos.xz - _WorldSpaceCameraPos.xz) - (_VisibleMaxDistance - 20.0)) / 20.0);
    }

    o.Albedo = color;
    o.Normal = normalize(o.Normal + float3(-foamSlope.x, foamSlope.y, 0.0) * saturate(foam * 2.0));
    o.Emission = 0;
    o.Through = background * surface * (1.0 - fade) * (1.0 - max(foam, haze));
    o.Fade = shown;
#ifdef UNITY_PASS_FORWARDBASE
    // The mirror is worked out once for each of the surface's pixels, from its middle and its own tilt, so the
    // reflection is drawn in the same pixels as the light.
    float3 tangent = normalize(float3(1.0, 0.0, 0.0) - restNormal * restNormal.x);
    float3 tilt = normalize(tangent * ripples.x + cross(restNormal, tangent) * ripples.y + restNormal * ripples.z);
    float3 fromPixel = float3(center.x + move.x, IN.worldPos.y, center.y + move.z);
    float mirrorFound;
    o.Mirror = ScreenReflection(fromPixel, reflect(normalize(fromPixel - _WorldSpaceCameraPos), tilt), mirrorFound);
    o.MirrorFound = mirrorFound * (1.0 - foam);
#else
    o.Mirror = 0;
    o.MirrorFound = 0;
#endif
    o.Metallic = _Metallic * (1.0 - foam);
    // Far off, the detail's pixels are averaged into flatter ones; the roughness they stood for shows as a duller sheen.
    float far = saturate(distance / 150.0);
    o.Smoothness = lerp(_Glossiness * (1.0 - 0.15 * ruffle) * (1.0 - 0.2 * far), 0.1, foam);
    o.Ruffle = ruffle;
    o.Far = far;
    o.Occlusion = 1.0;
    o.Alpha = alpha;
    o.Foam = foam;
#ifdef UNITY_PASS_FORWARDBASE
    o.Sun = SunShadow(IN.worldPos);
#else
    o.Sun = 1.0;
#endif
}

// The light on the water, with hard glints of the sun on the ripples, all of it held back by the sun's shadows.
// Foam is not glossy, so it takes neither glints nor reflections; a patch ruffled by a gust reflects less of the sky,
// which shows it darker than the glassy water around it.
// What the surface reflects is light that does not pass through it: the flatter the water is seen, the more it
// mirrors the sky and the less of its own color, of the bottom and of what lies beyond its see-through edge shows.
// The drawn color is scaled so that blending it over the scene behind by the returned share gives exactly that mix.
half4 LightingLivingSea(SurfaceOutputLivingSea s, half3 viewDir, UnityGI gi)
{
    half3 normal = normalize(s.Normal);
    half3 light = gi.light.color * s.Sun;
    half lit = saturate(dot(normal, gi.light.dir));
    half3 diffuse = s.Albedo * (light * lit + gi.indirect.diffuse) * (1.0 - s.Metallic);

    half3 halfway = normalize(gi.light.dir + viewDir);
    // A bright core where the pixel's tilt mirrors the sun almost exactly and a dim halo a little wider, sized to real
    // footage; farther off, where the finest tilts are averaged away, the cones widen to stand for them.
    half mirror = saturate(dot(normal, halfway));
    half core = lerp(_LS_Glint.x, _LS_Glint.x * _LS_Glint.x, s.Far);
    half halo = lerp(_LS_Glint.y, _LS_Glint.y * _LS_Glint.y, s.Far);
    half glint = (step(core, mirror) + _LS_Glint.z * (step(halo, mirror) - step(core, mirror))) * _LS_Sparkle;

    half facing = 1.0 - saturate(dot(normal, viewDir));
    half fresnel = 0.02 + 0.98 * pow(facing, 5.0);
    half glossy = 1.0 - s.Foam;

    half sky = 1.0 - _LS_Sea.w * s.Ruffle;
    half mirrored = fresnel * glossy;
    half3 seen = lerp(gi.indirect.specular, s.Mirror, s.MirrorFound);
    half3 reflected = light * glint * s.Smoothness * glossy + seen * mirrored * sky;
    half3 body = diffuse;
#ifdef UNITY_PASS_FORWARDBASE
    body += s.Through;
#endif
    half passes = 1.0 - mirrored;
    half shown = 1.0 - (1.0 - s.Alpha) * passes;
    half3 color = (reflected + body * s.Alpha * passes) / max(shown, 1e-3);
    return half4(color, shown * s.Fade);
}

void LightingLivingSea_GI(SurfaceOutputLivingSea s, UnityGIInput data, inout UnityGI gi)
{
    Unity_GlossyEnvironmentData glossy = UnityGlossyEnvironmentSetup(s.Smoothness, data.worldViewDir, s.Normal,
        lerp(unity_ColorSpaceDielectricSpec.rgb, s.Albedo, s.Metallic));
    gi = UnityGlobalIllumination(data, s.Occlusion, s.Normal, glossy);
}

// The game's own fog on water: toward the sun it takes the sun's fog color, and the thicker of its two kinds counts.
void LivingSeaFog(Input IN, SurfaceOutputLivingSea o, inout fixed4 color)
{
    float eye = IN.screenPos.w;
    float thick = 1.0 - min(exp(-eye * unity_FogDensity), 1.0);
    float ramp = 1.0 - saturate((unity_FogEnd - eye) / (unity_FogEnd - unity_FogStart));
    float fog = max(thick, ramp);

#ifdef UNITY_PASS_FORWARDADD
    fixed3 fogColor = 0;
#else
    float toSun = saturate(dot(normalize(IN.worldPos - _WorldSpaceCameraPos), _SunDir.xyz));
    fixed3 fogColor = lerp(unity_FogColor.rgb, pow(max(_SunFogColor.rgb, 0.0), 2.2), toSun);
#endif

    color.rgb = lerp(color.rgb, fogColor, fog);
}

// The depth block draws no color; it only marks where the water is for what is drawn after it.
void LivingSeaDepthSurface(Input IN, inout SurfaceOutput o)
{
    ClipLod(IN.worldPos);
    o.Albedo = 0;
    o.Alpha = 1;
}

half4 LightingNothing(SurfaceOutput s, half3 lightDir, half atten)
{
    return 0;
}

#endif
