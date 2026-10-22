// 0.10.4 (user): in the map, teleport to any player. Tap PRIMARY FIRE to pick the next player, tap SECONDARY FIRE to teleport next to
// them. A tap is a press shorter than 0.25 s; holding still zooms the map like before (stock Automap.Update zooms while FIRE_WEAPON /
// FIRE_MISSILE are held). The host places the ship at a free spot next to the target (the lockdown regroup search) and tells a joiner
// where (FNet.Teleport, kind 9); a joiner asks the host (msg 217). The map closes after a teleport. The prompt is drawn on the map's
// own HUD (UIElement.DrawMapHUD), so it shows in VR too.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Overload;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Networking.NetworkSystem;

namespace OlCoop.World
{
    public static class MapTeleport
    {
        public const short MsgRequest = 217; // J->H IntegerMessage: target netId
        const float TAP = 0.25f;
        static uint s_target;        // netId of the picked player, 0 = none
        static float s_fire_down = -1f, s_missile_down = -1f;
        static string s_status = "";
        static float s_status_until;
        static readonly System.Reflection.FieldInfo f_state = AccessTools.Field(typeof(Automap), "m_automap_state");
        static readonly System.Reflection.FieldInfo f_timer = AccessTools.Field(typeof(Automap), "m_state_timer");

        static bool Alive(PlayerShip s) { return s != null && !(bool)s.m_dying && !(bool)s.m_dead && s.gameObject.activeInHierarchy; }

        static List<Player> Others()
        {
            var l = new List<Player>();
            foreach (var p in Overload.NetworkManager.m_Players)
                if (p != null && !p.isLocalPlayer && Alive(p.c_player_ship)) l.Add(p);
            l.Sort((a, b) => a.netId.Value.CompareTo(b.netId.Value));
            return l;
        }
        static Player Target()
        {
            if (s_target == 0) return null;
            foreach (var p in Others()) if (p.netId.Value == s_target) return p;
            return null;
        }
        static void Say(string t) { s_status = t; s_status_until = Time.realtimeSinceStartup + 2.5f; }

        public static bool Usable { get { return CoopConfig.Active && !GameplayManager.IsMultiplayer && GameplayManager.AutomapActive && Others().Count > 0; } }

        /// Every frame while the map is open.
        public static void Tick()
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer || !GameplayManager.AutomapActive) { s_fire_down = s_missile_down = -1f; return; }
            float now = Time.realtimeSinceStartup;
            if (Controls.JustPressed(CCInput.FIRE_WEAPON)) s_fire_down = now;
            if (Controls.JustPressed(CCInput.FIRE_MISSILE)) s_missile_down = now;
            if (Controls.JustReleased(CCInput.FIRE_WEAPON) && s_fire_down >= 0f) { bool tap = now - s_fire_down < TAP; s_fire_down = -1f; if (tap) Cycle(); }
            if (Controls.JustReleased(CCInput.FIRE_MISSILE) && s_missile_down >= 0f) { bool tap = now - s_missile_down < TAP; s_missile_down = -1f; if (tap) Go(); }
        }

        static void Cycle()
        {
            var o = Others();
            if (o.Count == 0) { s_target = 0; return; }
            int i = 0;
            for (int k = 0; k < o.Count; k++) if (o[k].netId.Value == s_target) { i = (k + 1) % o.Count; break; }
            s_target = o[i].netId.Value;
            SFXCueManager.PlayRawSoundEffect2D(SoundEffect.hud_notify_bot_died, 0.5f, 0.15f);
        }

        static void Go()
        {
            var t = Target();
            var me = GameManager.m_player_ship;
            if (t == null) { Say("TAP " + Name(CCInput.FIRE_WEAPON) + " FIRST TO PICK A PLAYER"); return; }
            if (!Alive(me)) { Say("YOU CAN'T TELEPORT WHILE DEAD"); return; }
            if (GameplayManager.m_gameplay_state == GameplayState.EXIT) return;
            bool ok;
            if (CoopConfig.IsHost) ok = CoopFlow.HostTeleportNextTo(me, t.c_player_ship);
            else
            {
                var c = Client.GetClient();
                ok = c != null && Client.IsConnected();
                if (ok) { c.Send(MsgRequest, new IntegerMessage((int)t.netId.Value)); CoopLog.Write("FLOW", "joiner: map teleport requested to netId=" + t.netId.Value); }
            }
            if (!ok) { Say("NO ROOM NEXT TO " + OlCoop.Hud.CoopHud.NameOf(t).ToUpperInvariant()); return; }
            CloseMap();
        }

        static void CloseMap()
        {
            try
            {
                var am = GameplayManager.m_automap;
                if (am == null || f_state == null) return;
                f_timer.SetValue(am, 0.5f);
                f_state.SetValue(am, Automap.AutomapState.EXIT);
                UIManager.DestroyType(UIElementType.MAP_HUD);
            }
            catch (Exception ex) { CoopLog.Error("MapTeleport.CloseMap", ex); }
        }

        /// Host: a joiner asked to be put next to another player.
        public static void OnRequest(NetworkMessage msg)
        {
            try
            {
                uint target = (uint)msg.ReadMessage<IntegerMessage>().value;
                PlayerShip who = null, to = null;
                foreach (var p in Overload.NetworkManager.m_Players)
                {
                    if (p == null || p.c_player_ship == null) continue;
                    if (p.connectionToClient != null && p.connectionToClient.connectionId == msg.conn.connectionId) who = p.c_player_ship;
                    if (p.netId.Value == target) to = p.c_player_ship;
                }
                if (who == null || to == null) { CoopLog.Write("FLOW", "host: map teleport from conn " + msg.conn.connectionId + " to netId=" + target + ": player not found"); return; }
                CoopFlow.HostTeleportNextTo(who, to);
            }
            catch (Exception ex) { CoopLog.Error("MapTeleport.OnRequest", ex); }
        }

        static string Name(CCInput c) { return "[" + Controls.GetInputName(c) + "]"; }

        /// Drawn on the map HUD (bottom, above the control list separator).
        public static void Draw(UIElement uie)
        {
            if (!Usable) return;
            var t = Target();
            if (t == null && s_target != 0) s_target = 0;
            float y = UIManager.UI_BOTTOM - 35f;
            string line = t == null ? "TAP " + Name(CCInput.FIRE_WEAPON) + " TO PICK A PLAYER TO TELEPORT TO"
                                    : "TELEPORT TO " + (OlCoop.Hud.CoopHud.NameOf(t) ?? "?").ToUpperInvariant() + ":  TAP " + Name(CCInput.FIRE_MISSILE) + "   (NEXT PLAYER: TAP " + Name(CCInput.FIRE_WEAPON) + ")";
            uie.DrawStringSmall(line, new Vector2(0f, y), 0.5f, StringOffset.CENTER, t == null ? UIManager.m_col_ui3 : UIManager.m_col_hi4, 1f, -1f);
            if (s_status != "" && Time.realtimeSinceStartup < s_status_until)
                uie.DrawStringSmall(s_status, new Vector2(0f, y - 24f), 0.45f, StringOffset.CENTER, UIManager.m_col_damage, 1f, -1f);
        }
    }

    [HarmonyPatch(typeof(UIElement), "DrawMapHUD")]
    static class MT1_Draw
    {
        static void Postfix(UIElement __instance) { try { MapTeleport.Draw(__instance); } catch (Exception ex) { CoopLog.Error("MT1", ex); } }
    }

    [HarmonyPatch(typeof(GameplayManager), "Update")]
    static class MT2_Tick
    {
        static void Postfix() { try { MapTeleport.Tick(); } catch (Exception ex) { CoopLog.Error("MT2", ex); } }
    }

    [HarmonyPatch(typeof(Server), "RegisterHandlers")]
    static class MT3_ServerHandlers
    {
        static void Postfix() { CoopConfig.EnsureInit(); if (CoopConfig.IsHost) NetworkServer.RegisterHandler(MapTeleport.MsgRequest, MapTeleport.OnRequest); }
    }
}
