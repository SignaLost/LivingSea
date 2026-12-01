# Changelog

## 1.0.0

- First release, for Valheim 1.0.31.
- Spring and neap tides: the sea sits 1 m below the shoreline on average, reaches it at
  the biggest high tides and drops 2 m below it at the lowest. Separate settings for how
  far the tide rises and falls. The biggest tides have their high water in the evening.
- With WeatherOverhaul, its moon is laid over the tide: spring tides on the full moon,
  nearly still at the new moon.
- `livingsea` in the console (with dev commands) forces the weather, tide, moon, a boss
  fight, freezing or the sea's height for testing, as `livingsea weather storm` and so on.
  Forced weather also changes the sky, wind and waves around you. Only your game sees it,
  and it is forgotten when you leave the world.
- With WeatherOverhaul, its cloud shadow on the sea is kept off while Living Sea is on, as
  it left a hard dark line on the shore and a see-through copy of the player beside you.
  Its cloud shadows on land stay.
- The world's own pulls: the sea falls at the rim, sinks in the Ashlands, never drops below the
  Deep North's ice, tilts with the wind, rocks after storms, breathes over days, and is
  dragged out by boss fights.
- The weather shapes the tide: storms draw the sea back and then flood, heavy rain floods
  half as high, fog holds a high tide, and under clear skies the tide follows the sun.
- Water lilies float on the tide every frame, and rest on the ground when it drains.
- Cattails stay rooted to the ground, lifting slightly in deep water.
- Lilies and cattails grow from 30 cm below the sea's average level to 30 cm above it.
- Waves follow the depth the tide leaves.
- Water looks as deep as it really is from any angle: the edge of shallow shore and pond water
  no longer changes shape as you look across it, and it darkens only a little more the flatter
  you look, as real water does. Waves that rise above your eye stay solid water instead of
  turning see-through.
- The flatter you look across the water, the more it mirrors the sky and the less of the bottom
  shows through, so seen from the surface it no longer looks like tinted glass.
- The foam line around rocks, posts and creatures in the water only draws where the water touches
  them: not on waves in front of them, and not as a line across the water at the height of your eyes.
- With depth of field on, the water is blurred by how far away it is, not by how far away the
  bottom or the sky behind it is.
- The sea's surface stays calm with only gentle variation in ordinary weather and turns rough,
  with darker gusty patches, only as the wind rises toward a gale. Ponds and lakes lie glassy in a
  light wind and ripple only as it picks up, never as much as the sea.
- The water mirrors the land, trees, sky and clouds the camera can see, drawn in the same
  pixels as its light. The new **Render Quality** setting (Low, Medium, High) sets how much
  work the reflections take; Low mirrors only the sky. Your own character is left out of the
  reflections.
- The foam scattered over the open sea is now large, spread-out pockets of light, wispy foam,
  softer than the foam of waves and wakes. They ride the water and drift only with the waves,
  never with the wind, slowly turn their wisps about (faster in rough weather), and grow more
  and larger as the wind and waves build; in strong weather their middles thicken into foam like
  a wave's, still spread out.
- Foam fades in and out pixel by pixel, each pixel thinning into the water's color, instead of
  being wiped away from one side.
- Where foam of different kinds meets, it adds up to denser foam and thins back as they part,
  instead of one being drawn over the other.
- The ground's damp look follows the tide while the beach sand stays in place (Wet Shore).
  It reaches up to 25 cm above the water but only about a meter across flat ground, rises
  and falls with the tide and floods, and ponds and lakes have damp shores at their own level.
- Waves are drawn a little past the game's wave distance and die down there, so the near
  sea meets the far sea without a seam.
- Small, shallow water that land closes in is left dry outside the swamp.
- Ponds and lakes the sea cannot reach fill to the rim of their own basin, stay at that
  level and have no waves; lilies and cattails on them stay with them. A storm's flood
  raises them as far as their banks, and when the sea comes over a pond's rim the pond
  rises with it. Water drains away and fills in instead of appearing, and where a pond
  becomes sea or sea becomes a pond, the water moves from one level to the other. The
  water around you as you enter a world does not drain or fill in; it is put where it
  belongs.
- Lakes and inlets that only a narrow channel joins to the ocean have smaller waves.
- Lakes are told from the sea by looking at the whole world, so a large lake no longer
  turns into sea and back as you travel along it. Lakes around you are worked out while
  the world loads, and the whole world's heights are saved (in
  `BepInEx/cache/LivingSea/worlds`), so on later visits every lake is known at once.
- On a world generated through Worldhalla (Riverheim), the Deep North is read from the
  world's own biomes.
- Swamp mud slows you on drained swamp ground.
- Works with FarLands and SteadyFrame (lilies and cattails keep following the tide while all
  other grass stays on the GPU), WeatherOverhaul (sea mist and fog follow the tide) and
  ValheimVisuals.
- With Valheim Visuals, newly loaded water takes its water style at once instead of
  showing as plain squares for a few seconds, and ponds, lakes and far waves always match
  the water around them.
- With FarLands or SteadyFrame drawing the grass, water lilies and cattails are drawn as
  far out and as thick as the grass around them.
- Less work while you travel: the Deep North is felt out only as you move, new plant
  patches are measured faster, and the sea's tiles move in steps of 5 mm.
- Settings changed in the settings file apply while the game is running.
- A Verbosity setting for how much it writes to the log.
- The sea is drawn with Living Sea's own water, in a pixelated look in the game's palette,
  with waves that boats and swimmers ride. A swell runs with each world's own sea current,
  which turns a little from day to day, so the sea is never flat; the wind adds its own
  waves, spread around its direction: a breeze leaves the sea calm, and a strong wind or a
  storm piles them up into large, sharp-crested seas.
  Waves shrink as the water gets shallower toward the shore, the longest first, but still
  run up and down the beach: a small island's shores keep more of them than a large land
  mass's. The surface is covered in fine, constantly moving ripples, pixel for pixel on the
  same grid as the sand, that bend the view of the bottom and catch the sun in small, quick
  glints; they ride back and forth with each passing wave, as foam does. Gusts ruffle the
  water in patches that drift with the wind, darker than the glassy water between them; the
  stronger the wind, the more of the surface they cover.
  Waves break as they reach water about as shallow as they are high, in a narrow band along
  the shore to suit Valheim's small beaches, leaving a wash of foam that opens into a net of
  lace, its holes widening as it ages. The sea's shores always keep a band of foam where the
  water touches the land, thin for small waves and wide and solid for heavy ones; beyond it,
  small waves leave little that soon fades, bigger ones foam that reaches further and lasts
  longer, and heavy waves lace that still lies there when the next ones break. Foam floats on the water and moves only with it: the
  wind moves it only through the waves. Foam has a little body: the sun lights the sides of
  its clumps and strands and leaves the hollows in shade (gently on solid fresh foam, more as it
  breaks up), the water shows through where it
  is thin, and foam is brightest where it is fresh and solid, dimming as it fizzles out. On a rough sea foam piles along the edge of the wash.
  Waves follow the real depth of the water near you, so sheltered bays and coves get their waves, and no wave
  stands taller than the water under it: over sandbanks, reefs and shallow shores they break into white water that
  follows their crests and dies down as they go. Waves heading at a shore come in toward it, crash, and send the water running up the sand and draining back, farther
  the bigger they are, as a thin sheet lying on the sand, every stretch of shore together, whose edge warbles unevenly, most as it pulls
  back: white comes in
  as each wave starts forward, a thin line runs up
  the beach with a tail of lace blending out behind it, and as the water pulls back the tail fades and the edge leaves
  foam on the sand that fizzles quickly. Where waves mostly run along
  the shore, as on a river, the water runs only a little way up it. Ponds and lakes get none of this. Out at sea, crests start breaking into
  whitecaps from a gentle breeze up, far more of them the stronger the wind: the tallest part of a crest breaks along
  its whole length, following the curves of the crests running with it and joining crests that lie close together,
  fading down its sides; bright white sits forward of the top and hangs over the front, turning to dimmer foam that
  fizzles as it runs down the front and sides, faint thin streaks of foam rush up the face from the trough ahead, and a short trail behind has fizzled out by the
  trough.
  Ponds and quiet water get a calm, thin line of foam along their edges and around rocks,
  posts, ships, creatures and players standing in them. Foam dims with the light, so it
  doesn't glow at night. Creatures and players moving through water leave wakes: a V of
  ripples spreading behind them and churned water right behind the body. The water takes
  the shadows of the land, trees, buildings and ships, from the sun and the moon. Where the
  ground under far water has not loaded yet, its depth is worked out from the world itself,
  so breaking waves and foam don't stop along straight lines.
  `livingsea water game` shows the game's water instead, for comparing.
- `livingsea debug` in the console shows the water level and what is driving it, and writes
  a description of the water around you to `BepInEx/LivingSea-snapshot.log` for bug reports.
