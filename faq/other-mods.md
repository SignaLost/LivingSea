# Which mods does this work with?

## Tides

Living Sea is inspired by **Tides** by naexn and won't load beside it: both move the same
water. Remove Tides first.

## FarLands and SteadyFrame

Both build and draw grass on the graphics card, water lilies and cattails included, which
would leave those plants stuck where the game grew them. Living Sea tells their grass
system that lilies and cattails are not grass, so the game draws them itself and they
follow the tide; every other grass type stays on the graphics card. The log says so at
startup:

```
SteadyFrame 1.3.4: water lilies and cattails are left to the game's drawing so they follow the tide; other grass stays on the GPU.
```

The game thins grass out with distance and these mods do not. So that lilies and
cattails don't stand out, they are drawn whole as far out as these mods draw the grass,
for as long as one of them is drawing it.

If a later version of either renames what Living Sea hooks, the log says that instead, and
those plants stay put until Living Sea is updated. Nothing else breaks.

FarLands' far sea past the loaded area hangs off the game's own far sea, which Living Sea
moves, so the horizon follows the tide too.

## WeatherOverhaul

Its sea mist, height fog and rain splashes ask the game where the sea is. Living Sea
answers with the current level (the **Share Water Level** setting), so they follow the
tide. The base game never reads that value itself.

With its moon phases on, the tides follow its moon: see
[The moon, with WeatherOverhaul](tides.md). Living Sea also reads the biome's weather the same way WeatherOverhaul's forecast does, so the
two agree on what the weather is.

Its cloud shadow on the sea is kept off while Living Sea is on. It shades everything below
one flat sea height as if it were under water, so when a wave or the tide draws back, the
bare sand keeps a dark patch with a hard edge, and its sun glint check can leave a
see-through copy of the player beside you. Clouds still shade the land. Turning Living Sea
off gives the sea shadow back to WeatherOverhaul. The log says so at startup:

```
WeatherOverhaul 1.1.0: its cloud shadow on the sea is kept off, as it expects a still sea and leaves a hard line and a copy of the player on the shore.
```

## ValheimVisuals

Its water settings and underwater view read the height of the water around you directly,
so they follow the tide with nothing to set.

It restyles the water (shine, ripples, refraction) only every few seconds, so water that
has just loaded would look plain for a moment, as darker or lighter squares next to the
rest. Living Sea asks it to style new water as soon as it loads, and Living Sea's own
ponds, lakes and far waves always take the same style as the water around them. The log
says so at startup:

```
Valheim Visuals 1.4.10: newly loaded water is given its water style at once.
```

## Valheim Community Patch and Community Patch Extras

No overlap. Shore Wave Height in Community Patch Extras calms the waves near shore on top
of whatever height the tide has the sea at.

## Expand World Size

The rim of the world and the Deep North are found where your world really has them. Living
Sea reads the world's size and stretch from Expand World Size, and asks the game itself
where the Deep North begins, which Expand World Size has already moved. The log says so at
startup:

```
Expand World Size 1.46: the rim and the Deep North follow its world size.
```

## Seasons and Seasonality

As the sea freezes the tide fades out, and the water returns to the height the ice is
built at. Seasonality's hooks are carried over from Tides and haven't been tested against
its latest version yet.

## Mods that place things by the sea level

With WeatherOverhaul installed, **Share Water Level** writes the current level where the
game keeps its sea level. The base game never reads that value, but if another mod reads it
to place objects or generate the world, they could come out at the tide's height instead
of the shoreline. Turn the setting off if that happens; WeatherOverhaul's fog then stays at
the shoreline. Not checked against Expand World Data.

## Worldhalla and Riverheim

Worlds made by another generator keep their biomes somewhere else than the base game does. With Worldhalla loaded,
Living Sea asks the world's own biome map where the Deep North is. On any world, the sea's rim is taken from how far
out the water is drawn, so a larger world's rim is found even when Expand World Size is not what made it larger.
