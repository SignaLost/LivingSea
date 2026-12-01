# How do the tides work?

## Where the water goes

The game builds its world around a sea level of 30 m: shorelines, beaches and swamps are
all drawn to it. Living Sea measures everything from there.

```
water = 30 + Ocean Offset + tide × (Rise or Fall) + flood + the world
```

The tide runs from -1 to 1. Above 0 it is multiplied by **Rise**, below 0 by
**Fall**, so the two can be set apart: a gentle rise and a long fall, say.

With the defaults the tide alone keeps the water between 28 and 30 m, around 29 m.

## Spring and neap tides

The tide adds five real tide components. The moon's main tide comes every
12 h 25 min, so high water is about 50 minutes later each day. The sun's comes every 12
hours exactly. When the two line up the tides are big (spring tides), and when they work
against each other the tides are small (neap tides), about 15 in-game days from spring to
spring. Two smaller once-a-day components make the two high tides of a day unequal.

The sun's share is fixed to the clock so that it peaks at 20:00. Spring tides are when the moon's tide lines up with it, so the biggest tides
always have their high water at eight in the evening and eight in the morning. On other
days the hour wanders.

The tide is scaled so the rise and fall you set are never passed: spring tides come close,
ordinary high tides reach about 60% of the rise, and neap tides about a third.

One in-game day is 20 real minutes at the game's default length. Sleeping skips the night,
and the tide jumps to wherever it would be by morning.

## The moon, with WeatherOverhaul

The base game's moon is always full. WeatherOverhaul gives it phases over 30 in-game days,
the same for every player. With it installed (and its `MoonPhases` setting on), the moon
is laid over the tide described above. Nothing is replaced:

- **Spring tides fall on the full and new moon**, as on a real coast, in place of running
  on their own 15-day count.
- **The moon sets how large the tides may be:** all of the rise and fall at the full moon,
  a tenth of it at the new moon, and in between at the half moons,
  when the neap tides come.
- So the biggest tides of the month are the full moon's, with high water at eight in the
  evening, and at the new moon the sea barely moves.

`livingsea debug` in the console says how lit the moon is. Turn **Moon Tides** off under
`4. Compatibility` to leave the moon out. Every player needs WeatherOverhaul for moon
tides, or they see the sea at different heights.

## Weather

| Weather | What the sea does |
|---|---|
| Storm | Draws back by half of **Fall** for about an in-game hour and a half, then floods by **Flood Multiplier** × **Rise** on top of the tide |
| Heavy rain | Floods half as high as a storm |
| Light rain, swamp rain | Nothing |
| Fog | Holds at high tide |
| Clear | Follows the sun (below) |
| Snow, ash, anything else | Nothing |

**Clear skies.** The tide keeps the sun's hours: fully out at dawn, swinging between half
low and half high through the day, half high from evening through the night, and falling
away again before sunrise. With WeatherOverhaul's moon, the moon sets how far: all the way
out at dawn and in at night at the full moon, about half at the half moons as without it,
and a tenth at the new moon.

**After a storm** the sea rocks: it swings up and down by up to a third of that storm's flood, once
every two in-game hours, each swing smaller than the last, as an enclosed sea does when the
wind drops.

**Whose weather.** Each biome has its own weather. The tide reads the land around you and
the ocean, and mixes them by **Local Weather Share**: half each by default, so a storm over
your shore with a quiet ocean floods half as high as one that has both.

The land's weather is not read from the one biome you stand in. That would flip the moment
you crossed a biome's edge, and two players a few steps apart on either side of it would
see the sea at different heights. It is read at fixed points a kilometer apart across the
world, each speaking for the land biome found most around it, and mixed by how near you
are to each. So a storm over a shore floods that shore in full, reaches some way out to
sea, and fades with distance, and players within sight of each other share nearly all of
the same mix. In testing, a player on the shore and another 160 m out to sea never
differed by more than 20 cm, and by more than 10 cm only a few percent of the time.

**How fast.** The sea gets most of the way to what new weather asks within an in-game
hour and a half. A weather spell lasts about 13 in-game hours.

**Which weather is which** is set by name under `2. Weather`, in the **Storm Weather**,
**Heavy Rain Weather**, **Fog Weather** and **Clear Weather** lists. Weather in none of
them leaves the tide alone, which is how light rain, the swamp's rain, snow and the
Ashlands' weather are left out. Add another mod's weather by putting its name in a list;
the game's `env` console command shows every name, and `livingsea debug` shows the weather here
and over the ocean and what each counts as.

The game picks weather with a random number seeded by the time, so any machine can work
out any biome's weather at any moment. A player who joins in the middle of a storm sees
the same sea as everyone else, with nothing sent between them. Weather forced by a boss fight or a raid isn't read.

## The world

Each of these can be turned off under `3. World`.

| Setting | What it does |
|---|---|
| Worlds Edge | The sea pours off the rim of the world. Over the last 1000 m before the rim it falls by 1.5 m. |
| Ashlands | The sea boils away in the Ashlands and lies half a meter lower there, starting 300 m short of them. |
| Wind | Wind over a closed sea piles the water up downwind and draws it down upwind: by half a meter at the rim in the strongest wind, and not at all at the center of the world. |
| Serpent Breath | A slow swell of several days that draws the sea down by up to 15 cm and lets it back. It never lifts the sea. |
| Boss Tides | While a boss's forced weather is over you the sea is dragged out by 1.5 m over 20 seconds. When the fight ends it returns in one wave half as high. |

The rim, the Ashlands and the wind go by where you are standing, so
players together see the same sea and players far apart see their own.

**The Deep North** is not a setting. Its sea is frozen, and the game lays the ice at its
own sea level. So in the Deep North the sea can rise but never fall: it stays at the ice
or washes up to 0.3 m over it, and never drops away and leaves the ice hanging. The hold
eases in over the last 500 m before the border.

**Boss Weather**, under `2. Weather`, lists the forced weathers that count as a boss fight.
The Queen is fought underground and is left out.

## Water lilies

Lilies grow in the shallows of the sea's average level (**Ocean Offset**) and float on the
real one. Each frame they are set
to the current water height; where the tide has gone out from under one, it rests on the
ground below. Another mod's floating plants can be added under **Water Lily Materials**.

## Cattails

The game grows cattails at the water's surface. Here they are rooted: each stands on the
ground under it, whatever the tide is doing. When the water rises past the middle of a
plant, the plant lifts off the bottom by as much as the water stands above its middle, up
to 0.4 m and no further. A tall cattail needs deeper water to lift than a short one. Other
mods' reeds can be added under **Cattail Materials**.

## Where water plants grow

The game grows lilies and cattails by height against its fixed sea level of 30 m. With the
sea a meter lower on average, that would leave many of them on dry ground. Their growing
heights are moved by **Ocean Offset**, so they grow in the same depth of water as in the
base game, measured from the sea's average level. Changing **Ocean Offset** regrows the
grass around you. With both **Water Lilies** and **Cattails** off, the game's own heights
are used.

## Waves and the shore

The game sizes waves by how deep the sea bed lies under its fixed sea level, worked out
once per piece of water. Here the depth is kept in step with the tide, so a bay that has
drained to knee height stops throwing open-sea waves.

**Wet Shore**, under `3. World`, moves the height below which the ground looks dark and
damp to the current water level. The damp look reaches up to 25 cm above the water, but
only about a meter in across flat ground, and rises and falls with the tide and floods.
Ponds and lakes have damp shores at their own level.
The beach sand stays where the game puts it. Turn it off to keep the game's fixed line at 30 m. It works on
Direct3D 11, and only on ground drawn by the game's own terrain shader: where another mod
draws the ground with its own, the game's fixed line stays.

## Swamp mud

Walking on swamp ground below 29.9 m slows you as wading water that deep would, even when
the tide has drained it. Below the water line, the game's own wading slowdown applies as
usual, and the slower of the two wins.
