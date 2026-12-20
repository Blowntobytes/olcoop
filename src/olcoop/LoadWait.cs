using System;
using HarmonyLib;
using Overload;
using UnityEngine;
using UnityEngine.Networking;

namespace OlCoop.World
{
    /// 0.10.17 (user: "I loaded in as host much faster ... started getting attacked before the other player loaded in. Pause the game
    /// until all players have fully loaded in with a banner ... Ship can still rotate in place but cannot move").
    /// Host only: while any connected joiner has no ship in the level yet (its AddPlayer hasn't arrived), the host's ship can't move
    /// (velocity zeroed every physics tick; rotation is untouched) and robot AI is off (joiners' robots are puppets of the host's, so
    /// they freeze too). Released when every joiner has a ship, when they disconnect, or after 120 s as a safety net.
    public static class LoadWait
    {
        public const float MaxWait = 120f;
        static bool s_active, s_ai_was;
        static float s_start = -1f;
        public static bool Holding { get { return s_active; } }

        static int Pending()
        {
            int n = 0;
            foreach (var c in NetworkServer.connections)
            {
                if (c == null || c.connectionId == 0) continue;
                bool has = false;
                if (c.playerControllers != null) foreach (var pc in c.playerControllers) if (pc != null && pc.gameObject != null) has = true;
                if (!has) n++;
            }
            return n;
        }

        public static void OnLevelStart() { s_start = Time.realtimeSinceStartup; }
        public static void Reset() { if (s_active) Release("level ended"); s_start = -1f; }

        public static void Tick()
        {
            if (!OlCoop.Session.CoopHost.Enabled || s_start < 0f || GameplayManager.m_gameplay_state != GameplayState.PLAYING) return;
            int pending = Pending();
            if (!s_active)
            {
                if (pending > 0 && Time.realtimeSinceStartup - s_start < 5f)
                {
                    s_active = true; s_ai_was = RobotManager.m_AI_enabled; RobotManager.m_AI_enabled = false;
                    CoopStatus.Set(6, "WAITING FOR OTHER PLAYERS TO LOAD");
                    CoopLog.Write("FLOW", "host: " + pending + " joiner(s) still loading; ship held (rotate only) and robots paused");
                }
                if (pending == 0 || Time.realtimeSinceStartup - s_start >= 5f) s_start = s_active ? s_start : -1f;
                return;
            }
            if (pending == 0) Release("all players loaded");
            else if (Time.realtimeSinceStartup - s_start > MaxWait) Release("gave up after " + MaxWait + " s (" + pending + " still loading)");
        }

        static void Release(string why)
        {
            s_active = false; s_start = -1f;
            RobotManager.m_AI_enabled = s_ai_was;
            if (CoopStatus.Code == 6) CoopStatus.Clear();
            CoopLog.Write("FLOW", "host: load wait over - " + why + "; ship and robots released");
        }

        public static void HoldShip(PlayerShip ps)
        {
            if (!s_active || ps == null || !ps.isLocalPlayer || ps.c_rigidbody == null) return;
            ps.c_rigidbody.velocity = Vector3.zero;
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
}
