# How do I try out the tides without waiting?

Turn on the game's dev commands (`devcommands` in the console, F5), then use
`livingsea` followed by what to force. It changes the sea in your game only: other players don't see it, nothing
is saved to the world, and it is all forgotten when you leave the world.

| Command | What it does |
|---|---|
| `livingsea weather storm` | The weather on the sea is a storm from now on, here and over the ocean: the sea draws back first, then floods. The sky, wind and waves around you turn stormy too. Also `clear`, `fog`, `heavyrain` and `neutral` (neutral leaves the sky as it is). |
| `livingsea weather off` | The world's weather again, on the sea and in the sky. A storm you forced still counts as one that has passed, so the sea rocks after it. |
| `livingsea tide -1` | Holds the tide at its lowest; `1` is its highest and `0` halfway. The weather still shapes it. `tide off` lets the clock decide again. |
| `livingsea moon 0` | Holds the moon new; `1` is full. Only does something while the tides follow WeatherOverhaul's moon. `moon off` lets the clock decide again. |
| `livingsea raise 0.5` | Raises the sea half a meter more, on top of everything else. |
| `livingsea lower 0.5` | Lowers it half a meter more. |
| `livingsea boss on` | Acts as if a boss fight were going on: the sea is dragged out. `boss off` ends it, and the sea comes back in a wave. |
| `livingsea frozen 1` | Acts as if the sea were frozen, so the tide fades out; `0` is not frozen at all. No ice is made. `frozen off` hands it back to the season mods. |
| `livingsea reset` | Forgets everything forced, the sky's weather too; the world decides again. |

`livingsea debug` lists what is forced, along with the water's state.

The settings still apply: with **Weather Tides** or **Boss Tides** off, forcing the weather or
a boss fight does nothing, and the command says so.

## Comparing with the game's water

`livingsea water game` draws the game's own water and waves instead of Living Sea's, and
`livingsea water ours` brings Living Sea's back. It needs no dev commands, changes your game
only, and lasts until you close the game. `livingsea water` on its own says which is drawn.

## Sending a snapshot with a bug report

`livingsea debug` works without dev commands. Besides what it prints, it writes everything
Living Sea knows about the water around you to `BepInEx/LivingSea-snapshot.log`: the view,
the sea, the weather, the settings, what each water surface is and how it is drawn, and what
changed the look of the water since the last snapshot. Add a few words to say what you see,
such as `livingsea debug the lake looks too dark`, and send the file along. The file from
the game's previous start is kept as `LivingSea-snapshot.prev.log`.
