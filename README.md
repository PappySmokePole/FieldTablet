# Field Tablet

An in-raid map for SPT that shows **your extracts**, **where your tasks are** and **where your teammates are**.
Press one key in raid and a tablet opens with a map of the level. Great if you're new to Tarkov, handy for everyone.

## Which version do I download?

| Your SPT version | Download | Open key |
|---|---|---|
| **SPT 5.0.x** | **3.3.1** or newer (3.x) | `J` |
| SPT 4.1.x | **1.4.1** (the last 1.x release) | `M` |

The 3.x versions only work on SPT 5.0 and the 1.x versions only work on SPT 4.1. They don't mix, so grab the one that
matches your SPT. New features only go into the 5.0 version. The 5.0 code is on `main`, the 4.1 code is tagged `v1.4.1`.

![Field Tablet map on Woods](docs/map-overview.png)

- **North is up**: the map is turned so north is at the top on every map (same layout as the usual community maps).
- **Map** drawn from the level itself the first time you play a map (a few seconds, shown as a progress bar),
  then saved, so later raids open it instantly. Labs and Factory also get a per-floor view.
- **Tasks**: your started tasks for this map, with pins where objectives and quest items are. Works with
  quest zones added by other mods. Objectives you complete in raid tick off.
- **Extracts** you can use (PMC or Scav), **airdrop** crates (orange), **teammates** (Fika) with their facing.
- **Waypoints** only you see, and **team markers** everyone in the raid sees (named, six types).
  Right-click or double-click the map for a quick menu: *Set waypoint*, *Set team waypoint*, or a named marker.
  Waypoints and markers also show in the world with their distance when the tablet is closed.
- **Building interiors**: inside a building the map shows the walls around you at your floor, like an evacuation
  plan. Worked out the first time you're in each spot, then saved. On by default, turn it off in F12.
- **Bodies** where players and bots died (grey X). On by default.
- **Bosses and bots** (scavs, PMC bots, raiders, cultists, Goons), each with its own icon. These are **off by
  default**. Turn on *Show bosses* and *Show other bots* in F12 under *3. Map* if you want them.
  Hover any icon to see who it is, and hit *Guide* on the toolbar for what every icon means.
- **Mark enemies** (**off by default**): turn on *Mark enemies* in F12 under *2. Markers*. Then right-click the map
  and pick *Mark enemy (only you)* or *Mark enemy for team*, or set a key for each and press it while aiming at
  someone. If there's an enemy there the mark sticks to them and moves with them until they die, otherwise it marks
  the spot. Marks go away on their own after 90 seconds (change it in F12). Team marks show up for your mates the next
  time they open their tablet.
- **Minimap** (**off by default**): turn on *Show minimap* in F12 under *7. Minimap* for a small north-up map on
  screen while the tablet is closed. To move or resize it, open the tablet and click *Move minimap* on the toolbar, then
  drag it, drag its corner, or scroll over it to zoom.
- **Compass** (**off by default**, 5.0 only): turn on *Show compass* in F12 under *8. Compass* for a strip at the top of
  the screen with your heading, tasks, extracts and waypoints. To move or resize it, open the tablet in raid and click
  *Move compass* on the toolbar, then drag it, drag its bottom-right corner to change the size, or scroll over it to make
  it wider or narrower. *Reset to default* puts it back. The same settings are in F12.
- **Hold to peek**: hold the open key to look at the map while you keep moving, let go to close it. A quick tap
  opens it as usual.
- **Make it yours** in F12: a size and an icon for every marker type, colours for bots from other mods (RUAF, UNTAR
  and so on), and task names on or off.
- **Your own icons**: open the tablet's *Guide* and click *Open my icons folder* (or tick *Open my icons folder* in
  F12 under *6. Marker icons*). Put PNGs in there named after the marker they replace, like `scav.png`, `boss.png`,
  `extract.png` or `task.png`, then restart the game. The `HOW-TO.txt` in that folder lists every name.

Works solo and in Fika co-op. Fika is optional.

## Install

Extract the zip into your SPT folder (the one with `EscapeFromTarkov.exe`). For SPT 5.0 (3.x) you get:

```
BepInEx/plugins/Pappy-FieldTablet/Pappy.FieldTablet.dll                (game client)
SPT_Runtime/user/mods/Pappy-FieldTablet/Pappy.FieldTablet.Server.dll   (SPT server)
```

The 4.1 zip (1.4.1) uses `PappySmokePole-FieldTablet` folders instead.

Both parts are needed. In Fika, every player installs the client part; the server part goes on the machine that
runs the SPT server. A Fika headless client does not need it.

## Use

| | |
|---|---|
| `J` | open / close the tablet (`M` on the 4.1 version; change it in F12 under *1. General*) |
| Drag, scroll wheel | move and zoom the map |
| Click a pin | details, and a button to put a waypoint on it |
| Right-click or double-click the map | menu: set waypoint, set team waypoint, named team marker, mark enemy (if on in F12) |
| Right-click your own waypoint or marker | remove it |
| Toolbar | *Waypoint* and *Team marker* tools, *Center on me*, *Follow*, zoom, *Guide*, and *Surface / This floor* on indoor maps |
| `Esc` | close the menu, popup or tablet |

All settings are in the BepInEx F12 menu under **PappySmokePole-FieldTablet**.

## For add-on authors

`FieldTablet.TabletApi` lets another plugin draw on the map, take map clicks, show messages and match the
tablet's styles. It only uses Unity and .NET types, so it can be called through reflection and your plugin can
still load on machines without Field Tablet (for example a Fika headless). See the comments in `client/src/TabletApi.cs`.

## Build

These steps are for the SPT 5.0 version on `main`. For the 4.1 version check out the `v1.4.1` tag and follow the README there.

Needs the .NET 10 SDK. Packages come from nuget.org and the SPT feed (`https://nuget.sp-tushonka.com/v3/index.json`,
already set in `client/nuget.config`).

```
# client: copy Fika.Core.dll (from BepInEx/plugins/Fika of an SPT 5.0 install with Fika 3.0) into refs/ first
mkdir refs
dotnet build client -c Release

# server: only needs the SPTushonka NuGet packages
dotnet build server -c Release
```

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

**3.3.1** (SPT 5.0): you can move and resize the compass now. Open the tablet in raid with the compass on and click
*Move compass* on the toolbar, or use the size and position settings in F12 under *8. Compass*. The compass and minimap
also only redraw when something on them changes, not every frame.

**3.2.1** (SPT 5.0): new compass at the top of the screen, off by default (F12 > *8. Compass*). The minimap and compass
hide while your inventory or a loot screen is open. Story tasks are named by their chapter (Batya, The Labyrinth...)
instead of showing an ID code, and hidden quests the game never shows are left off the list. Task steps close together
share one pin, hover it to see them all. Map labels don't pile on top of each other anymore. Update both the client and
server parts.

**3.1.0** (SPT 5.0): the whole mod moved to SPT 5.0. Same features as 1.4.1. The open key is now `J`, because the
game uses `M` for its own map on 5.0. Task pins also read the new 5.0 task places (stash and marker spots, story
steps, flares). Use 1.4.1 if you're still on SPT 4.1.

**1.4.1**: bosses and bots show their English names (Reshala, Glukhar, Shturman...), and Kaban's snipers are labelled as such next to their name. Want the game's Russian
names back? Turn on *Russian boss names* in F12 under *3. Map*.

**1.4.0**: north is now at the top of the map (it was upside down on most maps, and sideways on Factory and Labs).
New minimap, off by default (F12 > *7. Minimap*), that you can move and resize with *Move minimap* on the tablet's toolbar.
Your saved maps are kept.

**1.3.0**: mark enemies, for yourself or your team (off by default, F12 > *2. Markers*). The mark follows whoever
you marked until they die and goes away by itself after a while. The server part changed too, so update both parts.

**1.2.0**: hold the open key to peek at the map while moving. Task names show under task markers (F12 to turn off).
Bots from other mods (RUAF, UNTAR, ISB...) show under their own name with a colour you can set in F12. Every marker
type gets its own size and icon in F12, or your own PNGs (Guide > Open my icons folder). Team markers now only sync
when one is placed or removed and when you open the tablet, instead of every few seconds.

**1.1.0**: building interiors (walls at your floor when you're inside), bodies on the map, and bosses and bots
with their own icons. Bosses and bots are off by default, turn them on in F12 if you want them. Hover an icon to see
who it is, and there's a Guide button that explains every icon.

**1.0.2**: the map now gets drawn on slow-loading games too (it used to give up if the raid was still loading).

**1.0.1**: task pins now show in every raid, not just the first one after starting the game.

**1.0.0**: first public release.

## License

MIT, see `LICENSE`.
