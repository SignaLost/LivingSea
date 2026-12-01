# Living Sea

A sea for Valheim that is alive in its world. It rises and falls through spring and neap
tides. Storms draw it back and then flood the shore, fog holds it high, and under clear
skies it follows the sun. It pours off the rim of the world, sinks in the Ashlands, tilts
with the wind, and shrinks from the Forsaken. Water lilies float on it, and settle on the
mud when it goes out from under them.

Living Sea is inspired by **Tides** by naexn and won't work together with it. It is a
fresh rewrite for Valheim 1.0.31, not a copy.

## How the tide behaves

By default the sea sits **1 m below the shoreline** on average. The biggest high tides
come up to the shoreline and the lowest tides go 2 m below it, so beaches, docks and
swamps change through the day without the sea climbing past the land the game drew.

**Spring and neap tides.** High tides come about every 12 hours of game time, 10 real
minutes, and the hour moves from day to day. About every 15 in-game days the tides swing
between big spring tides and small neap tides. The high water of a spring tide always
comes at eight in the evening, so the biggest tides arrive at dusk.

**The moon, with WeatherOverhaul.** WeatherOverhaul gives the moon phases, and with it
installed the moon is laid over all of this: the spring tides fall on the full moon, and
the moon sets how large the tides may be, whole at the full moon and nearly still at the
new moon.

**Weather.** The sea answers to the sky:

- **Storms** draw the sea back as they arrive, then flood: the water rises by a full
  high-tide rise on top of the tide, so a storm on a high tide puts the shore under water.
- **Heavy rain** floods half as high. Light rain, and the swamp's endless drizzle, do
  nothing.
- **Fog** holds the sea at high tide for as long as it lasts.
- **Clear skies** hand the tide to the sun: fully out at dawn, swinging between half low
  and half high through the day, and half high from evening through the night. With
  WeatherOverhaul's moon, the moon decides how far: all the way out and in at the full
  moon, barely at the new moon.
- **Snow** and the Ashlands' weather leave the tide alone.
- **After a storm** the sea rocks up and down for a few hours before it settles.

The tide listens to the weather of the land around you and the weather out over the
ocean, half each by default, and takes about an in-game hour and a half to follow a
change. The land's weather is read as a smooth field across the world, so players near
each other see the same sea even when they stand in different biomes.

**Frozen seas.** With **Seasons** or **Seasonality**, the tide fades out as the sea
freezes and the water goes back to where the game builds its ice.

## Features

**Floating water lilies.** Lilies move with the water every frame. Where the tide drains
away they rest on the ground, and they lift off again as it comes back.

**Rooted cattails.** Cattails stand on the ground instead of floating at the surface. Only
when the water climbs past the middle of the plant does it lift a little off the bottom,
and never far.

**Plants that grow where the sea is.** Lilies and cattails grow in the shallows of the
sea's average level, not where the game's fixed sea level would have had them.

**Waves that know the depth.** Waves calm in water the tide has made shallow and grow
where it has made it deep.

**A wet shore that follows the tide.** The ground's dark, damp look moves with the tide and floods, and runs along the shores of ponds and lakes at their own level. The beach sand stays where it is.

**Swamp mud.** Swamp ground that would be under water at the game's sea level stays mud
at low tide, and slows you the way wading does.

**Same sea for everyone nearby.** The level comes from the world clock and the weather,
which every machine works out the same way, so players in the same biome see the water at
the same height without the server sending anything. The settings come from the server.

**Console readout.** `livingsea debug` in the console (F5) prints the water level, the
tide and what the weather is doing to it, and writes a description of the water around you
to `BepInEx/LivingSea-snapshot.log` to send with a bug report.

**Its own water.** Living Sea draws the sea with a water shader of its own, in a pixelated
look that keeps the game's palette, with waves that boats and swimmers ride. A swell runs
with the world's sea current even in a calm; the wind adds waves of its own around its
direction, and a storm makes the sea steep and choppy. Waves shrink toward the shore as the
water gets shallow but still run up and down the beach, more of them around a small island
than along a large land mass. Fine, moving ripples cover the surface on the same pixel grid
as the sand, bending the view of the bottom and catching the sun in small glints, and gusts
ruffle the water in drifting patches. Waves break in a narrow band along the shore and
leave foam that opens into lace, which in the surf lasts until the next waves break; foam
moves only with the water it floats on and has a little body, lit and shaded by the sun. Waves come in toward the shore,
crash and run up the sand and back, farther the bigger they are, while waves running along a shore leave only a thin line. Out at sea the
tallest crests break into whitecaps as the wind rises, leaving a short trail, blown into streaks in a gale. Ponds and quiet water get a calm
line of foam along their edges and around anything standing in them, and creatures and
players leave a V of ripples and churned water behind them as they swim. The water is shadowed by the
land, trees, buildings and ships like everything else. `livingsea water
game` in the console shows the game's water instead, for comparing, and `livingsea water
ours` brings Living Sea's back.

**Trying things out.** With dev commands on, `livingsea weather`, `tide`, `moon`, `raise`,
`lower`, `boss` and `frozen` force the weather, tide, moon, a boss fight, freezing or the
sea's height, so you can see what they do without waiting. See
[How do I try out the tides without waiting?](faq/testing.md)

## Settings

All in `BepInEx/config/NullSignal.LivingSea.cfg`, or in-game with a configuration
manager. Everything but **Verbosity**, **Render Quality** and **Share Water Level** comes from the server.

| Section | Setting | Default | What it does |
|---|---|---|---|
| General | Enabled | on | Turns the mod on or off |
| | Verbosity | Low | How much the mod writes to the log: Low, Medium or High |
| | Render Quality | High | How detailed the water's reflections and other heavy effects are: Low, Medium or High. Lower it if the game runs slowly |
| | Ocean Offset | -1 | Average sea level, in meters from the shoreline |
| | Rise | 1 | Meters the highest tides rise above the offset |
| | Fall | -1 | Meters the lowest tides fall below it |
| Weather | Weather Tides | on | Weather shapes the tide |
| | Flood Multiplier | 1 | Storm flood height, as a multiple of Rise |
| | Local Weather Share | 0.5 | The weather of the land around you against the ocean's |
| | Storm, Heavy Rain, Fog, Clear, Boss Weather | | Which weather counts as what, by name |
| World | Worlds Edge | on | The sea lies lower toward the rim |
| | Ashlands | on | The sea lies lower in the Ashlands |
| | Wind | on | Wind tilts the sea |
| | Serpent Breath | on | The sea slowly sinks and returns |
| | Boss Tides | on | Boss fights drag the sea out |
| | Water Lilies | on | Lilies float on the tide |
| | Water Lily Materials | clutter_waterlilies | Which clutter counts as lilies |
| | Cattails | on | Cattails stay rooted, lifting slightly in deep water |
| | Cattail Materials | vass | Which clutter counts as cattails |
| | Swamp Mud | on | Drained swamp still slows you |
| | Wet Shore | on | The ground's damp look follows the tide |
| Compatibility | Moon Tides | on | WeatherOverhaul's moon sizes the tides |
| | Share Water Level | on | WeatherOverhaul's mist and fog follow the tide |

More in the FAQ: [How do the tides work?](faq/tides.md) and
[How do I install and configure it?](faq/installing.md)

## Compatibility

Works with **FarLands**, **SteadyFrame**, **ValheimVisuals**, **WeatherOverhaul**,
**Expand World Size**, **Valheim Community Patch** and **Community Patch Extras**. See
[Which mods does this work with?](faq/other-mods.md) for what each needs.

Every player on a server needs Living Sea, and the same minor version.

## Credits

Thanks to naexn, whose **Tides** showed what tides in Valheim could feel like.
