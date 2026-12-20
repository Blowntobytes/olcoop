using System;
using System.Collections.Generic;
using HarmonyLib;
using Overload;
using UnityEngine;

namespace OlCoop.World
{
    /// 0.10.19 diagnostics (user: other players' ships skip a lot, even on LAN). No cause is known yet; this measures it.
    /// Every 5 s, per remote ship as seen on this machine: frames rendered, frames where it moved, the longest run of frames
    /// where it did NOT move (a "freeze" before a jump), and the largest single-frame jump. Smooth motion = moved on almost every
    /// frame and small jumps; skipping = long still runs followed by big jumps.
    public static class ShipDiag
    {
        class St { public Vector3 last; public int frames, moved, still, maxStill; public float maxJump; public bool has; }
        static readonly Dictionary<uint, St> s = new Dictionary<uint, St>();
        static float s_next;
        // 0.10.20: snapshot arrival timing (joiner) and this machine's physics tick rate (all).
        static int s_snaps, s_ticks; static float s_last_snap = -1f, s_gap_min = 999f, s_gap_max;
        public static void OnSnapshot()
        {
            float now = Time.realtimeSinceStartup;
            if (s_last_snap > 0f) { float g = now - s_last_snap; if (g < s_gap_min) s_gap_min = g; if (g > s_gap_max) s_gap_max = g; }
            s_last_snap = now; s_snaps++;
        }
        public static void OnTick() { s_ticks++; }

        public static void Tick()
        {
            if (!CoopConfig.Active || GameplayManager.m_gameplay_state != GameplayState.PLAYING) { s.Clear(); return; }
            foreach (var p in Overload.NetworkManager.m_Players)
            {
                if (p == null || p.isLocalPlayer || p.c_player_ship == null) continue;
                uint id = p.netId.Value;
                St t; if (!s.TryGetValue(id, out t)) { t = new St(); s[id] = t; }
                var pos = p.c_player_ship.c_transform.position;
                t.frames++;
                if (t.has)
                {
                    float d = (pos - t.last).magnitude;
                    if (d > 0.0005f) { t.moved++; if (t.still > t.maxStill) t.maxStill = t.still; t.still = 0; if (d > t.maxJump) t.maxJump = d; }
                    else t.still++;
                }
                t.last = pos; t.has = true;
            }
            if (Time.realtimeSinceStartup < s_next) return;
            s_next = Time.realtimeSinceStartup + 5f;
            CoopLog.Write("SMOOTH", "this PC: physics ticks=" + s_ticks + " (" + (s_ticks / 5f).ToString("F0") + "/s, fixedDeltaTime=" + (Time.fixedDeltaTime * 1000f).ToString("F2") +
                " ms, VR=" + GameplayManager.VRActive + ")" + (CoopConfig.IsJoiner ? " ship snapshots from host=" + s_snaps + " (" + (s_snaps / 5f).ToString("F0") + "/s) gap min/max=" +
                (s_snaps > 1 ? (s_gap_min * 1000f).ToString("F0") + "/" + (s_gap_max * 1000f).ToString("F0") + " ms" : "-") : ""));
            s_ticks = 0; s_snaps = 0; s_gap_min = 999f; s_gap_max = 0f;
            foreach (var kv in s)
            {
                var t = kv.Value;
                if (t.frames < 2) continue;
                CoopLog.Write("SMOOTH", "remote ship netId=" + kv.Key + ": frames=" + t.frames + " moved=" + t.moved + " longestStill=" + Math.Max(t.maxStill, t.still) +
                    " frames maxJump=" + t.maxJump.ToString("F2") + " fps=" + (t.frames / 5f).ToString("F0"));
                t.frames = 0; t.moved = 0; t.maxStill = 0; t.maxJump = 0f;
            }
        }
    }

    [HarmonyPatch(typeof(Client), "OnPlayerSnapshotToClient")]
    static class SD2_StockSnap { static void Postfix() { try { ShipDiag.OnSnapshot(); } catch { } } }

    [HarmonyPatch]
    static class SD3_OlmodSnap
    {
        public const string OlmodTarget = "GameMod.MPNoPositionCompression_RegisterHandlers:OnNewPlayerSnapshotToClient";
        static bool Prepare() { return TargetMethod() != null; }
        static System.Reflection.MethodBase TargetMethod() { var t = AccessTools.TypeByName("GameMod.MPNoPositionCompression_RegisterHandlers"); return t == null ? null : AccessTools.Method(t, "OnNewPlayerSnapshotToClient"); }
        static void Postfix() { try { ShipDiag.OnSnapshot(); } catch { } }
    }

    [HarmonyPatch(typeof(PlayerShip), "FixedUpdateAll")]
    static class SD4_Tick { static void Postfix() { ShipDiag.OnTick(); } }

    [HarmonyPatch(typeof(GameManager), "LateUpdate")]
    static class SD1_Tick
    {
        static void Postfix() { try { ShipDiag.Tick(); } catch (Exception ex) { CoopLog.Error("SD1", ex); } }
    }
}
