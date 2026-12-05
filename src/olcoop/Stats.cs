// 0.10.9 (user, 12-02 run: "the host shows secrets, power ups etc. that were collected but the client shows 0/15, 0/72 - even level time
// is off"). The results screens (UIElement.DisplayPowerupsFound, "LEVEL TIME", the mission summary) read the level's counters on each
// machine: GameplayManager.m_secrets_found / m_secrets_not_found, m_cryos_picked_up, m_powerups_pickedup, m_game_time_elapsed and the
// *_mission totals. Secrets, cryotubes and pickups are judged by the host (a joiner's touches are forwarded), so a joiner's own counters
// stay at 0, and its level clock starts when it joined. The host sends its team counters when its level ends (msg 219); the joiner shows
// those on its end-of-level screens. Personal stats (kills by weapon, damage taken) stay each player's own.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Overload;
using UnityEngine;
using UnityEngine.Networking;

namespace OlCoop.World
{
    public class StatsMsg : MessageBase
    {
        public string level = "";
        public int secFound, secNot, cryos, cryoMask, secFoundM, secNotM, cryosM, robotsM;
        public float timeLevel, timeMission;
        public int[] pu = new int[0]; public bool[] puSecret = new bool[0];
        public override void Serialize(NetworkWriter w)
        {
            w.Write(level ?? "");
            w.Write(secFound); w.Write(secNot); w.Write(cryos); w.Write(cryoMask); w.Write(secFoundM); w.Write(secNotM); w.Write(cryosM); w.Write(robotsM);
            w.Write(timeLevel); w.Write(timeMission);
            w.Write((ushort)pu.Length); for (int i = 0; i < pu.Length; i++) { w.Write(pu[i]); w.Write(puSecret[i]); }
        }
        public override void Deserialize(NetworkReader r)
        {
            level = r.ReadString();
            secFound = r.ReadInt32(); secNot = r.ReadInt32(); cryos = r.ReadInt32(); cryoMask = r.ReadInt32();
            secFoundM = r.ReadInt32(); secNotM = r.ReadInt32(); cryosM = r.ReadInt32(); robotsM = r.ReadInt32();
            timeLevel = r.ReadSingle(); timeMission = r.ReadSingle();
            int n = r.ReadUInt16(); pu = new int[n]; puSecret = new bool[n];
            for (int i = 0; i < n; i++) { pu[i] = r.ReadInt32(); puSecret[i] = r.ReadBoolean(); }
        }
        public string Describe()
        {
            return "level=" + level + " secrets " + secFound + "/" + (secFound + secNot) + " cryos " + cryos + " powerups " + pu.Length +
                   " time " + timeLevel.ToString("F1") + " s (mission: secrets " + secFoundM + " cryos " + cryosM + " robots " + robotsM + ")";
        }
    }

    public static class CoopStats
    {
        public const short Msg = 219; // H->J StatsMsg: the host's team counters at the end of a level

        /// Host: our level just ended (escaped) - send the team counters to every joiner.
        public static void HostSend()
        {
            if (!CoopWorld.IsHost) return;
            var m = new StatsMsg
            {
                level = GameplayManager.Level != null ? GameplayManager.Level.FileName : "",
                secFound = GameplayManager.m_secrets_found, secNot = GameplayManager.m_secrets_not_found,
                cryos = GameplayManager.m_cryos_picked_up, cryoMask = GameplayManager.m_cryo_pickup_mask,
                secFoundM = GameplayManager.m_secrets_found_mission, secNotM = GameplayManager.m_secrets_not_found_mission,
                cryosM = GameplayManager.m_cryos_picked_up_mission, robotsM = GameplayManager.m_robots_killed_mission,
                timeLevel = (float)GameplayManager.m_game_time_elapsed, timeMission = (float)GameplayManager.m_game_time_mission,
            };
            var list = GameplayManager.m_powerups_pickedup;
            if (list != null)
            {
                m.pu = new int[list.Count]; m.puSecret = new bool[list.Count];
                for (int i = 0; i < list.Count; i++) { m.pu[i] = (int)list[i].type; m.puSecret[i] = list[i].secret; }
            }
            int sent = 0;
            foreach (var c in NetworkServer.connections)
                if (c != null && c.connectionId != 0 && c.isConnected && Session.CoopHost.Verified.Contains(c.connectionId)) { c.Send(Msg, m); sent++; }
            CoopLog.Write("STATS", "host: level stats sent to " + sent + " joiner(s): " + m.Describe());
        }

        static StatsMsg s_pending;
        static bool s_applied_logged;

        public static void OnStats(NetworkMessage msg)
        {
            try
            {
                s_pending = msg.ReadMessage<StatsMsg>(); s_applied_logged = false;
                CoopLog.Write("STATS", "joiner: host's level stats arrived: " + s_pending.Describe());
            }
            catch (Exception ex) { CoopLog.Error("CoopStats.OnStats", ex); }
        }

        public static void Clear() { s_pending = null; }

        /// Joiner, every frame: once our own level is over (end-of-level screens), show the host's counters. Our DoneLevel may run before
        /// or after the message arrives, so the values (mission totals too) are written again each frame until the next level loads.
        public static void JoinerTick()
        {
            var m = s_pending;
            if (m == null || !CoopConfig.IsJoiner) return;
            if (GameplayManager.m_gameplay_state == GameplayState.PLAYING || GameplayManager.m_gameplay_state == GameplayState.EXIT) return;
            if (GameplayManager.Level != null && m.level != "" && string.Compare(GameplayManager.Level.FileName, m.level, true) != 0) return;
            GameplayManager.m_secrets_found = m.secFound; GameplayManager.m_secrets_not_found = m.secNot;
            GameplayManager.m_cryos_picked_up = m.cryos; GameplayManager.m_cryo_pickup_mask = m.cryoMask;
            GameplayManager.m_secrets_found_mission = m.secFoundM; GameplayManager.m_secrets_not_found_mission = m.secNotM;
            GameplayManager.m_cryos_picked_up_mission = m.cryosM; GameplayManager.m_robots_killed_mission = m.robotsM;
            GameplayManager.m_game_time_elapsed = m.timeLevel; GameplayManager.m_game_time_mission = m.timeMission;
            var list = new List<GameplayManager.StatsPowerupInfo>();
            for (int i = 0; i < m.pu.Length; i++) { var s = new GameplayManager.StatsPowerupInfo(); s.type = (ItemType)m.pu[i]; s.secret = m.puSecret[i]; list.Add(s); }
            GameplayManager.m_powerups_pickedup = list;
            if (!s_applied_logged) { s_applied_logged = true; CoopLog.Write("STATS", "joiner: showing the host's level stats on the end-of-level screens (menu " + MenuManager.m_menu_state + ")"); }
        }
    }

    [HarmonyPatch(typeof(GameplayManager), "DoneLevel")]
    static class SS1_HostSendsStats
    {
        static void Postfix(GameplayManager.DoneReason reason)
        {
            if (reason != GameplayManager.DoneReason.Escaped || !CoopWorld.IsHost) return;
            try { CoopStats.HostSend(); } catch (Exception ex) { CoopLog.Error("SS1", ex); }
        }
    }

    [HarmonyPatch(typeof(GameplayManager), "LoadLevel")]
    static class SS2_ClearStats
    {
        static void Prefix() { CoopStats.Clear(); try { OlCoop.Robots.RobotJoinNet.ResetVisibleChecks(); } catch { } }
    }

    [HarmonyPatch(typeof(GameManager), "Update")]
    static class SS3_JoinerStatsTick
    {
        static void Postfix() { try { CoopStats.JoinerTick(); } catch (Exception ex) { CoopLog.Error("SS3", ex); } }
    }

    [HarmonyPatch(typeof(Client), "RegisterHandlers")]
    static class SS4_ClientHandlers
    {
        static void Postfix()
        {
            CoopConfig.EnsureInit();
            if (!CoopConfig.IsJoiner || Client.GetClient() == null) return;
            Client.GetClient().RegisterHandler(CoopStats.Msg, CoopStats.OnStats);
        }
    }
}
