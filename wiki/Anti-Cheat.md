# Anti-Cheat

Two parts, one switch (Anti-cheat tab: on/off): the **kilogram checks** and the **cheat watch**. A catch from either is
handled the same way: refused, every switch off, then **Ban / Kick / Restrict**, either **at once** or **ask you**.

## Money

Since Moon Sweepers 1.1.2 the host's game prices and charges crew-mates' building, buying and selling itself: a
crew-mate's game no longer sends money for a build or a delete, so there's no building money to check (Crew Tools 1.3.0
removed those checks and their settings). What's left:

- **Impossible kilograms:** a sale, load or unload below zero or above `MaxKilograms` (100,000) is cheating.
- **The money log:** every change to the team's money, with what it was for, in `BepInEx/CrewPermissions.money.log`.

## Cheat watch

Catches what cheat trainers (WeMod and the like) do to *your* world: the host can't see the program on someone else's
PC, only what their game sends.

| Check | Catches |
|---|---|
| Speed | Faster than 30 m/s sideways on foot, or 60 m/s in a vehicle, for 2+ seconds |
| Flying | Off the ground (not in a vehicle, not a passenger, not climbing) for 45+ seconds |
| Reach | Building or removing more than 60 m from where they stand (the game's reach is about 30 m) |
| Deposits | Selling or unloading more than 3x the dust their tool or vehicle holds, or selling dust more than 150 m from every station |
| Teleports | A jump of 150 m+ that lands more than 200 m from every station (the game's map only teleports to stations), or a jump with no teleport payment within 15 s (once one paid crew teleport has been seen in the session) |

It never counts: anything a permission or a protected base refused, deposits or reach within 10 s of a refusal, the
host, or the first 20 s after a player appears. Fast Machines and Freeze Time of Day only change the cheater's own game.
The limits are generous, so only blatant cheating trips them; every check and limit is a setting (`[AntiCheat]`).

## When someone is caught

- **At once** (AutoBan on): a small notice in the top-right corner, "BANNED: name" and why, gone after 8 s.
- **Ask me:** a card at the top: **F7** bans, **F8** lets it go (the keys work during play; its buttons work with the
  pause menu open).

Every catch goes into `BepInEx/CrewPermissions.cheats.log`, and every change to the team's money into
`CrewPermissions.money.log`.
