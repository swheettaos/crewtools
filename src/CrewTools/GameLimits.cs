// GameLimits: the game's own crew limits, set from Crew Tools' switches.
//
// Moon Sweepers has per-player limits of its own (MoonCrewLimits): Build, Drive, Spend, Configure, Take, Supply,
// Research and Creative, set by the host in the game's crew menu (hold Tab, right mouse button), saved in its own file
// and published to the lobby. Since 1.1.2 the host's game checks them on every crew message (MoonCrewSession.
// Permitted), so a limit covers every action of its kind, new ones a game update brings included. Crew Tools stays in
// charge: each limit follows the matching switch (Shop is the game's Spend), and when the host changes one in the
// game's crew menu, the switch follows. Demolish, Sell and Capsules are Crew Tools' own (the game has no such limits).
using System;
using HarmonyLib;
using MoonCleaners;
using UnityEngine;
using Limit = MoonCleaners.MoonCrewLimits.Limit;

namespace CrewTools;

internal static class GameLimits
{
    // each switch with the game limit it sets
    internal static readonly (Node node, Limit limit)[] Map =
    {
        (Node.Build, Limit.Build), (Node.Drive, Limit.Drive), (Node.Shop, Limit.Spend), (Node.Configure, Limit.Configure),
        (Node.Take, Limit.Take), (Node.Supply, Limit.Supply), (Node.Research, Limit.Research), (Node.Creative, Limit.Creative),
    };

    static bool dirty, applying;
    static float nextLook;

    // Follows changes made in the game's crew menu. Called when hosting starts (Tools.Hook).
    internal static void Start(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(MoonCrewLimits), nameof(MoonCrewLimits.Set)), postfix: new HarmonyMethod(typeof(GameLimits), nameof(SetByGame)));
        Players.FillNewSwitches();                                         // once, from 1.2.7's file
        dirty = true;
    }

    // Players.Save: a switch may have changed, so look again at the next update
    internal static void Changed() => dirty = true;

    // Once a second (and only while hosting, like all of Crew Tools): game limits set from Crew Tools' switches - every
    // known player's after a switch changed, and the crew-mates in the game always. The game gives a player it hasn't
    // seen in a public crew its own default when they join (MoonCrewLimits.Welcome: no building or spending); Crew Tools'
    // switches win over that, so a new player gets the new-player switches set on the Rules tab, and a player Crew Tools
    // already knows keeps their own.
    internal static void Update()
    {
        if (Time.unscaledTime < nextLook) return;
        nextLook = Time.unscaledTime + 1f;
        if (dirty) { dirty = false; foreach (var p in Players.All) Match(p); }
        else foreach (var (id, _) in Crew.Now) Match(Players.Get(id));
    }

    // the game limits these switches make (a limit is set when its switch is off)
    static Limit Wanted(Players.Player p)
    {
        Limit off = Limit.None;
        foreach (var (node, limit) in Map) if (!Players.Switch(p, node)) off |= limit;
        return off;
    }

    static void Match(Players.Player p)
    {
        Limit now;
        try { now = MoonCrewLimits.HostOff(p.Id); }
        catch (Exception e) { Plugin.L.LogWarning($"Game crew limits: couldn't read {p.Name}'s: {e.Message}"); return; }
        var want = Wanted(p);
        if (want == now) return;
        applying = true;
        try
        {
            MoonSteamLobby.SetLimits(p.Id, want);                          // saved and sent to the crew
            Trace.Log($"game limits for {p.Name}: {want}");
        }
        catch (Exception e) { Plugin.L.LogWarning($"Game crew limits: couldn't set {p.Name}'s: {e.Message}"); }
        finally { applying = false; }
    }

    // The game limits a player has now, if the game knows them (the first load of 1.3.0 gives known players their new
    // switches from these, so nothing changes for anyone). Null when it doesn't, or they can't be read.
    internal static Limit? Of(ulong id)
    {
        try { return MoonCrewLimits.Known(id) ? MoonCrewLimits.HostOff(id) : null; }
        catch { return null; }
    }

    // After the game saves a player's limits: if the host changed them in the crew menu (not Crew Tools, in Match), the
    // matching switches follow.
    static void SetByGame(ulong id, Limit off)
    {
        if (applying) return;
        try
        {
            var p = Players.Get(id); var changed = new System.Collections.Generic.List<string>();
            foreach (var (node, limit) in Map)
            {
                bool on = (off & limit) == 0;
                if (Players.Switch(p, node) == on) continue;
                Players.SetSwitch(id, node, on);
                changed.Add($"{node} {(on ? "on" : "off")}");
            }
            if (changed.Count > 0) Plugin.L.LogInfo($"{p.Name}: {string.Join(", ", changed)} (set in the game's crew menu)");
        }
        catch (Exception e) { Plugin.L.LogWarning("Game crew limits: couldn't follow a change: " + e.Message); }
    }
}
