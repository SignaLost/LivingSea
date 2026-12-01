# How do I install and configure it?

## Installing

1. The easiest way is a mod manager, which also installs what Living Sea needs: the
   BepInEx pack and **Jotunn**. To install by hand, install those yourself, then unzip
   Living Sea into its own folder in `BepInEx/plugins`.
2. Start the game once. This creates the settings file:
   `BepInEx/config/NullSignal.LivingSea.cfg`.

Remove **Tides** (naexn) first. Both mods move the same water, and Living Sea won't load
together with it.

## Multiplayer

Every player on a server needs Living Sea, and so does the server. The first two numbers
of the version (like 1.0) must match.

## Settings

Changes to the settings apply right away, even while the game is running, whether you
make them in game or in the settings file. On a server, every setting but
**Verbosity** and **Share Water Level** comes from the server.
