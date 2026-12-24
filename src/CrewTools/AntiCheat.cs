// AntiCheat: everything that catches a cheating crew-mate, and what happens when one is caught.
//
//   Money   since Moon Sweepers 1.1.2 the host's game prices and charges crew-mates' building, buying and selling
//           itself (the money a crew-mate's game used to send for building is gone), so what's left here is impossible
//           kilograms in a sale, load or unload (cheating) and the money log: every change to the team's money, with
//           what it was for (CrewPermissions.money.log).
//   Watch   (Crew Tools): what cheat trainers (WeMod and the like) do to the host's world, from what the cheater's
//           game sends - the host can't see the program itself. WeMod's Moon Sweepers cheats, mapped to what reaches
//           the host: Super Speed / Vehicle Speed (speed), Fly Mode / Unlimited Jetpack (flying), Long Reach (reach),
//           Carry Capacity / Super Cleaning (deposits over capacity), Instant Deposit (selling from far away),
//           Teleport to Map Marker (a jump that doesn't land at a station, or isn't paid for). Fast Machines and Freeze Time of Day only change the cheater's own game.
//   Caught  either kind: refused, every permission switched off, then Ban / Kick / Restrict at once, or the host is
//           asked (the Alerts popup). Logged to BepInEx/CrewPermissions.cheats.log (file name kept from the original).
//
// Never counted, so it doesn't fight the protected bases: anything a permission or a zone refused (a refused action
// never runs, so it is never looked at), deposits and reach within 10 s of a refusal, the host, and the first 20 s
// after a player appears. Limits are generous on purpose - only blatant cheating trips them - and all are settings.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using MoonCleaners;
using UnityEngine;
using Decimal = Il2CppSystem.Decimal;

namespace CrewTools;

internal static class AntiCheat
{
    // ================================================================== settings: [AntiCheat]
    internal static ConfigEntry<bool> Enabled, AutoBan;
    internal static ConfigEntry<string> BanKey, IgnoreKey, Punishment;
    internal static ConfigEntry<double> MaxKilograms;
    internal static ConfigEntry<bool> Watch, Speed, Flying, Reach, Deposit, Teleport;
    internal static ConfigEntry<float> FootSpeed, VehicleSpeed, AirSeconds, ReachMetres, DepositFactor, DepositMetres, LandMetres;

    // The first time, the money settings are taken from the old Crew Permissions config (moonsweepers.crewpermissions.cfg)
    // if it's there, so nothing set before is lost.
    internal static void Bind(ConfigFile c)
    {
        var old = new Dictionary<string, string>();
        try
        {
            string f = Path.Combine(Paths.ConfigPath, "moonsweepers.crewpermissions.cfg");
            if (File.Exists(f))
                foreach (var line in File.ReadAllLines(f))
                {
                    int eq = line.IndexOf('='); if (line.StartsWith("#") || eq < 0) continue;
                    old[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
        }
        catch (Exception e) { Plugin.L.LogWarning("old anti-cheat settings not read: " + e.Message); }
        // the cheat watch's settings were under [Cheat watch] in earlier Crew Tools builds: kept, under their new names
        try
        {
            string f = Path.Combine(Paths.ConfigPath, "swheet.moonsweepers.crewtools.cfg"); string section = "";
            if (File.Exists(f))
                foreach (var line in File.ReadAllLines(f))
                {
                    if (line.StartsWith("[")) { section = line.Trim(); continue; }
                    int eq = line.IndexOf('='); if (section != "[Cheat watch]" || line.StartsWith("#") || eq < 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    old["watch:" + (k is "On" ? "Watch" : k is "Speed" or "Flying" or "Reach" or "Deposits" or "Teleports" ? "Watch " + k.ToLowerInvariant() : k)] = v;
                }
        }
        catch (Exception e) { Plugin.L.LogWarning("old cheat watch settings not read: " + e.Message); }
        bool W(string k, bool d) => old.TryGetValue("watch:" + k, out var v) && bool.TryParse(v, out var b) ? b : d;
        float F(string k, float d) => old.TryGetValue("watch:" + k, out var v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : d;
        bool B(string k, bool d) => old.TryGetValue(k, out var v) && bool.TryParse(v, out var b) ? b : d;
        double D(string k, double d) => old.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : d;
        string S(string k, string d) => old.TryGetValue(k, out var v) && v.Length > 0 ? v : d;

        const string A = "AntiCheat";
        Enabled = c.Bind(A, "Enabled", B("Enabled", true), "All of the anti-cheat: the kilogram checks and the cheat watch. Each catch is refused, takes their permissions away and is punished (Punishment, AutoBan).");
        AutoBan = c.Bind(A, "AutoBan", B("AutoBan", false), "Off: a catch pops up for the host, who bans (BanKey) or lets it go (IgnoreKey); their permissions are off either way. On: the punishment happens at once.");
        BanKey = c.Bind(A, "BanKey", S("BanKey", "F7"), "In the popup (AutoBan off): punish the player.");
        IgnoreKey = c.Bind(A, "IgnoreKey", S("IgnoreKey", "F8"), "In the popup: let it go (AutoBan off), or close it.");
        Punishment = c.Bind(A, "Punishment", S("Punishment", "Ban"), "What a cheater gets: Ban, Kick or None (refused, permissions taken away, they stay).");
        MaxKilograms = c.Bind(A, "MaxKilograms", D("MaxKilograms", 100000.0), "Money: kilograms in one sale, load or unload above this (or below zero) is a cheat.");
        Watch = c.Bind(A, "Watch", W("Watch", true), "Cheat watch: catch what cheat trainers (WeMod and the like) do to your world.");
        Speed = c.Bind(A, "Watch speed", W("Watch speed", true), "Moving faster than the game allows.");
        FootSpeed = c.Bind(A, "Max speed on foot m/s", F("Max speed on foot m/s", 30f), "Faster than this for 2+ seconds on foot (not in a vehicle).");
        VehicleSpeed = c.Bind(A, "Max speed in a vehicle m/s", F("Max speed in a vehicle m/s", 60f), "Faster than this for 2+ seconds in a vehicle.");
        Flying = c.Bind(A, "Watch flying", W("Watch flying", true), "Off the ground, not in a vehicle and not climbing, for too long.");
        AirSeconds = c.Bind(A, "Max seconds in the air", F("Max seconds in the air", 45f), "A jetpack burst or a fall from the tallest tower lasts well under this.");
        Reach = c.Bind(A, "Watch reach", W("Watch reach", true), "Building or removing too far from where they stand.");
        ReachMetres = c.Bind(A, "Max reach m", F("Max reach m", 60f), "The game's build reach is about 30 m.");
        Deposit = c.Bind(A, "Watch deposits", W("Watch deposits", true), "Selling or unloading more dust than they can carry, or selling from far away.");
        DepositFactor = c.Bind(A, "Max deposit x capacity", F("Max deposit x capacity", 3f), "A deposit above this many times their tool's or vehicle's dust capacity.");
        DepositMetres = c.Bind(A, "Max deposit distance m", F("Max deposit distance m", 150f), "Selling dust farther than this from every station.");
        Teleport = c.Bind(A, "Watch teleports", W("Watch teleports", true), "A jump of 150 m+ that doesn't land at a station, or isn't paid for: the game's map only teleports you to a station, for money.");
        LandMetres = c.Bind(A, "Max teleport landing distance from a station m", F("Max teleport landing distance from a station m", 200f), "A map teleport lands within this of a station.");
    }

    static bool Off(ulong sender) => !Enabled.Value || sender == 0;
    static bool WatchOff => !Enabled.Value || !Watch.Value;
    static bool Sane(double x) => !double.IsNaN(x) && !double.IsInfinity(x);

    // what the money arriving now is for (set by Guard per action)
    internal static string Why;

    // every frame (Driver): twice a second the crew-mates' movement, once a second unpaid teleports
    internal static void Update()
    {
        if (Time.unscaledTime >= nextLook) { nextLook = Time.unscaledTime + 0.5f; Look(); }
        if (Time.unscaledTime >= nextTick) { nextTick = Time.unscaledTime + 1f; UnpaidJumps(); }
    }
    static float nextTick, nextLook;

    // the cheat watch's eyes: each crew-mate's position and state, read from their player object twice a second (it
    // hooked the game's movement code until 1.0.2; the game froze or died as crew-mates joined with that hook in)
    static void Look()
    {
        if (WatchOff || !MoonSteamLobby.IsHost) return;
        var here = Crew.Now;
        // gone from the game: their last position is forgotten, so a rejoin (which puts them back where they were when
        // they left) starts a new track with its 20 s grace instead of reading as a jump from the old spot
        foreach (var id in new List<ulong>(tracks.Keys)) if (!here.ContainsKey(id)) { tracks.Remove(id); jumpedAt.Remove(id); }
        foreach (var r in Crew.Remotes())
            try { if (r != null) Moved(r, r.transform.position, r.Grounded, r.Mounted, r.Climbing); }
            catch { }
    }

    // ================================================================== money
    static readonly HashSet<string> oddPlayers = new();                        // wallet names already logged once

    // Guard: kilograms sold, loaded or unloaded: 0 to MaxKilograms
    internal static bool Kilograms(ulong sender, double kilograms, string what)
    {
        if (Off(sender)) return true;
        if (Sane(kilograms) && kilograms >= 0 && kilograms <= MaxKilograms.Value) return true;
        Caught(sender, $"sent {what} of {kilograms:0.#} kg");
        return false;
    }

    // Guard: the wallet a message names. Always allowed (the format isn't fully known); another crew-mate's wallet is
    // noted once, and anything else is logged once, to learn from.
    internal static bool OwnWallet(ulong sender, string player, string what)
    {
        if (Off(sender) || string.IsNullOrEmpty(player) || player == sender.ToString()) return true;
        if (ulong.TryParse(player, out var other) && IsCrew(other))
        {
            if (oddPlayers.Add(sender + ">" + player)) Note(sender, $"sent {what} naming {Players.Name(other)}'s wallet (allowed; logged to learn the format)");
            return true;
        }
        if (oddPlayers.Add(player)) Plugin.L.LogInfo($"Crew message from {Players.Name(sender)} names player \"{player}\" (allowed).");
        return true;
    }

    static bool IsCrew(ulong id)
    {
        try { return id == MoonSteamLobby.HostId || MoonSteamLobby.InSteamLobby(id); }
        catch { return false; }
    }

    // Guard: every change to the team's money, written to the money log with what it was for (the action Guard named, else
    // the crew message it came in)
    internal static void MoneyChanged(double before, double after)
    {
        double change = after - before;
        if (Math.Abs(change) < 0.005) return;
        ulong who = Guard.Sender;
        string name = who != 0 ? Players.Name(who) : "host";
        string why = Why ?? (who != 0 ? Guard.Message ?? "a crew message" : "host's own game");
        string signed = (change > 0 ? "+" : "-") + Money(Math.Abs(change));
        Append("CrewPermissions.money.log", $"{signed,-15} -> {Money(after),-16} {name}: {why}");
    }

    // Guard: they left
    internal static void Forget(ulong sender)
    {
        tracks.Remove(sender); jumpedAt.Remove(sender);
    }

    // ================================================================== watch: movement, from each crew-mate update
    sealed class Track { public Vector3 pos; public float t, seenAt, fastSince = -1, airSince = -1; public MoonRemotePlayer who; }
    static readonly Dictionary<ulong, Track> tracks = new();

    static void Moved(MoonRemotePlayer who, Vector3 position, bool grounded, bool mounted, bool climbing)
    {
        if (WatchOff || who == null) return;
        ulong id; try { id = who.SteamId; } catch { return; }
        if (id == 0 || !MoonSteamLobby.IsHost) return;
        float now = Time.unscaledTime;
        if (!tracks.TryGetValue(id, out var k) || now - k.t > 10f) { Trace.Log($"watch: tracking {id}"); tracks[id] = new Track { pos = position, t = now, seenAt = now, who = who }; return; }
        k.who = who;
        float dt = now - k.t; if (dt < 0.05f) return;
        float dist = Vector3.Distance(position, k.pos);
        var up = position.normalized; var d = position - k.pos; float side = (d - up * Vector3.Dot(d, up)).magnitude;   // sideways only
        k.pos = position; k.t = now;
        if (now - k.seenAt < 20f) return;                                   // just arrived: spawn and map teleports
        if (dist > 150f) { k.fastSince = -1; k.airSince = -1; Jumped(id, position, dist, now); return; }

        if (Speed.Value)
        {
            float v = side / dt, max = mounted ? VehicleSpeed.Value : FootSpeed.Value;
            if (v <= max) k.fastSince = -1;
            else if (k.fastSince < 0) k.fastSince = now;
            else if (now - k.fastSince >= 2f) { WatchCaught(id, $"moved at {v:0} m/s {(mounted ? "in a vehicle" : "on foot")} (most {max:0})"); k.fastSince = -1; }
        }
        if (Flying.Value)
        {
            bool passenger = false; try { passenger = who.PassengerView != null; } catch { }
            bool air = !grounded && !mounted && !climbing && !passenger;
            if (!air) k.airSince = -1;
            else if (k.airSince < 0) k.airSince = now;
            else if (now - k.airSince >= AirSeconds.Value) { WatchCaught(id, $"off the ground for {now - k.airSince:0} s (most {AirSeconds.Value:0})"); k.airSince = -1; }
        }
    }

    // where the cheat watch last saw them (5 s at most ago)
    static bool PositionOf(ulong id, out Vector3 p)
    {
        p = default;
        if (!tracks.TryGetValue(id, out var k) || Time.unscaledTime - k.t > 5f) return false;
        p = k.pos; return true;
    }

    static float NearestStation(Vector3 at)
    {
        var w = Crew.World(); float near = float.MaxValue;
        if (w != null) foreach (var s in w.stations) near = Math.Min(near, Vector3.Distance(at, s.transform.position));
        return near;
    }

    // ================================================================== watch: teleports
    // The map only teleports you to a station, and costs money the host takes (MoonWorld.TryPayTeleport). A jump of
    // 150 m+ that lands away from every station is a cheat at once; one that lands at a station must be paid for within
    // 15 s either side. The payment rule is only enforced once a paid crew teleport has been seen this session - proof
    // the payment reaches this game - so honest players can't be caught if it ever doesn't.
    static readonly Dictionary<ulong, float> paidAt = new(), jumpedAt = new(), jumpDist = new();
    static bool paymentsSeen;

    static void Jumped(ulong id, Vector3 to, float dist, float now)
    {
        if (!Teleport.Value) return;
        float near = NearestStation(to);
        if (near == float.MaxValue) return;                                  // no world
        if (near > LandMetres.Value) WatchCaught(id, $"jumped {dist:0} m to a spot {near:0} m from the nearest station (the map only teleports to stations)");
        else if (!PaidNear(id, now)) { jumpedAt[id] = now; jumpDist[id] = dist; }       // at a station: was it paid? (UnpaidJumps)
    }

    internal static void TeleportPaid(string player, bool paid)
    {
        if (!paid || string.IsNullOrEmpty(player)) return;
        var digits = new System.Text.StringBuilder(); foreach (char ch in player) if (char.IsDigit(ch)) digits.Append(ch);
        if (!ulong.TryParse(digits.ToString(), out var id) || id < 70000000000000000UL) id = Guard.Sender;    // "steam-7656..." or the sender
        if (id == 0) return;
        paidAt[id] = Time.unscaledTime; paymentsSeen = true; jumpedAt.Remove(id);
    }

    static bool PaidNear(ulong id, float t) => paidAt.TryGetValue(id, out var p) && Math.Abs(p - t) <= 15f;

    static void UnpaidJumps()
    {
        if (WatchOff || !Teleport.Value || !paymentsSeen || jumpedAt.Count == 0) return;
        float now = Time.unscaledTime;
        foreach (var id in new List<ulong>(jumpedAt.Keys))
        {
            float t = jumpedAt[id];
            if (PaidNear(id, t)) { jumpedAt.Remove(id); continue; }
            if (now - t > 15f) { jumpedAt.Remove(id); WatchCaught(id, $"jumped {jumpDist.GetValueOrDefault(id):0} m without paying for a teleport"); }
        }
    }

    // ================================================================== watch: reach and deposits
    // Owners: what a crew building message really built and removed (anything refused never got there)
    internal static void Structures(ulong id, List<Vector3> added, List<Vector3> removed)
    {
        if (WatchOff || !Reach.Value || id == 0 || !PositionOf(id, out var me) || Guard.RecentlyRefused(id)) return;
        float far = 0;
        foreach (var p in added) far = Math.Max(far, Vector3.Distance(p, me));
        foreach (var p in removed) far = Math.Max(far, Vector3.Distance(p, me));
        if (far > ReachMetres.Value) WatchCaught(id, $"built or removed {far:0} m from where they stood (most {ReachMetres.Value:0})");
    }

    // Guard.Sell and Hooks.GarageUnload, only once the action was allowed (a refused one is never looked at). Capacity is
    // checked for dust (sales and garage unloads); distance for any sale.
    internal static void CheckDeposit(double kg, bool atStation, bool dust)
    {
        if (WatchOff || !Deposit.Value) return;
        ulong id = Guard.Sender; if (id == 0 || Guard.RecentlyRefused(id)) return;
        if (!tracks.TryGetValue(id, out var k) || k.who == null) return;
        double cap = Capacity(k.who);
        if (dust && cap > 0 && kg > cap * DepositFactor.Value) { WatchCaught(id, $"{(atStation ? "sold" : "unloaded")} {kg:0} kg, carrying at most {cap:0} kg"); return; }
        if (!atStation) return;
        float near = NearestStation(k.pos);
        if (near != float.MaxValue && near > DepositMetres.Value) WatchCaught(id, $"sold dust {near:0} m from the nearest station (most {DepositMetres.Value:0})");
    }

    // their current dust capacity: the vehicle they're in, else the tool in their hands; 0 = unknown (not checked)
    static double Capacity(MoonRemotePlayer p)
    {
        try
        {
            var w = Crew.World();
            if (p.Mounted && p.Vehicle != null && w != null && !string.IsNullOrEmpty(p.Vehicle.Storage)) { double c = w.VehicleDustCapacity(p.Vehicle.Storage); if (c > 0) return c; }
            if (p.Tool != null && p.Tool.containerKg > 0) return p.Tool.containerKg;
        }
        catch { }
        return 0;
    }

    // a watch catch: one per player per 30 s (one cheat trips a check many times a second)
    static readonly Dictionary<ulong, float> watchCaughtAt = new();
    static void WatchCaught(ulong id, string what)
    {
        if (!Enabled.Value) return;
        float now = Time.unscaledTime;
        if (watchCaughtAt.TryGetValue(id, out var t) && now - t < 30f) return;
        watchCaughtAt[id] = now;
        try { Caught(id, "cheat watch: " + what); } catch (Exception e) { Plugin.L.LogWarning("cheat watch: " + e.Message); }
    }

    // ================================================================== caught

    // Refused, every permission off, then punished at once (AutoBan) or the host is asked (Alerts popup).
    internal static void Caught(ulong sender, string what)
    {
        if (sender == 0) return;
        string name = Players.Name(sender);
        Plugin.L.LogWarning($"Cheating: {name} ({sender}) {what}. Refused.");
        Write($"CHEATING  {name} ({sender}) {what}. Refused.");
        if (Players.RevokeAll(sender))
        {
            Plugin.L.LogWarning($"All permissions removed from {name} ({sender}).");
            Write($"PERMISSIONS REMOVED  {name} ({sender}): everything switched off after cheating.");
        }
        if (StillRemoved(sender)) return;                           // already banned or kicked
        bool decided = AutoBan.Value && Punish(sender, what);
        Alerts.Raise(sender, what, decided);
    }

    static bool StillRemoved(ulong sender)
    {
        try { return MoonSteamLobby.IsRemoved(sender); }
        catch { return false; }
    }

    internal static bool Kicks => (Punishment.Value ?? "").Trim().Equals("Kick", StringComparison.OrdinalIgnoreCase);

    // the Punishment setting: None (nothing more: the permissions are already off), Kick, or anything else bans
    static bool Punish(ulong sender, string what)
    {
        if ((Punishment.Value ?? "").Trim().Equals("None", StringComparison.OrdinalIgnoreCase)) return false;
        Remove(sender, "cheating: " + what, ban: !Kicks);
        return true;
    }

    // Alerts: the host chose Ignore
    internal static void Ignored(ulong sender, string what)
    {
        Plugin.L.LogInfo($"Host ignored: {Players.Name(sender)} {what}.");
        Write($"ignored by the host  {Players.Name(sender)} ({sender}) {what}.");
    }

    internal static void Remove(ulong sender, string why, bool ban)
    {
        string name = Players.Name(sender);
        try
        {
            if (ban) MoonSteamLobby.Ban(sender); else MoonSteamLobby.Kick(sender);
            string done = ban ? "BANNED" : "KICKED";
            Plugin.L.LogWarning($"{name} ({sender}) {done.ToLowerInvariant()}: {why}.");
            Write($"{done}  {name} ({sender}): {why}.");
        }
        catch (Exception e) { Plugin.L.LogError($"Couldn't remove {name}: {e.Message}"); }
    }

    // something odd, only noted (yellow): not punished
    static void Note(ulong sender, string what)
    {
        string name = sender != 0 ? Players.Name(sender) : "the host";
        Plugin.L.LogWarning($"Flag, {name} ({sender}): {what}.");
        Write($"flag  {name} ({sender}): {what}.");
    }

    // ================================================================== logs
    static void Write(string line) => Append("CrewPermissions.cheats.log", line);

    static void Append(string file, string line)
    {
        try { File.AppendAllText(Path.Combine(Paths.BepInExRootPath, file), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}{Environment.NewLine}"); }
        catch { }
    }

    static string Money(double dollars) => "$" + dollars.ToString("#,0.##", CultureInfo.InvariantCulture);
}
