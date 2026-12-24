# Permissions and Bases

## Permissions

Per player, each on or off (Players tab: orange = on, click to switch):

| Switch | What it allows | Checked by |
|---|---|---|
| **Build** | Building | the game (its Build limit) and Crew Tools |
| **Demolish** | Removing buildings and belts | Crew Tools |
| **Sell** | Selling dust at a station (refused dust goes back to the player) | Crew Tools |
| **Shop** | Buying: tools, containers, upgrades, vehicles | the game (its Spend limit) and Crew Tools |
| **Capsules** | Picking up and putting down capsules by hand (a tool, brush or vacuum is always allowed) | Crew Tools |
| **Drive** | Driving vehicles | the game |
| **Configure** | Machine and sorter settings | the game |
| **Take** | Taking from storage | the game |
| **Supply** | Filling machines and storage | the game |
| **Research** | Research | the game |
| **Creative** | Creative building | the game |

**New players** start with the switches you choose on the Rules tab (default: everything on except Demolish). Everyone
already known keeps their own. On the Players tab a switch that differs from the default is marked `*` (e.g. "off*");
Manage > **Reset to defaults** sets a player back to them.

## The game's own crew limits

The game has per-player limits of its own, set in its crew menu (hold **Tab**, then the **right mouse button**), and
since Moon Sweepers 1.1.2 the host's game checks them on every crew message, so each limit covers every action of its
kind, new ones a game update brings included. Crew Tools sets them from its switches (Shop is the game's **Spend**; the
others have the same names). Either side can change them: switch one in Crew Tools and the game's
limit follows; change one in the game's crew menu and the Crew Tools switch follows.

A player joining a public crew gets the game's own default there (no building or spending) only for a moment: Crew
Tools sets them to their switches within a second, so a new player gets your new-player switches (Rules tab) and a
returning one keeps their own. The game keeps its limits per save slot (`crew_limits.json`).

Updating from 1.2.7: the first time you host with 1.3.0, each known player's six new switches are taken from the game's
own limits for them, so nobody's permissions change.

## Protected bases

Per base (North, South, East, West): on or off, and a radius (default 150 m from its station). Crew-mates inside can
**look but not touch**: no building, demolishing, selling, shopping or handling capsules.

- Restrict only: nobody is banned for it.
- The first time a crew-mate walks into a protected base after joining, they're told once in crew chat:
  "@name: this area (South base) is restricted." Refused actions after that are refused quietly.
- **Passes:** give a crew-mate a pass for chosen bases with **Passes** in their player row.
- You (the host) are never restricted, and map teleports still work.

## Vehicles

Crew-mates can always **drive, park and recall** vehicles they own: inside a protected base, over the spending cap, or
with Shop off. Only **buying or upgrading** a vehicle needs Shop (and no zone, and room under the cap).
