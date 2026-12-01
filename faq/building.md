# How do I build it from source?

Works on Linux, macOS and Windows with the .NET SDK alone; no Mono or Visual Studio.

## What you need

- **.NET SDK** 8.0 or newer (`dotnet --list-sdks`). The project targets .NET Framework
  4.8 and pulls its reference assemblies from NuGet, so the first build needs network
  access.
- **Valheim** installed.
- **BepInEx** and **Jotunn** installed where the mod will run: the game folder for a
  manual install, or a mod manager profile.
- **NullSignal.Shared**, the code NullSignal's mods share, in a folder beside this one
  (`../NullSignal.Shared`). It is compiled into the mod, so nothing extra ships with it. If
  it is somewhere else, set `NullSignalShared` to its folder (ending in `/`) in
  `Directory.Build.props`.

## Build

```bash
dotnet build -c Release
```

The build finds Valheim in the usual Steam locations, BepInEx in the game folder or a
Gale/r2modman `Default` profile, and Jotunn in that BepInEx's `plugins`. It prints what it
found, publicizes the game assembly, and installs the package into
`BepInEx/plugins/NullSignal-LivingSea`, the folder a mod manager uses.

If a guess is wrong, say so once in a `Directory.Build.props` beside the `.csproj`
(it is in `.gitignore`):

```xml
<Project>
  <PropertyGroup>
    <GamePath>/path/to/steamapps/common/Valheim</GamePath>
    <BepInExPath>/path/to/profile/BepInEx</BepInExPath>
    <!-- Only if Jotunn is not in that profile's plugins: -->
    <!-- <JotunnPath>/path/to/Jotunn.dll</JotunnPath> -->
  </PropertyGroup>
</Project>
```

`GamePath` is the folder that contains `valheim_Data`. `BepInExPath` is both what the
build compiles against and where it deploys, so point it at the profile you launch. Any
property can also be passed per build: `dotnet build -c Release -p:GamePath=...`.

## The water shader

Living Sea's water is a Unity shader, `Shaders/LivingSeaWater.shader` (with
`LivingSeaWater.cginc`), shipped as one asset bundle per platform in
`Resources/water_windows` (Direct3D 11 and Vulkan) and `Resources/water_linux` (Vulkan),
which the build puts into the DLL. Without them the mod builds with a warning and draws the
game's water. You only rebuild them when the shader changes.

You need Unity **6000.0.85f2**, the version the game is built with, installed through the
Hub with the Windows and Linux Build Support modules, and signed in through the Hub once so a
headless editor has a license. Then, from the repository folder:

```nu
bash Shaders/build-water-bundles.sh
```

The script reads the editor and the Unity project folder from `Shaders/build.local` (in
`.gitignore`); it guesses neither:

```sh
UNITY=/path/to/6000.0.85f2/Editor/Unity
PROJECT=/path/to/the/unity/project
```

It makes the project in that folder on its first run, compiles the shader headless for both
platforms and copies the bundles into `Resources/`.

Then `dotnet build -c Release` as usual. In the editor, the same build is under
**Living Sea > Build Water Bundles**. Unity's own messages are in `build.log` in the project
folder.

The shader's waves must stay the same arithmetic as `core/Waves.cs`: the mod answers
everything that floats from that file, and the shader draws the sea from the same numbers.
The ground under the water around the camera (`core/SeaFloor.cs`) is sent to the shader as
a half-precision texture, `_LS_Ground`, and the mod keeps its own copy at that same
precision, so the waves shrink toward the shore alike on both sides. Where that ground is
known, the waves count fully wherever the water takes the world's wind (`WaveShare()`), and
the floor shapes them; farther off, the game's depths at the tile's four corners scale them as
before. The game asks for no waves at all where its tile depth is nothing, so
`WaterVolume.GetWaterSurface`'s postfix adds Living Sea's there (`OwnWater.SkippedWaves`).
No wave stands taller than the water under it allows: the trains' heights are summed, and all
are held to `_LS_Breakers` x (0.78) of the depth together, the share held back being how hard
they break there (`Gerstner()`'s `breaking`). Where that share passes `_LS_Surf` x to y, every
crest of the whitecap train (or the tallest train without wind waves) carries white water
along its whole length, its lace lasting `_LS_Surf` z of the period.

The bundle holds a second shader, `Hidden/LivingSea/SunShadowData`
(`LivingSeaSunShadowData.shader`). The game lights the world in deferred shading, where
see-through things get no shadows, so `modules/SunShadows.cs` hooks two steps onto the
game's sun: it copies the sun's shadow map after it is drawn, and draws that shader just
before the screen's shadows are worked out, writing the values that place the map in the
world into a 32 × 1 texture. `SunShadow()` in the water shader reads both in the same
order; change the two together.

A third, `Hidden/LivingSea/SurfaceDepth` (`LivingSeaSurfaceDepth.shader`), shows the water
to the screen effects. The camera's depth texture holds only what is drawn before
see-through things, so the game's depth of field blurred the water by the bottom or sky
behind it. `modules/SurfaceDepth.cs` puts a step on the camera just before the screen
effects: it copies the camera's depth into a temporary texture, draws every visible water
surface into it with that shader's second pass (moved by `LivingSeaWaves`, given each
surface material's tile depths, wave time and borders), and points `_CameraDepthTexture` at
the copy. A step after the screen effects points it back and frees the copy.

The wakes behind creatures are kept on the CPU (`modules/Wakes.cs`), a value every quarter
meter over 48 m around the camera: ripples worked out as waves running over the square,
pushed down under every body moving through the water, and the churned trail right behind
each body. They go to the shader as `_LS_Wakes` (ripples in red, trail in green). They are
only drawn; nothing floats on them.

The fine detail on the surface is a 128 × 128 slope field over 4 m (`core/SurfaceDetail.cs`):
an inverse FFT of a wind-wave spectrum with gravity-capillary dispersion, sized to the slopes
Cox and Munk measured on real seas for the wind, and moved on 30 times a second. It goes to
the shader as `_LS_Detail` (RGHalf, point filtered, repeating, so one texel is one water pixel
of 3.125 cm, the same as the sand's). The shader takes two copies offset by whole texels and
blends them over meters so the repeat doesn't show. Outside heavy weather the sea shows
`_LS_Roughness` z of the ripples, varying by up to w in soft patches that drift with the wind
(`_LS_Gusts`, `_LS_Drift` xy); from the game's wind `_LS_Roughness` x to y it takes on all of
them, with darker gust-ruffled patches. Ponds and lakes (`_UseGlobalWind` 0) show `_LS_Still` x
of that in a light wind, rising to w of the sea's over the wind from y to z. The same value per pixel drives the light, the
glints (`_LS_Glint`: a full and a dim cone around the mirror angle, matched to the glint share
in real footage) and the bending of what is seen through the water.

Reflections: `ScreenReflection()` follows the ray reflected off each water pixel (from the
pixel's middle, with its own tilt, so the mirror is drawn in the same pixels as the light)
across the camera's depth texture, each step `_LS_Reflect` z times longer than the last from w
meters, `_LS_Reflect` x steps in all. Where the ray passes behind something the crossing is
narrowed down in y halvings and kept only if it truly meets that surface; its color comes from
the grabbed background. A ray that meets nothing shows the background far along it where the
camera sees sky there, so sky and clouds are mirrored. What it finds fades out near the screen's
edges and the sky probe gives the rest. The steps come from the **Render Quality** setting
(`OwnWater.Reflect`): none at Low, `ReflectStepsMedium` / `ReflectRefineMedium` at Medium,
`ReflectStepsHigh` / `ReflectRefineHigh` at High, all reaching `ReflectReach` meters. The
local player is kept out: `PlayerMask` draws the player's meshes with `Hidden/LivingSea/Mask`
into `_LS_PlayerMask` just before the see-through things (only where they are in sight, by the
depth texture), and a ray that lands on the mask counts as finding nothing, so the sky probe is
used there. The meshes are looked up again each second, as gear changes them.

What rides on the water (the detail, the foam and which crest a point belongs to) is drawn at
the water's rest position, found in the fragment shader by taking the waves' sideways
movement back off (`Gerstner()`, once), so it swings with each passing wave like the water.

Breaking foam follows wave crests: the shader works out how long ago a train's last crest
passed each point and fades the foam from then. On the shore it follows the tallest train
(`_LS_Sea` x, sent with the waves' total height) as a swash (`SwashAt()`, matched by
`Waves.Blend` in the mod). Everything is in heights over the still water, measured straight
up, so the water's edge follows the shape of the shore. The ground is read as the game's
terrain mesh draws it (`GroundAt()`, `SeaFloor.GroundAt`: each meter square split from the
corner along x to the corner along z), not smoothed, so the sheet lies on the sand drawn. How
squarely the train faces the shore (its run against the way inland, up the floor's slope)
decides how hard it crashes: below `_LS_ShoreWaves` x it mostly glides past and the shore gets
z of the swash, from y all of it. Only open sea gets a swash (`SeaOpenAt` from 0.05 to 0.25,
and not on still water, which is drawn with `_UseGlobalWind` 0); there the waves give way to it.
The waves' size at the shore (total height times the share kept and how open the water is)
sets the run-up (`_LS_Swash` x to y meters up, at most z to w meters across the ground) and
the surf's depth (its band, `_LS_SurfCalm` x to `_LS_Wash` w meters, times the slope). Each
crest's cycle, starting at the same moment along every shore so nothing sweeps along it, runs
the leading edge from the surf's depth up to the run-up over `_LS_SwashCycle` x of
the period, slowing as it climbs, then drains it to `_LS_SwashCycle` y of the run-up below the
still water, faster as it goes. The edge warbles: the ground height the swash compares with is shifted by noise in lobes of
`_LS_SwashEdge` y meters, seeded per crest and drifting with the cycle, by z to w meters across
the ground (by size), `_LS_SwashEdge` x of that while running in and all of it draining, and
none at the turn of the cycle; the surface still sits on the true ground. At the edge the sheet keeps a lip of `_LS_SwashLip` x meters and
just past it the surface lies only `_LS_SwashLip` y meters under the sand (sinking to the edge's
level plus 0.25 m farther up), so between the water mesh's corners the edge falls where it is
worked out rather than short of it. `SwashSurface()` lays a sheet of `_LS_SwashSheet` x to y meters
(by size) over the ground behind the edge, thinning to nothing at it, over the still water
(drawn down toward the edge while the backwash is below it); the waves give way to it over the
swash's span, past the edge it lies level with the edge under the sand, and it keeps a film of
`_LS_SwashBeach` z meters over sand the backwash left less than x seconds ago; the vertex
program blends it out between 80 and 120 m from the camera. `SwashFoam()`: while running in,
a band behind the edge from `_LS_SwashFoam` x to y of the cycle (the broken wave's white, then
the thin line), blending into a tail of lace (`_LS_Wash` y) that fades over `_LS_SurfCalm` y to
`_LS_Wash` z seconds by size; draining, the tail fades out over the first 35 % of the backwash
and a thin band at the receding edge widens from z to w meters; on uncovered sand the
stranded foam fizzles over `_LS_SwashBeach` y seconds. The foam's pattern is carried with the
water by `_LS_SwashCycle` z of the run-up's reach (by size, not the local slope, so it does not
stretch), in whole pixels. Breaking (for the whitecaps to give way) is still judged by the breaker index
(`_LS_Breakers`).
Whitecaps follow the tallest train the wind raises (`_LS_Caps` x) and
the game's wind strength, not the swell. Their share of crests grows with the wind to the
power 3.41 (Monahan's whitecap coverage) from `_LS_Caps` y. A crest breaks along its head:
`LongWave()` adds the train and its neighbors (waves at least a third its length running within
`_LS_Crests` y to z of its way, as a cosine) together as one wave, each taken against the train's own angle, so the sum gives both the angle in the cycle (the
train's, bent to where the combined crests lie, within a quarter cycle so it never jumps)
and how far the combined crest stands above the train's own height, in the others' spread.
The whitecap's timing follows that bent angle, so it curves with the visible crest, and
`WhitecapHead()` compares the height with the level the given share of a bell curve passes,
fading over `_LS_Caps` w spreads toward the crest's lower ends. The crest that passed is followed forward and the coming one back to read their heads,
so the trail keeps the width of the head that left it. Along the cycle, as shares of the
period (`_LS_Whitecap`): the foam is solid from x ahead of the top (our waves never roll, so it
sits forward) to y behind it, hangs over the front to `_LS_Crests` x ahead, fading as a square;
it is fresh (bright) only near the top and as the square of the head's strength, so the front
and the sides are the dimmer foam,
and its trail falls off as a cube to nothing by w (0.5, the trough); strength z. Foam brightness and cover run from
`_LS_FoamFresh` (fresh) to `_LS_FoamTint` / `_LS_FoamOpacity` (old). A shore band of
`_LS_CalmWidth` meters always lies along the sea's shores at the water's edge (measured from the
swash's moving edge where it runs, since the sheet behind it is all thin water);
the calm line is kept for still and closed water. From the trough ahead of a breaking crest to `_LS_Rush` x of the period ahead of its top, thin
streaks of foam narrow across the crest and long along its run (`_LS_Rush` y, z) are drawn on
the face, growing as a cube toward the crest; they are fixed to the water, so the crest runs up
through them. The coming crest's head is used for the leading edge and the streaks. `SeaFoamAt()` scatters large pockets of light foam over the open sea in two grids of
`_LS_SeaFoamShape` x meter places, the second offset by half a place, at most one pocket to each
place, held by `_LS_SeaFoam` x to y of the places by the sea's energy (the waves' total height
over z meters, or the wind, whichever is more), each 0.16–0.24 of a place in radius (up to 1.3×
in heavy weather) and kept inside its place. A pocket is long threads (ridged noise stretched
along its own random direction) over finer noise, bent by a slowly turning swirl, thickest toward
its middle; it grows over the first 30% of its `_LS_SeaFoam` w seconds and fades over the last
half, and its wisps turn over `_LS_SeaFoamShape` z seconds. The result is a smooth amount per
pixel: `_LS_SeaFoamLook` x to y of it (by energy) is a light veil added to the foam's cover, and
from energy z up its square times w also goes into `Churn()`, so in strong weather the pockets'
middles turn into lace like a wave's foam. The pockets are carried only by the waves' Stokes drift (a² k ω along
each train) and their clock runs up to `SeaFoamStormPace` times faster in heavy weather; the mod
adds both up (`OwnWater.Scatter`, `_LS_SeaFoamFlow`), so a change of weather never moves foam
already there. All foam kinds add up before the lace is drawn (breakers, whitecaps, the swash
band, wakes, contact foam on a rough sea and the pockets go into one `Churn()` amount, the rush
streaks and the calm line are added to its cover), so where kinds meet the foam is denser and it
thins back as they part. On the shore, the surf band and the time its lace lasts grow with the
height of the waves reaching it, from `_LS_SurfCalm` x and y for small waves to `_LS_Wash`
w and z once the waves reach `_LS_SurfCalm` z meters. `Churn()` draws rough foam as a net of strands
around holes (`_LS_Lace`: the net's spacing, the size of its thicker and thinner patches,
and the size of its burst holes in net spacings) that widen and merge as the amount falls,
and as its average once the pixel grows too large for the net. Below an amount of 0.3 the
net keeps its last shape and only its opacity falls, so the last threads thin into the water's
color pixel by pixel rather than being cut away from one side. `Churn()` also gives the foam's thickness and age; the shader
reads the thickness one pixel along each way to tilt the normal under the foam
(`_LS_FoamShape` x: meters of relief), lets the water's color through thin foam (y), darkens
hollows (z) and adds a per-pixel grain (w); solid fresh foam keeps `_LS_FoamSolidShape` of that
shape and gains the rest as it breaks up; old foam is slightly less white. No foam drifts with the wind:
it is drawn at the water's rest position, so it moves only with the water; only the gust
patches use the drift. Under breaking foam a soft haze of bubbles lightens the water, after the "bubble
foam" layer of the Crest ocean system (MIT).

Where the ground under the water has not loaded yet, `SeaFloor` fills those zones from
`WorldGenerator.GetHeight` (every 4 m) until the real ground is read, so foam has no straight
edges at the loaded area's border.

The share of the waves left at each shore is worked out from the world's water map (how
much of the ground within 256 m is land) and carried in the sea floor texture's blue
channel; the mod keeps the same values, so floating agrees with what is drawn.

## Packaging

The build lays out `bin/Release` the way a mod manager expects, so it can be zipped
as it stands:

```
manifest.json  LivingSea.dll  LivingSea.pdb  icon.png  README.md  CHANGELOG.md  LICENSE.md  faq/
```

`manifest.json` is generated from the `.csproj`, so the version lives in one place:
`Version` is the release number, `Description` the blurb the mod list shows (256
characters at most), `ManifestWebsite` the repository URL, and the dependency lines in
the `PackageFiles` target pin the BepInEx pack and Jotunn.

`PluginGuid` names the config file and `PluginFolder` the folder deployed into. Both are
checked against `LivingSeaPlugin.cs` at build time.
