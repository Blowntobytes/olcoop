using System;
using System.Collections.Generic;
using HarmonyLib;
using Overload;
using UnityEngine;
using UnityEngine.Networking;

namespace OlCoop.World
{
    /// 0.10.26 TESTING ONLY (user: "add that key please, just for testing"). Host presses F9 in a level with a boss: the host's ship is
    /// put at a free spot near the boss (same free-spot search as joiner spawns), then every joiner is put next to the host (same as
    /// the map teleport). The boss fight still starts the normal way - fly into the arena if the lockdown hasn't started.
    public static class TestBossWarp
    {
        /// 0.10.32: off for the public release candidate (user rule: the F9 test warp must not ship enabled). Set true to test again.
        public static readonly bool Enabled = false;
        public static void Tick()
        {
            if (!Enabled || !Input.GetKeyDown(KeyCode.F9)) return;
            if (!CoopConfig.IsHost || GameplayManager.m_gameplay_state != GameplayState.PLAYING) return;
            var me = GameManager.m_player_ship;
            if (me == null || (bool)me.m_dead || (bool)me.m_dying) return;
            Robot boss = null;
            foreach (var r in RobotManager.m_master_robot_list) if (r != null && r.m_is_boss && r.alive && !r.m_dying) { boss = r; break; }
            if (boss == null) foreach (var r in Resources.FindObjectsOfTypeAll<Robot>()) if (r != null && r.m_is_boss && r.alive && r.gameObject.scene.isLoaded) { boss = r; break; }
            if (boss == null) { CoopLog.Write("TEST", "F9 boss warp: no boss in this level"); GameplayManager.AddHUDMessage("TEST: NO BOSS IN THIS LEVEL", -1, true); return; }
            var target = boss.c_transform.position;
            var sp = new LevelData.SpawnPoint(target, me.c_transform.rotation, 0);
            Session.CoopHost.IgnoreShip = me;
            bool ok;
            try { ok = Session.CoopHost.TryAroundPublic("boss", target, me.c_transform.rotation, 0, ref sp); }
            finally { Session.CoopHost.IgnoreShip = null; }
            if (!ok) { CoopLog.Write("TEST", "F9 boss warp: no free spot near the boss at " + target.ToString("F0")); GameplayManager.AddHUDMessage("TEST: NO FREE SPOT NEAR THE BOSS", -1, true); return; }
            var look = target - sp.position;
            var rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look.normalized) : sp.orientation;
            CoopFlow.MoveShip(me, sp.position, rot);
            int moved = 0;
            foreach (var p in Overload.NetworkManager.m_Players)
                if (p != null && !p.isLocalPlayer && p.c_player_ship != null && CoopFlow.HostTeleportNextTo(p.c_player_ship, me)) moved++;
            CoopLog.Write("TEST", "F9 boss warp: host moved near " + boss.robot_type + " (boss at " + target.ToString("F0") + ", hidden=" + boss.m_init_hidden + ") to " + sp.position.ToString("F1") + "; " + moved + " joiner(s) moved next to the host");
            // 0.10.27 (user: F9 put us at the boss but it never appeared - its trigger hadn't fired): start the boss fight the same way the
            // level does, by running the level's ScriptLockdownBoss. Its normal hook broadcasts it to the joiners.
            int started = 0;
            var tsl = AccessTools.TypeByName("ScriptLockdownBoss");
            if (tsl != null)
                foreach (var o in Resources.FindObjectsOfTypeAll(tsl))
                {
                    var c = o as Component;
                    if (c == null || !c.gameObject.scene.isLoaded) continue;
                    var m = AccessTools.Method(tsl, "ActivateScriptLink", Type.EmptyTypes);
                    if (m == null) continue;
                    try { m.Invoke(c, null); started++; CoopLog.Write("TEST", "F9 boss warp: ran " + c.gameObject.name + " (starts the boss fight)"); }
                    catch (Exception ex) { CoopLog.Error("TT2", ex); }
                }
            if (started == 0) CoopLog.Write("TEST", "F9 boss warp: this level has no ScriptLockdownBoss to start the fight");
            GameplayManager.AddHUDMessage(started > 0 ? "TEST: WARPED TO THE BOSS - FIGHT STARTED" : "TEST: WARPED TO THE BOSS", -1, true);
        }
    }

    /// 0.10.26 diagnostics (user: severe frame-rate loss in parts of level 15; joiner's ship still jittery on the host).
    /// Every 5 s on every PC: average fps, worst single frame, active robots, live projectiles. Host also logs, per joiner, how many
    /// control messages arrived and the shortest/longest gap between them (the host moves a joiner's ship from those).
    public static class PerfDiag
    {
        static int s_frames; static float s_worst, s_next = -1f, s_start;
        static readonly Dictionary<int, float> s_lastIn = new Dictionary<int, float>();
        static readonly Dictionary<int, int> s_count = new Dictionary<int, int>();
        static readonly Dictionary<int, float> s_gapMin = new Dictionary<int, float>(), s_gapMax = new Dictionary<int, float>();

        public static void OnInput(NetworkMessage msg)
        {
            if (msg == null || msg.conn == null) return;
            int id = msg.conn.connectionId; float now = Time.realtimeSinceStartup, last;
            if (s_lastIn.TryGetValue(id, out last))
            {
                float g = now - last; float mn, mx;
                if (!s_gapMin.TryGetValue(id, out mn) || g < mn) s_gapMin[id] = g;
                if (!s_gapMax.TryGetValue(id, out mx) || g > mx) s_gapMax[id] = g;
            }
            s_lastIn[id] = now; int c; s_count.TryGetValue(id, out c); s_count[id] = c + 1;
        }

        // 0.10.29 (user: heavy stutters with moments of no frames in co-op battles; solo hosting was smooth except at the boss's death).
        // Every frame over 50 ms gets a [HITCH] line covering the work since the previous frame's check: whether the garbage collector
        // ran, how many olcoop log lines were written (and the busiest tag), robots that appeared or died, active robots, live shots.
        static int s_hGc = -1, s_hLines, s_hRobots, s_hAlive, s_hitches;
        static void HitchCheck()
        {
            int gc = GC.CollectionCount(0), lines = CoopLog.Lines, robots = RobotManager.m_master_robot_list.Count, alive = 0, active = 0;
            foreach (var r in RobotManager.m_master_robot_list) if (r != null && r.alive) { alive++; if (r.gameObject.activeInHierarchy) active++; }
            float dt = Time.unscaledDeltaTime;
            if (s_hGc >= 0 && dt > 0.05f && s_hitches < 1000)
            {
                s_hitches++;
                string top = "-"; int topN = 0;
                foreach (var kv in CoopLog.TagCounts) if (kv.Value > topN) { topN = kv.Value; top = kv.Key; }
                int proj = 0; if (ProjectileManager.proj_list != null) foreach (var l in ProjectileManager.proj_list) if (l != null) foreach (var e in l) if (e != null && e.m_alive) proj++;
                CoopLog.Write("HITCH", (dt * 1000f).ToString("F0") + " ms frame; garbage collection " + (gc > s_hGc ? "RAN (" + (gc - s_hGc) + ")" : "no")
                    + "; olcoop log lines " + (lines - s_hLines) + (topN > 0 ? " (most: " + top + " x" + topN + ")" : "")
                    + "; robots added " + Math.Max(0, robots - s_hRobots) + ", died " + Math.Max(0, s_hAlive - alive)
                    + "; active robots " + active + ", live projectiles " + proj
                    + "; timeScale " + Time.timeScale.ToString("F2") + " slow-mo " + GameplayManager.SLOW_MO_AMOUNT.ToString("F2") + "/" + GameplayManager.SLOW_MO_TIMER.ToString("F1") + " s" + (s_hitches == 1000 ? " (cap reached, no more [HITCH] lines)" : ""));
                lines = CoopLog.Lines;
            }
            s_hGc = gc; s_hLines = lines; s_hRobots = robots; s_hAlive = alive; CoopLog.TagCounts.Clear();
        }

        public static void Tick()
        {
            if (!CoopConfig.Active || GameplayManager.m_gameplay_state != GameplayState.PLAYING) { s_next = -1f; return; }
            float now = Time.realtimeSinceStartup;
            if (s_next < 0f) { s_next = now + 5f; s_start = now; s_frames = 0; s_worst = 0f; return; }
            s_frames++; if (Time.unscaledDeltaTime > s_worst) s_worst = Time.unscaledDeltaTime;
            HitchCheck();
            if (now < s_next) return;
            int active = 0; foreach (var r in RobotManager.m_master_robot_list) if (r != null && r.alive && r.gameObject.activeInHierarchy) active++;
            // 0.10.28: proj_list is a reuse pool (ProjectileManager.FindNextProj reuses entries whose m_alive is false), so its size only ever
            // grows. Count the live entries and show the pool size separately.
            int proj = 0, pool = 0; if (ProjectileManager.proj_list != null) foreach (var l in ProjectileManager.proj_list) if (l != null) { pool += l.Count; foreach (var e in l) if (e != null && e.m_alive) proj++; }
            string line = "this PC: fps avg " + (s_frames / (now - s_start)).ToString("F0") + ", worst frame " + (s_worst * 1000f).ToString("F0") + " ms, active robots " + active + ", live projectiles " + proj + " (pool " + pool + ")";
            if (CoopConfig.IsHost)
                foreach (var kv in s_count)
                {
                    float mn, mx; s_gapMin.TryGetValue(kv.Key, out mn); s_gapMax.TryGetValue(kv.Key, out mx);
                    line += "; conn " + kv.Key + " controls in " + kv.Value + " (" + (kv.Value / 5f).ToString("F0") + "/s) gap " + (mn * 1000f).ToString("F0") + "-" + (mx * 1000f).ToString("F0") + " ms";
                }
            CoopLog.Write("PERF", line);
            s_next = now + 5f; s_start = now; s_frames = 0; s_worst = 0f; s_count.Clear(); s_gapMin.Clear(); s_gapMax.Clear();
        }
    }

    [HarmonyPatch(typeof(Server), "OnPlayerInputToServer")]
    static class PD1_Input { static void Prefix(NetworkMessage msg) { try { PerfDiag.OnInput(msg); } catch { } } }

    [HarmonyPatch(typeof(GameManager), "Update")]
    static class TT1_Tick
    {
        static void Postfix()
        {
            try { TestBossWarp.Tick(); } catch (Exception ex) { CoopLog.Error("TT1", ex); }
            try { PerfDiag.Tick(); } catch (Exception ex) { CoopLog.Error("PD2", ex); }
        }
    }
}
