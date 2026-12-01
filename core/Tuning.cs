namespace LivingSea.Core;

/// <summary>
///     The numbers the sea runs on that are not settings. They shape how each behavior feels rather than whether it
///     happens or how far the sea moves, so they are kept here in one place instead of in the config file.
/// </summary>
internal static class Tuning
{
    /// <summary>The hour at which the high water of the biggest tides comes each evening; the other is twelve hours on.</summary>
    internal const double EveningHighTide = 20.0;

    /// <summary>Share of the rise and fall the tides reach at WeatherOverhaul's full moon and new moon.</summary>
    internal const float FullMoonTide = 1f;

    internal const float NewMoonTide = 0.1f;

    /// <summary>In-game hours the sea takes to get most of the way to what new weather asks of it.</summary>
    internal const double WeatherResponseHours = 1.5;

    /// <summary>How far the sea draws back as a storm arrives, as a share of Fall.</summary>
    internal const float StormDrawback = 0.5f;

    /// <summary>How far the sea rocks once a storm has passed, as a share of that storm's flood.</summary>
    internal const float Seiche = 0.3f;

    /// <summary>Meters lower the sea lies at the rim of the world.</summary>
    internal const float EdgeDrop = 1.5f;

    /// <summary>Meters lower the sea lies in the Ashlands.</summary>
    internal const float AshlandsDrop = 0.5f;

    /// <summary>Meters the sea may rise over the Deep North's ice; it never falls below it.</summary>
    internal const float DeepNorthRise = 0.3f;

    /// <summary>Meters the strongest wind tilts the sea at the rim of the world.</summary>
    internal const float WindTilt = 0.5f;

    /// <summary>Meters the slow swell draws the sea down.</summary>
    internal const float SerpentBreath = 0.15f;

    /// <summary>Meters a boss fight drags the sea out.</summary>
    internal const float BossDrawback = 1.5f;

    /// <summary>Meters deep water can lift a cattail off the bottom, once it stands above the plant's middle.</summary>
    internal const float CattailLift = 0.4f;

    /// <summary>Meters the level must change before the sea's tiles are moved, as moving them costs physics work.</summary>
    internal const float TileStep = 0.005f;

    /// <summary>Meters the player must travel before the Deep North is felt out again.</summary>
    internal const float NorthProbeTravel = 10f;

    /// <summary>Meters across one remembered answer about a custom world's Deep North.</summary>
    internal const float NorthCell = 25f;

    /// <summary>Remembered answers kept before they are thrown away and gathered again.</summary>
    internal const int NorthCellsKept = 20000;

    /// <summary>Meters past the game's own wave distance that the far waves keep their full height.</summary>
    internal const float FarWaveFull = 64f;

    /// <summary>Meters beyond that over which the far waves die down to the flat sea.</summary>
    internal const float FarWaveFade = 64f;

    /// <summary>Meters the camera must move before the far waves are worked out again.</summary>
    internal const float FarWaveStep = 4f;

    /// <summary>Seconds between copying the look of the game's water onto Living Sea's own surfaces, for mods that restyle it without Living Sea being told.</summary>
    internal const float LookSeconds = 5f;

    /// <summary>Corner heights of the unloaded world kept before they are thrown away and read again.</summary>
    internal const int FarWaveCornersKept = 4096;

    /// <summary>Seconds a GPU grass mod's last question about a water plant counts as a sign that it is drawing the grass.</summary>
    internal const float GpuGrassAskedSeconds = 2f;

    /// <summary>The game's own sea level, which its terrain measures the beach sand from.</summary>
    internal const float GameSea = 30f;

    /// <summary>The game's terrain shader, by its path in the game's bundles and by its name.</summary>
    internal const string TerrainShaderPath = "Assets/Shaders/Heightmap.shader";
    internal const string TerrainShaderName = "Custom/Heightmap";

    /// <summary>Raise when the terrain shader's rewriting changes, so a copy kept from an older version is made again.</summary>
    internal const int TerrainCacheVersion = 4;

    /// <summary>The game's water shader, by its path in the game's bundles.</summary>
    internal const string WaterShaderPath = "Assets/Shaders/Water.shader";

    /// <summary>Raise when the water shader's rewriting changes, so a copy kept from an older version is made again.</summary>
    internal const int WaterCacheVersion = 3;

    /// <summary>Lilies and cattails grow at least this many meters above and below the average sea, wherever the game's own heights stop short of it.</summary>
    internal const float PlantBand = 0.3f;

    /// <summary>Water closed in by land is left out when it covers less than this many square meters.</summary>
    internal const float HollowArea = 30f;

    /// <summary>And when it is nowhere deeper than this many meters.</summary>
    internal const float HollowDepth = 0.5f;

    /// <summary>Water shallower than this many meters is a film over the ground: it does not join a hollow to the sea, and belongs to the water that reaches it.</summary>
    internal const float HollowFilm = 0.2f;

    /// <summary>Cells of the terrain grid around a point of the water's mesh in which water keeps that point at the water's level.</summary>
    internal const int HollowMargin = 1;

    /// <summary>Meters below the lowest ground around it that a point of the water's mesh is put where there is to be no water.</summary>
    internal const float HollowSink = 0.6f;

    /// <summary>A basin's rim must stand this many meters above the average sea for its water to be a pond's and not the sea's.</summary>
    internal const float HollowRim = 0.01f;

    /// <summary>Seconds water takes to drain away or fill in when what is to be water changes.</summary>
    internal const float HollowEase = 2f;

    /// <summary>The sea must move this far before the sunk points of its mesh are put back where they belong.</summary>
    internal const float HollowRedraw = 0.03f;

    /// <summary>Seconds between two searches for water to leave dry, at the least.</summary>
    internal const float HollowPause = 1f;

    /// <summary>The largest stretch of ground, in cells, searched at once; more than this is not one place.</summary>
    internal const int HollowCells = 1500000;

    /// <summary>The share of the tide that reaches water far inland that the ocean still joins.</summary>
    internal const float InlandFloor = 0.15f;

    /// <summary>The share of a wave's height left on water that only a narrow channel joins to the ocean.</summary>
    internal const float InlandWaves = 0.35f;

    /// <summary>Water whose way to the ocean narrows to this many meters from land, or less, gets only that share.</summary>
    internal const float InlandNarrow = 16f;

    /// <summary>Water whose way to the ocean stays this many meters from land gets the whole tide.</summary>
    internal const float InlandOpen = 128f;

    /// <summary>Meters along a side of a cell of the map of the world's water.</summary>
    internal const float WorldCell = 16f;

    /// <summary>Heights read along each side of such a cell; the cell is as low as the lowest, so channels this fine still join.</summary>
    internal const int WorldSamples = 2;

    /// <summary>The average sea must move this far before the world's water is sorted again.</summary>
    internal const float WorldStillStep = 0.05f;

    /// <summary>Seconds between two sortings of the world's water, at the least.</summary>
    internal const float WorldPause = 5f;

    /// <summary>Meters above the water, tide and flood included, that the ground looks damp at most.</summary>
    internal const float WetMargin = 0.25f;

    /// <summary>Meters above its level over which the game's terrain shader fades the damp look out.</summary>
    internal const float WetFade = 0.2f;

    /// <summary>Most ground meshes read or given new damp levels in one frame.</summary>
    internal const int WetWritesPerFrame = 4;

    /// <summary>Seconds after which ground read beside a neighbor that was not loaded yet is read again.</summary>
    internal const float WetRetry = 2f;

    /// <summary>Meters across the ground from the water's edge that the damp look keeps its full margin.</summary>
    internal const float WetReach = 1f;

    /// <summary>Meters the damp level falls for each meter past that reach, so that on flat ground it ends a few tenths of a meter later.</summary>
    internal const float WetFalloff = 2f;

    /// <summary>Meters a pond, the flood or the sea must move before the levels on the ground's mesh are put there again: too little to be seen as a step.</summary>
    internal const float WetStep = 0.001f;

    /// <summary>Meters around the player read first, so that nearby lakes are known before the whole world is.</summary>
    internal const float WorldNear = 1500f;

    /// <summary>Raised when the saved heights of a world are laid out differently, so older files are read again.</summary>
    internal const int WorldCacheVersion = 1;

    /// <summary>Cells of a world's saved heights checked against the world itself before the saved heights are used.</summary>
    internal const int WorldChecks = 512;

    /// <summary>
    ///     The swell: long waves that run with the sea's current, whatever the wind does, so the sea is never flat.
    ///     Each is a train: wavelength in meters, height in meters in a calm over deep water, steepness from 0 (round)
    ///     to 1 (sharp crests), degrees it runs off the current's way, and a phase in radians so the trains do not
    ///     all crest together at the world's middle.
    /// </summary>
    internal static readonly WaveTrain[] Swell =
    {
        new WaveTrain(96f, 0.30f, 0.35f, 0f, 0.0f),
        new WaveTrain(62f, 0.20f, 0.4f, 28f, 1.9f),
        new WaveTrain(40f, 0.12f, 0.45f, -35f, 3.7f),
        new WaveTrain(24f, 0.07f, 0.5f, 75f, 5.2f)
    };

    /// <summary>How much higher the swell stands at the strongest wind, as a share of its calm height.</summary>
    internal const float SwellStorm = 1.5f;

    /// <summary>
    ///     The wind's own waves: from nothing in a calm to a storm's breakers at the strongest wind, spread around
    ///     the wind's way so they cross each other. Laid out as the swell, with heights at the strongest wind.
    /// </summary>
    internal static readonly WaveTrain[] WindSea =
    {
        new WaveTrain(52f, 2.15f, 0.8f, 0f, 0.6f),
        new WaveTrain(33f, 1.30f, 0.85f, -22f, 2.8f),
        new WaveTrain(21f, 0.77f, 0.9f, 26f, 4.4f),
        new WaveTrain(13f, 0.44f, 0.9f, -48f, 1.3f),
        new WaveTrain(8f, 0.24f, 1f, 52f, 5.9f),
        new WaveTrain(4.5f, 0.11f, 1f, -12f, 3.1f)
    };

    /// <summary>The wind's waves grow with the wind's strength raised to this power, so a breeze barely raises them and a storm piles them up.</summary>
    internal const float WindSeaPower = 2f;

    /// <summary>Share of their steepness the wind's waves have in a calm; at the strongest wind they have all of it.</summary>
    internal const float WindSeaCalmSteepness = 0.4f;

    /// <summary>Degrees either way the current swings from its world's own way over the days, and days between its turns.</summary>
    internal const float CurrentSwing = 60f;

    internal const float CurrentDays = 5f;

    /// <summary>Share of a day the current takes to settle on each day's new way, at the start of the day.</summary>
    internal const float CurrentTurn = 0.1f;

    /// <summary>All wave heights are multiplied by this.</summary>
    internal const float WaveHeight = 1f;

    /// <summary>
    ///     Toward the shore each wave shrinks once the water is shallower than this share of its length, down to
    ///     nothing where the water ends, so long waves fade first; never shallower than the first meters given,
    ///     nor deeper than the second.
    /// </summary>
    internal const float ShoreTaper = 0.15f;

    internal const float ShoreTaperShallowest = 0.4f;

    internal const float ShoreTaperDeepest = 8f;

    /// <summary>
    ///     Share of the waves still left where the water meets the land, so they run up and down the shore: beside a
    ///     small island, and along a large land mass. Which one a shore is goes by the share of the ground within the
    ///     reach given (meters either way) that is land, a large land mass at the share given or more.
    /// </summary>
    internal const float ShoreKeepIsland = 0.8f;

    internal const float ShoreKeepMainland = 0.3f;

    internal const float LandmassReach = 256f;

    internal const float LandmassFull = 0.5f;

    /// <summary>Zones across the sea floor read around the camera; odd, so the camera's zone is in the middle.</summary>
    internal const int FloorZones = 9;

    /// <summary>Meters at the sea floor's edge over which it fades out, where its blocks come and go.</summary>
    internal const float FloorEdge = 32f;

    /// <summary>Zones of the sea floor read each frame, and seconds between tries at zones whose ground is not loaded.</summary>
    internal const int FloorBlocksPerFrame = 6;

    /// <summary>Meters between the world generator's heights read for a zone whose ground is not loaded yet.</summary>
    internal const int FloorGuessStep = 4;

    internal const float FloorRetrySeconds = 1f;

    /// <summary>Wave speed against the speed of real waves of the same length over deep water.</summary>
    internal const float WaveSpeed = 1f;

    /// <summary>Waves at least this many meters long fade out in the Deep North, as the game's big waves do.</summary>
    internal const float BigWave = 10f;

    /// <summary>The most the crests may be pinched together, as a share of the point where the surface would fold over itself.</summary>
    internal const float WaveFold = 0.9f;

    /// <summary>Steps taken to find which part of the moving surface lies over a point; each makes the height a few times closer.</summary>
    internal const int WaveSearchSteps = 3;

    /// <summary>Seconds between checks that every water surface Living Sea knows is drawn by the shader asked for.</summary>
    internal const float OwnWaterSeconds = 1f;

    /// <summary>
    ///     The fine moving detail on the surface (<see cref="Core.SurfaceDetail" />): meters across its square, which
    ///     repeats, and pixels along each side, so one pixel is about the sand's texel; updates of it a second; and the
    ///     seed its waves are drawn from.
    /// </summary>
    internal const float DetailSize = 4f;

    internal const int DetailTexels = 128;

    internal const float DetailRate = 30f;

    internal const int DetailSeed = 1871;

    /// <summary>The look of Living Sea's water: meters across one pixel of the surface's small detail near the camera, doubling with each doubling of the distance past <see cref="WaterPixelDistance" />.</summary>
    internal const float WaterPixel = DetailSize / DetailTexels;

    internal const float WaterPixelDistance = 24f;

    /// <summary>
    ///     How the detail follows the wind: meters a second of wind at the game's strongest (Beaufort 8, a gale); the
    ///     share of the sea's measured slopes (Cox and Munk) carried by the detail, the rest being in the waves; the
    ///     least wind its waves are sized for, so a calm still has ripples a few centimeters long; how much of the
    ///     detail runs across the wind and against it; and the degrees of turn and change of strength after which its
    ///     waves are sized again.
    /// </summary>
    internal const float WindSpeedMost = 20f;

    internal const float DetailShare = 0.8f;

    internal const float DetailLeastWind = 1.5f;

    internal const float DetailAcross = 0.3f;

    internal const float DetailAgainst = 0.3f;

    internal const float DetailTurn = 2f;

    /// <summary>
    ///     How fast the detail's waves fall off with shortening wavelength (Phillips' spectrum has 4); 3.5 matched the
    ///     size and lifetime of the sun's glints measured on real footage of clear shallow water.
    /// </summary>
    internal const float DetailSpectrumPower = 3.5f;

    /// <summary>
    ///     The sun's glints on the detail: degrees a pixel's tilt may be off mirroring the sun into the eye and still
    ///     glint fully, the degrees out to which it glints dimly, and how bright that dim halo is. Matched to the share of sparkling pixels measured on
    ///     real footage (about 0.25 % bright, 1.5 % dim, at a wind of a third).
    /// </summary>
    internal const float GlintCore = 2f;

    internal const float GlintHalo = 5f;

    internal const float GlintHaloShare = 0.35f;

    internal const float DetailChange = 0.02f;

    /// <summary>
    ///     The patches the surface's ripples vary in, and the gusts that ruffle it in heavy weather: meters across a
    ///     patch, and meters a second the patches travel with the strongest wind.
    /// </summary>
    internal const float GustSize = 14f;

    internal const float GustSpeed = 2f;

    /// <summary>
    ///     The game's wind strength at which the sea's surface starts to take on its rough look and at which it is
    ///     fully rough, with darker gust-ruffled patches over it; below, the sea shows a calm share of its ripples.
    /// </summary>
    internal const float RoughFrom = 0.6f;

    internal const float RoughFull = 0.9f;

    /// <summary>The share of its fine ripples the sea shows outside heavy weather, and how much less of them its calmest patches show.</summary>
    internal const float SurfaceCalm = 0.35f;

    internal const float SurfaceVariation = 0.3f;

    /// <summary>
    ///     Ponds and lakes: the share of the sea's ripples they show in a light wind, glassy, the game's wind strengths
    ///     over which they rise, and the most of the sea's they reach, as the wind has little open water to build them over.
    /// </summary>
    internal const float StillCalm = 0.08f;

    internal const float StillWindFrom = 0.3f;

    internal const float StillWindFull = 0.8f;

    internal const float StillMost = 0.5f;

    /// <summary>
    ///     Reflections of what the camera sees: steps taken along each reflected ray and steps narrowing down where it
    ///     meets something, at medium and at high render quality (low draws the sky probe alone), meters of the first
    ///     step, and meters out to which the steps reach.
    /// </summary>
    internal const int ReflectStepsMedium = 16;

    internal const int ReflectRefineMedium = 4;

    internal const int ReflectStepsHigh = 32;

    internal const int ReflectRefineHigh = 6;

    internal const float ReflectStart = 0.2f;

    internal const float ReflectReach = 1500f;

    /// <summary>How bright the sun's glints on the water are against the sun's own light on it.</summary>
    internal const float Sparkle = 1f;

    /// <summary>Meters the bubble haze's patches are measured in.</summary>
    internal const float FoamSize = 0.6f;

    /// <summary>
    ///     Foam widths, measured across the water from where it meets the land: the calm line on ponds and closed
    ///     water, which is also the thin band the sea's shores always keep at the water's edge. Around things standing
    ///     in the water, the meters of water in front of them the line reaches down to.
    /// </summary>
    internal const float CalmFoamWidth = 0.35f;

    /// <summary>
    ///     Waves at the shore: how squarely a wave must face the shore (the cosine of its angle to the shore's line
    ///     inland) before it starts to crash rather than mostly glide along it, the facing at which it crashes fully,
    ///     and the share of the swash a sea shore the waves only glide along still gets.
    /// </summary>
    internal const float ShoreGlide = 0.15f;

    internal const float ShoreCrash = 0.6f;

    internal const float ShoreGlideShare = 0.35f;

    /// <summary>
    ///     The swash, the water each wave that faces the shore sends running up it: meters it climbs (straight up) for
    ///     small and for heavy waves, and the most meters across the ground it may reach for each, kept short for
    ///     Valheim's narrow beaches.
    /// </summary>
    internal const float RunUpCalm = 0.03f;

    internal const float RunUpHeavy = 0.35f;

    internal const float RunUpReachCalm = 0.4f;

    internal const float RunUpReachHeavy = 2.5f;

    /// <summary>
    ///     The swash's cycle: the share of each wave's period spent running in (the rest drains back), how far below
    ///     the still water the backwash drains as a share of the run-up, and how much of the water's run the foam
    ///     riding it is carried.
    /// </summary>
    internal const float SwashRising = 0.35f;

    internal const float SwashBackwash = 0.3f;

    internal const float SwashCarry = 0.7f;

    /// <summary>
    ///     Sand the backwash has just left: seconds it keeps a film of water, seconds the foam stranded on it takes to
    ///     fizzle (much faster than on the water), and meters the film stands over the sand.
    /// </summary>
    internal const float SwashFilmSeconds = 2f;

    internal const float BeachFizzle = 1.2f;

    internal const float SwashFilm = 0.02f;

    /// <summary>Meters of water the swash's sheet over the sand holds behind its leading edge, for small and for heavy waves.</summary>
    internal const float SwashSheetCalm = 0.02f;

    internal const float SwashSheetHeavy = 0.06f;

    /// <summary>
    ///     Where the swash meets the sand: meters of lip its sheet keeps at the leading edge, and meters under the sand
    ///     the surface lies just past it, so between the water's corners the edge falls where it is worked out.
    /// </summary>
    internal const float SwashLip = 0.015f;

    internal const float SwashUnder = 0.03f;

    /// <summary>
    ///     The swash's edge warbling along the shore: its share while the water runs in (it is whole as the water
    ///     drains), meters across each lobe, and meters across the ground it wanders for small and for heavy waves.
    /// </summary>
    internal const float SwashWarbleIn = 0.4f;

    internal const float SwashLobe = 1.6f;

    internal const float SwashWarbleCalm = 0.12f;

    internal const float SwashWarbleHeavy = 0.45f;

    /// <summary>
    ///     The swash's foam: the share of the cycle behind the leading edge that the broken wave's white covers as it
    ///     starts in, the share the thin line covers once it runs up the shore, and meters across the thin band at the
    ///     receding edge as the backwash starts and, for heavy waves, as it ends.
    /// </summary>
    internal const float SwashBore = 0.06f;

    internal const float SwashLine = 0.012f;

    internal const float SwashEdge = 0.08f;

    internal const float SwashEdgeDrained = 0.25f;

    internal const float ContactFoamDepth = 0.12f;

    /// <summary>Meters of all the waves' heights together at which the sea counts as fully rough, for how wild its shore foam is.</summary>
    internal const float RoughSea = 2f;

    /// <summary>
    ///     Breaking waves: a wave breaks once the water under it is shallower than its height over this share (the
    ///     breaker index measured on beaches, about 0.78).
    /// </summary>
    internal const float BreakerIndex = 0.78f;

    /// <summary>How thick the lace left behind a breaking wave starts out (below solid foam, so it shows as lace rather than a sheet).</summary>
    internal const float LaceShare = 0.45f;

    /// <summary>
    ///     Seconds the tail of lace behind the incoming water of heavy waves takes to blend out; it is gone once the
    ///     water turns back.
    /// </summary>
    internal const float SurfFade = 2f;

    /// <summary>
    ///     Meters out from the waterline that heavy waves break, sized to Valheim's narrow beaches rather than to real
    ///     surf zones, which can be tens of meters wide.
    /// </summary>
    internal const float SurfWidth = 3f;

    /// <summary>
    ///     The surf of small waves: meters out from the waterline it reaches and seconds the tail of lace behind the
    ///     incoming water takes to blend out. It grows toward the full band and the longer tail as the waves reaching the
    ///     shore approach the height (meters) counted as heavy.
    /// </summary>
    internal const float SurfWidthCalm = 0.6f;

    internal const float SurfFadeCalm = 0.7f;

    internal const float SurfHeavy = 1.5f;

    /// <summary>
    ///     The rough foam's pattern: meters between the holes of its net, meters across the patches where it is thicker
    ///     or thinner, and how many of the net's holes across its larger, burst holes are. Kept small to suit narrow
    ///     beaches.
    /// </summary>
    internal const float LaceNet = 0.16f;

    internal const float LacePatch = 0.8f;

    internal const float LaceBurst = 2.2f;

    /// <summary>
    ///     The foam's shape and layers, so it reads as a mat of bubbles rather than flat paint: meters its thickest parts
    ///     stand above its thinnest (enough for the sun to light the sides of strands and clumps facing it), the share
    ///     of the water's own color seen through the thinnest foam, how much darker the hollows are than the tops, and
    ///     how much the brightness varies from one pixel to the next. Kept small so the foam doesn't stand out.
    /// </summary>
    internal const float FoamRelief = 0.02f;

    internal const float FoamThin = 0.45f;

    internal const float FoamHollow = 0.2f;

    internal const float FoamGrain = 0.06f;

    /// <summary>
    ///     The share of that shape solid, fresh foam keeps, so a solid mat stays calm; it gains the rest as it breaks up
    ///     into lace.
    /// </summary>
    internal const float FoamSolidShape = 0.5f;

    /// <summary>
    ///     Whitecaps, which follow the wind rather than the height of the sea: the wind strength (0 to 1, as the game
    ///     gives it) at which crests start breaking, the wind at which foam starts being blown into streaks, and the
    ///     share of the wind waves' crests breaking in the strongest wind.
    /// </summary>
    internal const float WhitecapWind = 0.17f;

    internal const float StreakWind = 0.8f;

    internal const float Whitecaps = 0.8f;

    /// <summary>
    ///     How gradually a whitecap fades toward the ends of the crest it breaks along, where the crest stands lower:
    ///     the rise in the crest's height (in its usual spread) over which the foam goes from none to full.
    /// </summary>
    internal const float WhitecapEnds = 2f;

    /// <summary>
    ///     How squarely another train must run with the wind waves (the cosine of the angle between them) to start
    ///     shaping their crests, and to shape them fully; waves crossing them are left out.
    /// </summary>
    internal const float CrestNeighborFrom = 0.6f;

    internal const float CrestNeighborFull = 0.85f;

    /// <summary>
    ///     Surf where the water is too shallow for the waves: the share of their height the water holds back where the
    ///     crests start breaking along their whole length and where they all do, and the share of the wave's period
    ///     behind a crest its lace lasts (just short of the next crest).
    /// </summary>
    internal const float SurfBreakFrom = 0.05f;

    internal const float SurfBreakFull = 0.35f;

    internal const float SurfLace = 0.95f;

    /// <summary>
    ///     A whitecap's foam over its wave's cycle, as shares of the wave's period: how far its solid foam reaches over
    ///     the front ahead of the top (our waves never roll over, so it sits forward), how far the foam hanging over the
    ///     front reaches before it has fizzled out, how far it stays solid behind the top, and when its trail has
    ///     fizzled out (0.5 is the trough behind the wave).
    /// </summary>
    internal const float WhitecapFront = 0.07f;

    internal const float WhitecapOverhang = 0.14f;

    internal const float WhitecapSolid = 0.01f;

    internal const float WhitecapGone = 0.5f;

    /// <summary>How white a whitecap's foam is (0 to 1).</summary>
    internal const float WhitecapFoam = 0.9f;

    /// <summary>
    ///     Thin streaks of foam rushing up the face of a breaking crest, from the trough ahead of it: the share of the
    ///     period ahead of the top where they end (inside the foam hanging over the front), meters across and along each
    ///     streak (they run up the face), and how strong they are at their end (0 to 1).
    /// </summary>
    internal const float RushEnd = 0.1f;

    internal const float RushWidth = 0.03f;

    internal const float RushLength = 1.5f;

    internal const float RushFoam = 0.3f;

    /// <summary>
    ///     Pockets of light foam scattered over the open sea: the share of their places holding one on the calmest and
    ///     the heaviest sea, the waves' total height in meters counted heaviest (the wind counts as much), seconds a
    ///     pocket lives on a calm sea, meters between their places, seconds over which its wisps turn about on a calm
    ///     sea, how much of the water's color its light foam covers on a calm sea and on the heaviest, the sea's energy
    ///     from which its middle thickens into rough foam and how thick at most, and how much faster all of it goes in
    ///     the heaviest weather.
    /// </summary>
    internal const float SeaFoamCalm = 0.5f;

    internal const float SeaFoamHeavy = 0.8f;

    internal const float SeaFoamWaves = 6f;

    internal const float SeaFoamSeconds = 40f;

    internal const float SeaFoamSpacing = 20f;

    internal const float SeaFoamTurn = 16f;

    internal const float SeaFoamLightCalm = 0.35f;

    internal const float SeaFoamLightHeavy = 0.5f;

    internal const float SeaFoamThickFrom = 0.5f;

    internal const float SeaFoamThick = 0.8f;

    internal const float SeaFoamStormPace = 2.5f;

    /// <summary>How strongly the bubbles under breaking foam whiten the water around it and hide the bottom.</summary>
    internal const float BubbleHaze = 0.3f;

    /// <summary>How much less of the sky a patch roughened by a gust reflects, which shows it darker than the glassy water around it.</summary>
    internal const float RuffleShade = 0.35f;

    /// <summary>
    ///     Wakes behind creatures in the water: meters across the square kept around the camera and values across it,
    ///     and meters the camera moves before the square follows.
    /// </summary>
    internal const float WakeArea = 48f;

    internal const int WakeTexels = 192;

    internal const float WakeFollow = 8f;

    /// <summary>
    ///     The ripples a moving body makes: meters a second they run out at, seconds between two steps of working them
    ///     out and the most steps in one frame, the share kept each step, and meters a second the surface under a body
    ///     moving at full speed is pushed down at.
    /// </summary>
    internal const float WakeRippleSpeed = 1.2f;

    internal const float WakeRippleStep = 1f / 30f;

    internal const int WakeMostSteps = 3;

    internal const float WakeRippleKeep = 0.985f;

    internal const float WakePush = 0.25f;

    /// <summary>
    ///     The churned trail right behind a body: its width as a share of the body's, and seconds it takes to fade to a
    ///     third; and seconds after the last movement before the wakes are let go and nothing more is worked out.
    /// </summary>
    internal const float WakeTrailWidth = 0.6f;

    internal const float WakeTrailSeconds = 2f;

    internal const float WakeSettleSeconds = 8f;

    /// <summary>Strength below which a trail is gone: less than one step of the texture it is drawn from.</summary>
    internal const float WakeFaint = 0.002f;

    /// <summary>
    ///     Meters from the camera within which creatures make wakes; meters a second below which they make none and
    ///     at which their wake is strongest; meters moved in one frame that count as a teleport; and the narrowest and
    ///     widest wake in meters either side of the body.
    /// </summary>
    internal const float WakeRange = 60f;

    internal const float WakeSlowest = 0.4f;

    internal const float WakeFastest = 4f;

    internal const float WakeLongestStep = 5f;

    internal const float WakeNarrowest = 0.4f;

    internal const float WakeWidest = 3f;

    /// <summary>How much of what lies behind the foam it covers at most, and how bright it is against the material's foam color.</summary>
    internal const float FoamOpacity = 0.6f;

    internal const float FoamTint = 0.6f;

    /// <summary>
    ///     The brightness and cover of the freshest, most solid foam, against the cover and brightness above, which it
    ///     dims toward as it ages and fizzles out.
    /// </summary>
    internal const float FoamTintFresh = 0.95f;

    internal const float FoamOpacityFresh = 0.9f;

    /// <summary>How bright the foam is in the night's light against its daytime brightness, so it does not stand out in the dark.</summary>
    internal const float FoamNight = 0.35f;

    /// <summary>Texels across Living Sea's copy of the sun's shadow map, which its water is shadowed from.</summary>
    internal const int SunShadowSize = 2048;
}
