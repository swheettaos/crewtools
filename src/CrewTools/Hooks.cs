// Hooks: every place Crew Tools hooks into the game, one class per game method, nothing else. Each hook only calls the
// modules that care (Guard for permissions, AntiCheat, Spending, Owners, Zones...), in a fixed order, so no two hooks
// ever sit on the same game method. Tools.Hook patches every class here (and Senders); one that can't be patched is
// logged and skipped.
//
// Since Moon Sweepers 1.1.2 the game checks its own per-player crew limits on every crew message (MoonCrewSession.
// Permitted, from MoonCrewLimits), and Crew Tools sets those limits from its switches (GameLimits). The hooks here add
// what the game has no limit for: demolishing, selling, capsules by hand, protected bases, the spending cap, the money
// log and the cheat watch.
using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2CppSystem.IO;
using MoonCleaners;
using UnityEngine;
using Decimal = Il2CppSystem.Decimal;

namespace CrewTools;

internal static class Hooks
{
    // ================================================================== who sent each crew message (Crew Permissions)
    // Every MoonCrewSession.Handle* that takes the sender's Steam ID sets Guard.Sender for its length: found by name, so
    // a handler a game update adds is covered too. Leave is a finalizer, not a postfix: a handler that throws (its sender
    // banned or kicked part-way through) skipped a postfix and left Guard.Sender on that player, so every later action,
    // the host's too, was checked against their revoked permissions until a restart (1.2.4).
    internal static class Senders
    {
        internal static int Patch(Harmony harmony)
        {
            int n = 0;
            var prefix = new HarmonyMethod(typeof(Senders), nameof(Prefix));
            var finalizer = new HarmonyMethod(typeof(Senders), nameof(Finalizer));
            const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var m in typeof(MoonCrewSession).GetMethods(All))
            {
                if (!m.Name.StartsWith("Handle") || !m.GetParameters().Any(p => p.Name == "sender" && p.ParameterType == typeof(ulong))) continue;
                try { harmony.Patch(m, prefix: prefix, finalizer: finalizer); n++; Trace.Log("hooked " + m.Name); }
                catch (Exception e) { Plugin.L.LogError($"Couldn't hook MoonCrewSession.{m.Name}; its messages aren't checked: {e.Message}"); }
            }
            return n;
        }

        static void Prefix(ulong sender, MethodBase __originalMethod, out ulong __state) => __state = Guard.Enter(sender, __originalMethod.Name);
        static Exception Finalizer(Exception __exception, ulong __state) { Guard.Leave(__state); return __exception; }
    }

    // ================================================================== money

    // Every change to the team's money goes through the ledger's Set (spending, income, building costs and refunds): the
    // money log (host only) and the spending cap (a crew-mate's action).
    [HarmonyPatch(typeof(MoonTeamLedger), "Set")]
    static class Wallet
    {
        static void Prefix(MoonTeamLedger __instance, string actor, out double __state)
        {
            __state = double.NaN;
            try { __state = Decimal.ToDouble(__instance.get_Item(actor)); } catch { }
        }

        static void Postfix(MoonTeamLedger __instance, string actor, bool __result, double __state)
        {
            if (!__result || double.IsNaN(__state)) return;
            double after;
            try { after = Decimal.ToDouble(__instance.get_Item(actor)); } catch { return; }
            try { AntiCheat.MoneyChanged(__state, after); } catch (Exception e) { Plugin.L.LogWarning("Money audit: " + e.Message); }
            Spending.Spent(Guard.Sender, __state - after);
        }
    }

    // ================================================================== building

    // A crew-mate's building message (the game validates the pieces, checks its Build limit and charges them): Build or
    // Demolish, protected bases and the spending cap (Guard), and who built what (Owners)
    [HarmonyPatch(typeof(MoonWorld), "TryCrewStructures", typeof(BinaryReader), typeof(string), typeof(int), typeof(bool), typeof(Vector3))]
    static class Structures
    {
        static bool Prefix(MoonWorld __instance, bool removing, ref bool __result)
        {
            if (!Guard.Building(removing)) { __result = false; return false; }
            Owners.Before(__instance);
            return true;
        }

        static void Postfix(MoonWorld __instance) => Owners.After(__instance);
    }

    // ================================================================== vehicles

    // buying: Shop switch, protected base, spending cap (Zones)
    [HarmonyPatch(typeof(MoonWorld), "CrewVehicleBought")]
    static class VehicleBought
    {
        static bool Prefix(ref bool __result)
        {
            if (Zones.VehicleBuy()) return true;
            __result = false;
            return false;
        }
    }

    // ================================================================== selling, loading, unloading

    // dust sold at a station (the game sends back what it didn't take)
    [HarmonyPatch(typeof(MoonWorld), "TryCrewStationDust")]
    static class StationDust
    {
        static bool Prefix(string player, double request, ref double __result) => Guard.SellDust(player, request, ref __result);
    }

    // a machine or packager loaded by hand (the game's Supply limit decides whether they may)
    [HarmonyPatch(typeof(MoonWorld), "CrewSupply")]
    static class Supply
    {
        static bool Prefix(string player, double request, ref bool __result)
        {
            const string what = "loading a machine";
            if (Guard.Pays(what) && AntiCheat.OwnWallet(Guard.Sender, player, what) && AntiCheat.Kilograms(Guard.Sender, request, what)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(MoonWorld), "CrewGarageUnload")]
    static class GarageUnload
    {
        static bool Prefix(double kilograms, ref bool __result)
        {
            if (Guard.Pays("unloading into a garage") && AntiCheat.Kilograms(Guard.Sender, kilograms, "unloading into a garage"))
            {
                AntiCheat.CheckDeposit(kilograms, atStation: false, dust: true);
                return true;
            }
            __result = false;
            return false;
        }
    }

    // ================================================================== shop and capsules

    // the Shop switch, their own wallet, and the price against their spending cap (every crew purchase comes here: tools,
    // containers, upgrades)
    [HarmonyPatch(typeof(MoonWorld), "CrewPurchase")]
    static class Purchase
    {
        static bool Prefix(MoonWorld __instance, string player, object[] __args, ref bool __result)
        {
            if (Guard.Allow(Node.Shop, "buying") && AntiCheat.OwnWallet(Guard.Sender, player, "buying") && Spending.CanAfford(__instance, Guard.Sender, __args)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(MoonWorld), "ApplyCrewCanister")]
    static class Canister
    {
        static bool Prefix(MoonWorld.CanisterOp op, string carrier, ref bool __result)
        {
            if (Guard.Capsule(op, carrier)) return true;
            __result = false;
            return false;
        }
    }

    // ================================================================== actions that pay: always allowed, named for the money log

    [HarmonyPatch(typeof(MoonWorld), "CrewSetRobotOn")]
    static class RobotOn { static bool Prefix() => Guard.Pays("switching robots"); }

    [HarmonyPatch(typeof(MoonWorld), "CrewWaypointCommand")]
    static class Waypoint { static bool Prefix() => Guard.Pays("robot waypoints"); }

    [HarmonyPatch(typeof(MoonWorld), "ApplyCrewStroke")]
    static class Stroke { static bool Prefix() => Guard.Pays("cleaning"); }

    [HarmonyPatch(typeof(MoonWorld), "CrewRaiseLandmark")]
    static class Landmark { static bool Prefix() => Guard.Pays("raising landmarks"); }

    // ================================================================== players coming and going

    // leaving: the cheat watch forgets them (their vehicles stay theirs: Owners)
    [HarmonyPatch(typeof(MoonWorld), "CrewmateLeft")]
    static class Left
    {
        static void Postfix(string player) { if (ulong.TryParse(player, out var id)) AntiCheat.Forget(id); }
    }

    // a ban: everything they built and their vehicles reclaimed, refunded
    [HarmonyPatch(typeof(MoonSteamLobby), "Ban")]
    static class Ban
    {
        static void Postfix(object[] __args) { if (__args.Length > 0 && __args[0] is ulong id) Owners.Banned(id); }
    }

    // ================================================================== the cheat watch

    // a map teleport was paid for
    [HarmonyPatch(typeof(MoonWorld), "TryPayTeleport")]
    static class TeleportPaid
    {
        static int calls;
        static void Postfix(string player, bool __result) { Trace.First(ref calls, 10, $"TryPayTeleport {player} paid={__result}"); AntiCheat.TeleportPaid(player, __result); }
    }

    // ================================================================== the window

    // while the CREW TOOLS window is open the pause menu underneath takes no keys (Space typed in a name resumed the game)
    [HarmonyPatch(typeof(MoonPauseMenu), "Update")]
    static class PauseKeys { static bool Prefix() => !Ui.IsOpen; }
}
