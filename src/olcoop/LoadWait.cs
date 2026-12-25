using System;
using System.Collections.Generic;
using HarmonyLib;
using Overload;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Networking.NetworkSystem;

namespace OlCoop.World
{
    /// 0.10.17 (user: "pause the game until all players have fully loaded in with a banner ... Ship can still rotate in place but
    /// cannot move"). 0.10.18 (user, 0.10.17 test: "All players should be held in place, not just the host. ... I could still see the
    /// host ship flying around"): the host log showed 0.10.17 released the hold when the joiner's ship was created (AddPlayer), but the
    /// joiner then still spends ~3 s on its loading screen (GI convergence) before it is actually playing. Now:
    ///  - every joiner tells the host (msg 221) when its own level has reached PLAYING;
    ///  - the host holds until every connected joiner has said so (or 120 s), and tells all joiners (msg 222: 1 hold, 0 release);
    ///  - every held machine zeroes its own ship's velocity each physics tick (rotation untouched) and shows the banner;
    ///  - robots: AI off on the host (joiners' robots are the host's puppets).
    public static class LoadWait
    {
        public const short MsgReady = 221; // J->H IntegerMessage: my level is playing
        public const short MsgHold = 222;  // H->J IntegerMessage: 1 = hold (players still loading), 0 = release
        public const float MaxWait = 120f;
        public const string Text = "WAITING FOR OTHER PLAYERS TO LOAD";

        static bool s_active, s_ai_was, s_level_started, s_sent_ready;
        static float s_start = -1f, s_speed_log;
        static Vector3 s_hold_pos; static bool s_hold_pos_set;
        static readonly HashSet<int> s_ready = new HashSet<int>();
        public static bool Holding { get { return s_active; } }

        // 0.10.24 (user: "the starting script ... should be held until all players load so every player can hear it"). On the host,
        // from level start until the load wait ends, level scripts (comm messages, robot reveals, ...) are queued instead of run, then
        // run in the same order once everyone is in (or the wait gives up / was never needed). Only when a joiner is connected.
        static bool s_defer, s_replaying;
        static readonly List<ScriptBase> s_queue = new List<ScriptBase>();
        public static bool DeferScript(ScriptBase sb)
        {
            if (!s_defer || s_replaying || sb == null) return false;
            s_queue.Add(sb);
            CoopLog.Write("FLOW", "host: level script " + sb.GetType().Name + " '" + sb.gameObject.name + "' held until all players have loaded");
            return true;
        }
        static void RunDeferred(string why)
        {
            if (!s_defer) return;
            s_defer = false;
            if (s_queue.Count == 0) return;
            CoopLog.Write("FLOW", "host: running " + s_queue.Count + " held level script(s) now (" + why + ")");
            s_replaying = true;
            try
            {
                foreach (var sb in s_queue)
                {
                    if (sb == null) continue;
                    try { var m = AccessTools.Method(sb.GetType(), "ActivateScriptLink", Type.EmptyTypes); if (m != null) m.Invoke(sb, null); }
                    catch (Exception ex) { CoopLog.Error("LW9", ex); }
                }
            }
            finally { s_replaying = false; s_queue.Clear(); }
        }

        static bool IsHost { get { CoopConfig.EnsureInit(); return CoopConfig.IsHost; } }
        static bool IsJoiner { get { CoopConfig.EnsureInit(); return CoopConfig.IsJoiner; } }

        static List<NetworkConnection> Joiners()
        {
            var l = new List<NetworkConnection>();
            foreach (var c in NetworkServer.connections)
                if (c != null && c.connectionId != 0 && c.isConnected && OlCoop.Session.CoopHost.Verified.Contains(c.connectionId)) l.Add(c);
            return l;
        }
        static int Pending() { int n = 0; foreach (var c in Joiners()) if (!s_ready.Contains(c.connectionId)) n++; return n; }

        // 0.10.33 (user: "the opening script does not pause and wait for the other player"; 11:21 host log: level start 05.643, joiner's
        // connection verified 05.742, opening script ran 05.875 - s_defer was decided at level start, 0.1 s before the joiner counted).
        // The host now always holds level scripts from level start; the first PLAYING tick either starts the load wait (someone still
        // loading - scripts wait for them) or runs them straight away (nobody loading), as before.
        public static void OnLevelStart() { s_queue.Clear(); s_defer = IsHost; s_level_started = true; s_sent_ready = false; s_start = Time.realtimeSinceStartup; s_ready.Clear(); }
        public static void Reset()
        {
            if (s_active) Release("level ended", false);
            s_level_started = false; s_sent_ready = false; s_start = -1f; s_ready.Clear();
            s_defer = false; s_queue.Clear();
        }

        public static void Tick()
        {
            if (GameplayManager.m_gameplay_state != GameplayState.PLAYING || !s_level_started) return;
            if (IsJoiner)
            {
                if (!s_sent_ready && Client.GetClient() != null && Client.GetClient().isConnected)
                {
                    s_sent_ready = true;
                    Client.GetClient().Send(MsgReady, new IntegerMessage(1));
                    CoopLog.Write("FLOW", "joiner: our level is playing; told the host");
                }
                LogSpeed();
                return;
            }
            if (!IsHost) return;
            if (s_start >= 0f && !s_active)
            {
                int pending = Pending();
                if (pending > 0)
                {
                    s_active = true; s_hold_pos_set = false; s_ai_was = RobotManager.m_AI_enabled; RobotManager.m_AI_enabled = false;
                    CoopStatus.Set(6, Text);
                    Broadcast(1);
                    CoopLog.Write("FLOW", "host: " + pending + " joiner(s) still loading; all ships held (rotate only) and robots paused");
                }
                if (!s_active) RunDeferred("no one was still loading");
                s_start = s_active ? s_start : -1f;
                return;
            }
            if (!s_active) return;
            LogSpeed();
            int p = Pending();
            if (p == 0) Release("all players loaded", true);
            else if (Time.realtimeSinceStartup - s_start > MaxWait) Release("gave up after " + MaxWait + " s (" + p + " still loading)", true);
        }

        static void Broadcast(int v)
        {
            foreach (var c in Joiners()) c.Send(MsgHold, new IntegerMessage(v));
        }

        static void Release(string why, bool tell)
        {
            s_hold_pos_set = false;
            s_active = false; s_start = -1f;
            if (IsHost) { RobotManager.m_AI_enabled = s_ai_was; if (tell) Broadcast(0); if (tell) RunDeferred(why); }
            if (CoopStatus.Code == 6) CoopStatus.Clear();
            CoopLog.Write("FLOW", (IsHost ? "host" : "joiner") + ": load wait over - " + why + "; ships" + (IsHost ? " and robots" : "") + " released");
        }

        // Host: a joiner's level is playing.
        public static void OnReady(NetworkMessage msg)
        {
            try
            {
                int id = msg.conn.connectionId;
                s_ready.Add(id);
                CoopLog.Write("FLOW", "host: conn " + id + " has loaded and is playing" + (s_active ? " (" + Pending() + " still loading)" : ""));
                if (s_active && Pending() > 0) msg.conn.Send(MsgHold, new IntegerMessage(1));
            }
            catch (Exception ex) { CoopLog.Error("LW5", ex); }
        }

        // Joiner: hold on/off from the host.
        public static void OnHold(NetworkMessage msg)
        {
            try
            {
                int v = msg.ReadMessage<IntegerMessage>().value;
                if (v == 1 && !s_active) { s_active = true; s_hold_pos_set = false; CoopStatus.Set(6, Text); CoopLog.Write("FLOW", "joiner: host says players are still loading; ship held (rotate only)"); }
                else if (v == 0 && s_active) Release("host says all players loaded", false);
            }
            catch (Exception ex) { CoopLog.Error("LW6", ex); }
        }

        static void LogSpeed()
        {
            if (!s_active || GameManager.m_player_ship == null || GameManager.m_player_ship.c_rigidbody == null) return;
            if (Time.realtimeSinceStartup - s_speed_log < 1f) return;
            s_speed_log = Time.realtimeSinceStartup;
            CoopLog.Write("FLOW", "load wait: our ship held, speed " + GameManager.m_player_ship.c_rigidbody.velocity.magnitude.ToString("F2") + " pos " + GameManager.m_player_ship.c_transform.position);
        }

        public static void HoldShip(PlayerShip ps)
        {
            if (!s_active || ps == null || !ps.isLocalPlayer || ps.c_rigidbody == null) return;
            // 0.10.19: the 0.10.18 host log showed the held ship still drifting at 0.33 u/s (thrust added after our velocity reset
            // still integrates). Now the position is pinned too; rotation is left alone.
            if (!s_hold_pos_set) { s_hold_pos = ps.c_rigidbody.position; s_hold_pos_set = true; }
            ps.c_rigidbody.velocity = Vector3.zero;
            ps.c_rigidbody.position = s_hold_pos;
        }
    }

    [HarmonyPatch(typeof(PlayerShip), "FixedUpdateProcessControls")]
    static class LW1_HoldShip
    {
        static void Prefix(PlayerShip __instance) { try { LoadWait.HoldShip(__instance); } catch { } }
        static void Postfix(PlayerShip __instance) { try { LoadWait.HoldShip(__instance); } catch (Exception ex) { CoopLog.Error("LW1", ex); } }
    }

    [HarmonyPatch(typeof(GameplayManager), "StartLevel")]
    static class LW2_Start
    {
        static void Postfix() { try { LoadWait.OnLevelStart(); } catch (Exception ex) { CoopLog.Error("LW2", ex); } }
    }

    [HarmonyPatch(typeof(GameplayManager), "Update")]
    static class LW3_Tick
    {
        static void Postfix() { try { LoadWait.Tick(); } catch (Exception ex) { CoopLog.Error("LW3", ex); } }
    }

    [HarmonyPatch(typeof(GameplayManager), "DoneLevel")]
    static class LW4_Done
    {
        static void Prefix() { try { LoadWait.Reset(); } catch (Exception ex) { CoopLog.Error("LW4", ex); } }
    }

    [HarmonyPatch(typeof(Server), "RegisterHandlers")]
    static class LW7_ServerHandlers
    {
        static void Postfix() { CoopConfig.EnsureInit(); if (CoopConfig.IsHost) NetworkServer.RegisterHandler(LoadWait.MsgReady, LoadWait.OnReady); }
    }

    [HarmonyPatch(typeof(Client), "RegisterHandlers")]
    static class LW8_ClientHandlers
    {
        static void Postfix() { CoopConfig.EnsureInit(); if (CoopConfig.IsJoiner && Client.GetClient() != null) Client.GetClient().RegisterHandler(LoadWait.MsgHold, LoadWait.OnHold); }
    }
}
