# Passenger Speeds

**Nexus Mods** https://www.nexusmods.com/railroader/mods/2342

This is the source of Passenger Speeds 0.1.1. The ready-made zip is on the Nexus page.

Passenger trains get higher speed limits than freight on each track class, as on real railroads (FRA 49 CFR 213.9). The game has one speed per track class for every train; with this mod a passenger train uses its own column.

THE SPEEDS (mph, per track class; every passenger figure is a setting)

Class   Freight (the game)   Passenger (default)
1       10                   15
2       25                   30
3       40                   60
4       60                   80
5       80                   90
6 and up: the game's own 120, unchanged.

## What is a passenger train

At least 85% (a setting) of its cars are coaches or baggage cars, counting every car except locomotives and tenders. The mod uses the game's own car types for this: PB coaches and CB baggage cars. 6 coaches and 1 boxcar (86%) is a passenger train; 5 coaches and 1 boxcar (83%) is freight; a locomotive and tender alone is freight. Only cars coupled to each other count; a car standing beside the train does not. A coupling change shows within a second; for that second the Auto Engineer's plan and the damage check can still use different figures.

## What it changes

- The Auto Engineer's plan: a passenger train is planned up to its passenger speed on each segment.
- The track tooltip: with a car of a passenger train selected, the limit line shows the passenger figure.
- The game's damage and derailment check: it uses the same speed, so a passenger train at its passenger speed is not damaged.
- Track wear: a passenger train at its passenger speed wears the track like freight at the freight speed (class 3 at 60 like class 3 at 40). On a curve it counts as two-thirds of its speed on class 3 (freight figure over passenger figure), and likewise on the other classes. Derailed cars and class 6 and up are as in the game.

## What still wins

The lowest limit applies, as in the game: a curve's own limit, a posted speed limit, and the railroad speed limit. The railroad speed limit is in the Company window and is 45 mph unless you change it. At 45 the Auto Engineer plans no faster than 45 and the tooltip shows 45; raise it (5 to 100) to use the higher passenger figures. A train you drive yourself is judged by the passenger figure for damage whatever that limit says.

## What is not changed

Freight trains. The speed on signs and in the track class pickers, and the track capacity estimates: they keep the freight figures.

SETTINGS (Preferences > Mods > Passenger Speeds; they apply at once)

- Enabled (default on). Off: every train gets the game's own speeds.
- Passenger train at (% of cars), 1 to 100 (locomotives and tenders are not counted), default 85.
- Passenger speed for classes 1 to 5 (freight figure to 120 mph; 15, 30, 60, 80, 90).
- Debug log (for bug reports), off by default (see DEBUG LOG).

## Multiplayer

Only the host needs it. The host plans and judges the trains, and the host's tooltip shows the figure; a joining player's tooltip shows the freight figure whether or not they have the mod. Not yet tried in a multiplayer game.

## If the game changes

The mod looks up every game member it needs when it loads. If one is missing it patches nothing and says so once in Player.log, and the game runs as before. If its hooks fail three times in a row, each less than ten minutes after the last, it stands down until the next world load.

## Debug log

Turn on Debug log in Preferences > Mods, reproduce the problem, and send the newest ashenmare-debug-*.log from Documents/Railroader/Logs with your report. It holds the settings, each train's count and answer, and the limits used. No names or paths.

## Install

Unzip so the PassengerSpeeds folder sits in Documents/Railroader/Mods, turn on Allow DLL Mods in Preferences > Features (Experimental section), then tick it in Main menu > Mods > Manage Mods. To update, unzip over the old folder. To remove it, untick it or delete the folder: nothing is written into your saves.

## Changes
0.1.0: First release.
0.1.1: Fixed: passenger trains wear the track like freight at the freight speed, not as speeding.

## Building

Needs the .NET SDK (8 or newer) and a Railroader install for the game's dlls. Point the build at the game's
Managed folder (`Railroader_Data/Managed`) with a property or an environment variable.

```
dotnet build PassengerSpeeds.csproj -c Release -p:ManagedPath="<game folder>/Railroader_Data/Managed"
```

or set `RAILROADER_MANAGED` to that folder once and run `dotnet build PassengerSpeeds.csproj -c Release`. The build stops with a
message if the folder is missing. NuGet brings in Harmony and the .NET Framework reference assemblies.

The output is `bin/Release/PassengerSpeeds.dll` and `bin/Release/0Harmony.dll`. To try it, put both beside `pack/Info.json`
in a folder named `PassengerSpeeds` under `Documents/Railroader/Mods`, and turn on Allow DLL Mods in Preferences.

## License

MIT, see LICENSE.

Making a Railroader mod? Use our settings menu in yours: https://github.com/ashenmare/railroader-mod-settings
Made with AI assistance (Claude), every release reviewed and audited in game by a human.
