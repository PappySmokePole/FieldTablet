# Field Tablet

An in-raid map for SPT that shows **your extracts**, **where your tasks are** and **where your teammates are**.
Press one key in raid and a tablet opens with a map of the level. Great if you're new to Tarkov, handy for everyone.

![Field Tablet map on Woods](docs/map-overview.png)

- **Map** drawn from the level itself the first time you play a map (a few seconds, shown as a progress bar),
  then saved, so later raids open it instantly. Labs and Factory also get a per-floor view, and inside any other
  building the tablet draws the floor you're on around you (once, then saved) so you see rooms and walls, not the roof.
- **Tasks**: your started tasks for this map, with pins where objectives and quest items are. Works with
  quest zones added by other mods. Objectives you complete in raid tick off.
- **Extracts** you can use (PMC or Scav), **airdrop** crates (orange), **teammates** (Fika) with their facing.
- **Waypoints** only you see, and **team markers** everyone in the raid sees (named, six types).
  Right-click or double-click the map for a quick menu: *Set waypoint*, *Set team waypoint*, or a named marker.
  Waypoints and markers also show in the world with their distance when the tablet is closed.

Works solo and in Fika co-op. Fika is optional.

## Install

Extract the zip into your SPT folder (the one with `EscapeFromTarkov.exe`). You get:

```
BepInEx/plugins/PappySmokePole-FieldTablet/PappySmokePole.FieldTablet.dll   (game client)
SPT_Runtime/user/mods/PappySmokePole-FieldTablet/PappySmokePole.FieldTablet.Server.dll (SPT server)
```

Both parts are needed. In Fika, every player installs the client part; the server part goes on the machine that
runs the SPT server. A Fika headless client does not need it.

## Use

| | |
|---|---|
| `M` | open / close the tablet (change it in F12 under *1. General*) |
| Drag, scroll wheel | move and zoom the map |
| Click a pin | details, and a button to put a waypoint on it |
| Right-click or double-click the map | menu: set waypoint, set team waypoint, named team marker |
| Right-click your own waypoint or marker | remove it |
| Toolbar | *Waypoint* and *Team marker* tools, *Center on me*, *Follow*, zoom, *Surface / This floor* on Labs and Factory, *Roof / Floor* inside buildings |
| `Esc` | close the menu, popup or tablet |

All settings are in the BepInEx F12 menu under **PappySmokePole-FieldTablet**.

## For add-on authors

`FieldTablet.TabletApi` lets another plugin draw on the map, take map clicks, show messages and match the
tablet's styles. It only uses Unity and .NET types, so it can be called through reflection and your plugin can
still load on machines without Field Tablet (for example a Fika headless). See the comments in `client/src/TabletApi.cs`.

## Build

Needs the .NET 10 SDK (the client targets .NET Framework 4.7.2 through reference packages, so it builds on any OS).

```
# client: point SptDir at an SPT install that has BepInEx and Fika
dotnet build client -c Release -p:SptDir="C:/SPT"

# server: point SptServerDir at the folder with SPT.Server.exe and its DLLs
dotnet build server -c Release -p:SptServerDir="C:/SPT/SPT_Runtime"
```

Instead of `SptDir`, the client can take `-p:GameRefs=folder` with these DLLs copied into one folder:
Assembly-CSharp, Comfort, Comfort.Unity, CommonExtensions, Newtonsoft.Json, Sirenix.Serialization,
UnityEngine (+ CoreModule, IMGUIModule, PhysicsModule, TerrainModule, TerrainPhysicsModule, TextRenderingModule,
InputLegacyModule, ImageConversionModule), 0Harmony, BepInEx, spt-common, Fika.Core.

## Code layout

```
client/src/
  Plugin.cs, Settings.cs, TabletApi.cs
  Raid/   what is in the current raid: tasks, zones, extracts, airdrops, teammates (Fika), marker sync, input blocking
  Map/    drawing the top-down map from the level geometry, and the on-disk cache
  Ui/     the tablet screen (TabletController.*.cs), textures and styles, world markers
server/src/
  FieldTabletRouter.cs   the two HTTP routes the client calls
  TabletQuestService.cs  started tasks for a map, with zones and quest items
  MarkerStore.cs         shared markers per raid (in memory)
```

## Changes

**1.1.0**: inside buildings the map shows the floor you're on (drawn once per area and floor, then saved in
`BepInEx\cache\FieldTablet\floors`). Saved maps from 1.0.0 are kept. The log now says when a raid ends and what the
map was doing when the tablet opened.

**1.0.0**: first public release.

## License

MIT, see `LICENSE`.
