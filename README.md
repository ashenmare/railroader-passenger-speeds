# Passenger Speeds

**Nexus Mods** https://www.nexusmods.com/railroader/mods/2342

This is the source of Passenger Speeds 0.1.7. The ready-made zip is on the Nexus page.

Passenger trains get higher speed limits than freight on each track class, as on real railroads (FRA 49 CFR 213.9). The game has one speed per track class for every train, and with this mod a passenger train uses its own column.

THE SPEEDS (mph, per track class, and every passenger figure is a setting)

Class   Freight (the game)   Passenger (default)
1       10                   15
2       25                   30
3       40                   60
4       60                   80
5       80                   90
6 and up: the game's own 120, unchanged.

## What is a passenger train

At least 85% (a setting) of its cars are coaches or baggage cars, counting every car except locomotives and tenders. The mod uses the game's own car types for this, PB coaches and CB baggage cars. 6 coaches and 1 boxcar (86%) is a passenger train. 5 coaches and 1 boxcar (83%) is freight. A locomotive and tender alone is freight. Only cars coupled to each other count. A car standing beside the train does not. A coupling change shows within a second, and for that second the Auto Engineer's plan and the damage check can still use different figures.

## What it changes

- The Auto Engineer's plan. A passenger train is planned up to its passenger speed on each segment.
- The track tooltip. With a car of a passenger train selected, the limit line shows the passenger figure.
- The game's damage and derailment check. It uses the same speed, so a passenger train at its passenger speed is not damaged.
- Passenger cars' top speed. The game gives every car a random top speed of 75 to 84 mph, and past it a car drags, so a train could not reach the higher passenger speeds. With the mod a coach or baggage car in good condition (above 80%) can run your class 5 speed (90 by default), and a worn one is rated by the class of its condition (above 60% the class 4 speed, and so on down), but never below the game's own figure. Repair a car and its speed is back at once. A tender behind a steam locomotive takes the locomotive's top speed (see WHAT IS NOT CHANGED). With Rolling Stock Maintenance or Realistic Rail installed a car gets the highest figure of the mods, in any load order.
- Track wear. A passenger train at its passenger speed wears the track like freight at the freight speed (class 3 at 60 like class 3 at 40). On a curve it counts as two-thirds of its speed on class 3 (freight figure over passenger figure), and likewise on the other classes. Derailed cars and class 6 and up are as in the game.

## What still wins

The lowest limit applies, as in the game. That means a curve's own limit, a posted speed limit, and the railroad speed limit. The railroad speed limit is in the Company window and is 45 mph unless you change it. At 45 the Auto Engineer plans no faster than 45 and the tooltip shows 45, so raise it (5 to 100) to use the higher passenger figures. A train you drive yourself is judged by the passenger figure for damage whatever that limit says.

## What is not changed

Freight trains keep the freight speeds. The speed on signs and in the track class pickers, and the track capacity estimates, keep the freight figures.

One freight effect. The tender rule above applies to every steam locomotive while the mod is on, with or without a passenger car in the train. A tender takes its locomotive's top speed even when that is lower than the tender's own, and a car that is past its top speed drags more. So a steam freight train can run a little slower than without the mod. The mod never lowers any other freight car.

SETTINGS (Preferences > Mods > Passenger Speeds; they apply at once)

- Enabled (default on). Turned off, every train gets the game's own speeds.
- Passenger train at (% of cars), 1 to 100 (locomotives and tenders are not counted), default 85.
- Passenger speed for classes 1 to 5 (freight figure to 120 mph, defaults 15, 30, 60, 80, 90).
- Debug log (for bug reports), off by default (see DEBUG LOG).

## Multiplayer

Only the host needs it. The host plans and judges the trains, and the host's tooltip shows the figure. A joining player's tooltip shows the freight figure whether or not they have the mod. Not yet tried in a multiplayer game.

## If the game changes

The mod looks up every game member it needs when it loads. If one is missing it patches nothing and says so once in Player.log, and the game runs as before. If its hooks fail three times in a row, each less than ten minutes after the last, it stands down until the next world load.

## Changing mods in manage mods

When you tick or untick any mod and press Apply, the game unloads and loads every mod again. Passenger Speeds does not take its hooks out of the game when that happens: taking them out and putting them back while the game runs is what crashed other mods. It hooks in once when the game starts, and an unload only switches the hooks off, so unticking it gives you the game's own speeds at once, and ticking it again switches them back on. The hooks themselves stay until you restart the game. Player.log says "Passenger Speeds unloaded; its hooks stay until the game restarts" when it unloads. If you delete the mod's folder, restart the game to clear it.

## Debug log

Turn on Debug log in Preferences > Mods, reproduce the problem, and send the newest ashenmare-debug-*.log from Documents/Railroader/Logs with your report. It holds the settings, each train's count and answer, the limits used and the car each one was used for, the speed a passenger car's track wear was worked out at, and the passenger cars' top speeds. You can switch it on in the middle of a session and it starts with the settings and the top speeds as they are. The switch is one for all of our mods that have it, so the row here also shows on when you turned the log on in another of them. No names or paths.

## Install

Unzip so the PassengerSpeeds folder sits in Documents/Railroader/Mods, turn on Allow DLL Mods in Preferences > Features (Experimental section), then tick it in Main menu > Mods > Manage Mods. To update, unzip over the old folder. To remove it, untick it (restart the game to clear its hooks) or delete the folder. Nothing is written into your saves.

## Changes
0.1.0: First release.
0.1.1: Fixed: passenger trains wear the track like freight at the freight speed, not as speeding.
0.1.2: Fixed: passenger cars could not go faster than 75 to 84 mph, so the class 5 passenger speed was never reached. Their top speed now follows their condition, never below the game's own figure.
0.1.3: Changed: a tender behind a steam locomotive takes the locomotive's top speed, so steam freight can run a little slower. Changed: updated settings menu.
0.1.4: Fixed: a crash can no longer leave a broken debug switch file.
0.1.5: Fixed: the Debug log setting always shows whether the log is on, and saving another setting no longer switches the log off. Changed: the debug log says more (the car behind each limit, the speed a car's track wear was worked out at, each train's count as soon as the log is on, and the passenger cars' top speeds when the log is switched on).
0.1.6: Changed: changing mods in Manage Mods no longer unhooks and rehooks this mod; it hooks in once when the game starts, and unticking it only switches it off, ticking it again switches it back on.
0.1.7: Changed: the 0.1.6 entry above says what the mod does now, not that a problem is gone.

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
