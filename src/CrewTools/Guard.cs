// Guard: the permission checks on every crew-mate message the host's game applies (called from Hooks).
//
// From Crew Permissions by tylerun (nexusmods.com/moonsweepers/mods/71), rebuilt from the released DLL and tidied for
// Crew Tools: names, comments and shared helpers are ours; what is checked and refused is theirs, except where marked.
//
// How it works: the game hands each crew message to MoonCrewSession.Handle*(sender, ...). Enter/Leave note who sent it
// (Sender) for the length of the call; the MoonWorld.Crew* methods it then calls are where each action is allowed,
// refused, or checked for cheating (AntiCheat). The host's own actions have Sender 0 and are never checked.
using System;
using System.Collections.Generic;
using MoonCleaners;
using UnityEngine;

namespace CrewTools;

internal static class Guard
{
    // the crew-mate whose message is being applied (0: the host, or not in a crew message)
    internal static ulong Sender;
    // for the trace: from a sender's first message, every message for 30 s is logged going in and coming out - one that
    // goes in and never comes out is the call that died
    static readonly HashSet<ulong> seenSenders = new();
    static readonly Stack<string> doing = new();
    // the crew message being applied (MoonCrewSession.HandleResearch...), for the money log; messages can nest
    static readonly Stack<string> messages = new();
    internal static string Message => messages.Count > 0 ? messages.Peek() : null;
    static float traceUntil;

    // ------------------------------------------------------------------ who sent the message
    // Each Handle* message sets Sender for its length, then puts the previous one back (messages can nest).

    internal static ulong Enter(ulong sender, string message)
    {
        if (sender != 0 && seenSenders.Add(sender)) traceUntil = Time.unscaledTime + 30f;
        bool tracing = Time.unscaledTime < traceUntil;
        doing.Push(tracing ? message : null);
        messages.Push(message);
        if (tracing) Trace.Log($"-> {message} from {sender}");
        AntiCheat.Why = null;
        ulong previous = Sender;
        bool crewMate = MoonSteamLobby.IsHost && sender != 0 && sender != MoonSteamLobby.HostId;
        Sender = crewMate ? sender : 0;
        return previous;
    }

    internal static void Leave(ulong previous)
    {
        if (doing.Count > 0 && doing.Pop() is string message) Trace.Log($"<- {message} done");
        if (messages.Count > 0) messages.Pop();
        Sender = previous;
        AntiCheat.Why = null;
    }

    // At the start of each frame (Plugin.Update) no crew message is being applied, so Sender must be 0. If a message
    // still left it set (one that died where even the finalizer couldn't run), it's cleared here and said in the log,
    // so a stuck sender lasts one frame, never until a restart.
    internal static void Frame()
    {
        doing.Clear(); messages.Clear();
        if (Sender == 0) return;
        Plugin.L.LogWarning($"A crew message from {Players.Name(Sender)} never finished; cleared it so nobody's actions are checked as theirs.");
        Sender = 0; AntiCheat.Why = null;
    }

    // ------------------------------------------------------------------ allowed or refused

    static readonly Dictionary<(ulong, Node), float> lastLogged = new();   // one "Refused" line per player and node per 10 s

    // Is the sender allowed this? Logs a refusal (once per 10 s per player and node). The host is always allowed, and so
    // is anyone if the check itself fails (a broken check must not lock players out).
    internal static bool Allow(Node node, string what)
    {
        if (Sender == 0) return true;
        AntiCheat.Why = what;
        try
        {
            var p = Players.Get(Sender);
            if (Players.Allowed(p, node)) return true;
            var key = (Sender, node);
            if (!lastLogged.TryGetValue(key, out var t) || Time.unscaledTime - t > 10f)
            {
                lastLogged[key] = Time.unscaledTime;
                Plugin.L.LogInfo($"Refused {p.Name}: {what} (needs {node.ToString().ToLowerInvariant()})");
            }
            return false;
        }
        catch (Exception e)
        {
            Plugin.L.LogWarning("Permission check failed (allowed): " + e.Message);
            return true;
        }
    }

    // always allowed; names the action for the money log (AntiCheat.Why)
    internal static bool Pays(string what)
    {
        if (Sender != 0) AntiCheat.Why = what;
        return true;
    }

    // For 10 s after any refusal (switch off, protected base, spending cap) the cheat watch doesn't count a crew-mate's
    // deposits or reach: their game may already have shown the refused action happening.
    static readonly Dictionary<ulong, float> refusedAt = new();
    internal static void Refused(ulong id) => refusedAt[id] = Time.unscaledTime;
    internal static bool RecentlyRefused(ulong id) => refusedAt.TryGetValue(id, out var t) && Time.unscaledTime - t <= 10f;

    // ------------------------------------------------------------------ selling dust
    // A refused dust sale gets nothing from here: the game itself sends the dust it didn't take back to the crew-mate.
    // (Crew Tools 1.2.4 also dropped a capsule of it, which was that dust twice over, and the crew-mate's game, still at
    // the station, poured the returned dust in again, round and round until the host froze and crashed.)

    internal static bool SellDust(string player, double kilograms, ref double paid)
    {
        const string what = "selling dust";
        if (AntiCheat.OwnWallet(Sender, player, what) && AntiCheat.Kilograms(Sender, kilograms, what) && Allow(Node.Sell, what))
        {
            AntiCheat.CheckDeposit(kilograms, atStation: true, dust: true);
            return true;
        }
        paid = 0;
        return false;
    }

    // ------------------------------------------------------------------ capsules
    // Without the Capsules permission a player can't pick up or put down capsules by hand. Capsules moved by a tool,
    // brush or vacuum are let through (that's cleaning, not taking).

    static readonly Dictionary<string, float> capsuleLogged = new();

    internal static bool Capsule(MoonWorld.CanisterOp op, string carrier)
    {
        if (Sender == 0) return true;
        var p = Players.Get(Sender);
        if (Players.Allowed(p, Node.Capsules)) return true;

        bool takeOrDrop = op == MoonWorld.CanisterOp.Taken || op == MoonWorld.CanisterOp.Released;
        bool byTool = carrier != null && (Has(carrier, "tool") || Has(carrier, "brush") || Has(carrier, "vacuum"));
        bool refuse = takeOrDrop && !byTool;

        string key = $"{Sender} {op} {carrier}";
        if (!capsuleLogged.TryGetValue(key, out var t) || Time.unscaledTime - t > 10f)
        {
            capsuleLogged[key] = Time.unscaledTime;
            Plugin.L.LogInfo($"Capsule {op} by {p.Name}, holder \"{carrier}\": {(refuse ? "refused (no capsules permission)" : "let through (not by hand)")}.");
        }
        if (!refuse) return true;
        Allow(Node.Capsules, "handling capsules by hand");
        return false;
    }

    static bool Has(string s, string part) => s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

    // ------------------------------------------------------------------ building and demolishing
    // The game validates a crew-mate's building message, checks its own Build limit and charges them (Moon Sweepers
    // 1.1.2). Crew Tools adds Demolish (the game has no limit for removing), and for both the protected bases and the
    // spending cap (Players.Allowed).

    internal static bool Building(bool removing) => removing ? Allow(Node.Demolish, "demolishing") : Allow(Node.Build, "building");
}
