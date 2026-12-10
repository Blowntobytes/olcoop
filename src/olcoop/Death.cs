using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Overload;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Networking.NetworkSystem;

namespace OlCoop.Death
{
    /// <summary>
    /// Co-op death modes (docs/death-design.md), chosen by the host in the F8 options window:
    ///  SPECTATE - a dead player watches living teammates until the level ends; all dead = level restart.
    ///  RESPAWN  - a dead player respawns next to a living teammate after a cooldown; all dead at once = level restart.
    ///  HARDCORE - any death restarts the level for everyone.
    /// The host decides everything; joiners only display it.
    /// </summary>
    public enum DeathMode { Spectate = 0, Respawn = 1, Hardcore = 2 }

    public static class CoopSettings
    {
        public static DeathMode Mode = DeathMode.Respawn;
        /// 0.7.0 (user): challenge mode fixes the death rule - infinite: spectate until everyone is dead; countdown: respawn after the
        /// cooldown (like multiplayer). Campaign uses the CO-OP OPTIONS choice.
        public static DeathMode Effective
        {
            get
            {
                if (!GameplayManager.IsChallengeMode) return Mode;
                return ChallengeManager.CountdownMode ? DeathMode.Respawn : DeathMode.Spectate;
            }
        }
        public static float RespawnDelay = 10f;
        public static bool FriendlyFire = false;
        /// 0.10.7: host setting - may a NEW player join once the run has started (players from the run may always rejoin).
        public static bool JoinInProgress = true;
        /// Local preference (not set by the host): pilot names above teammates.
        public static bool ShowNames = true;
        public static int FlareColor = 0; // own setting (0.6.8): index into OlCoop.World.CoopFlares.Names
        public const float MinDelay = 3f, MaxDelay = 60f;
        public static bool FromHost; // joiner: values came from the host

        static string FilePath
        {
            get
            {
                string d = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                return Path.Combine(string.IsNullOrEmpty(d) ? "." : d, "olcoop-settings.txt");
            }
        }

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var kv = line.Split('=');
                    if (kv.Length != 2) continue;
                    string k = kv[0].Trim().ToLowerInvariant(), v = kv[1].Trim();
                    if (k == "deathmode") { try { Mode = (DeathMode)Enum.Parse(typeof(DeathMode), v, true); } catch { } }
                    if (k == "flarecolor") { int fc; if (int.TryParse(v, out fc)) FlareColor = fc; }
                    if (k == "shownames") ShowNames = !(v == "0" || v.ToLowerInvariant() == "false" || v.ToLowerInvariant() == "off");
                    if (k == "joininprogress") JoinInProgress = !(v == "0" || v.ToLowerInvariant() == "false" || v.ToLowerInvariant() == "off");
                    if (k == "friendlyfire") FriendlyFire = v == "1" || v.ToLowerInvariant() == "true" || v.ToLowerInvariant() == "on";
                    if (k == "respawndelay")
                    {
                        float f;
                        if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f))
                            RespawnDelay = Mathf.Clamp(f, MinDelay, MaxDelay);
                    }
                }
                CoopLog.Write("SETTINGS", "loaded " + Describe());
            }
            catch (Exception ex) { CoopLog.Error("CoopSettings.Load", ex); }
        }

        public static void Save()
        {
            try
            {
                File.WriteAllText(FilePath, "# olcoop co-op options (host decides for everyone)\r\ndeathmode=" + Mode + "\r\nrespawndelay=" +
                    RespawnDelay.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "\r\nfriendlyfire=" + (FriendlyFire ? "on" : "off") +
                    "\r\njoininprogress=" + (JoinInProgress ? "on" : "off") +
                    "\r\n# shownames is your own setting, not the host's\r\nshownames=" + (ShowNames ? "on" : "off") + "\r\nflarecolor=" + FlareColor + "\r\n");
            }
            catch (Exception ex) { CoopLog.Error("CoopSettings.Save", ex); }
        }

        /// Host: push the current settings to every verified joiner.
        public static void Broadcast()
        {
            if (!CoopConfig.IsHost || !NetworkServer.active) return;
            var m = new ConfigMsg { mode = (byte)Mode, delay = RespawnDelay, ff = FriendlyFire };
            foreach (var c in NetworkServer.connections)
                if (c != null && c.connectionId != 0 && c.isConnected && Session.CoopHost.Verified.Contains(c.connectionId)) c.Send(DNet.Config, m);
            if (GameplayManager.LevelIsLoaded) GameplayManager.AddHUDMessage("CO-OP: " + Describe().ToUpperInvariant() + (FriendlyFire ? " - FRIENDLY FIRE ON" : ""), -1, true);
            FriendlyFireRules.Apply();
        }

        public static string Describe()
        {
            switch (Mode)
            {
                case DeathMode.Spectate: return "SPECTATE (dead players watch until the level ends)";
                case DeathMode.Respawn: return "RESPAWN after " + RespawnDelay.ToString("0") + "s";
                default: return "HARDCORE (any death restarts the level)";
            }
        }
    }

    // ----------------------------------------------------------------- messages
    public static class DNet
    {
        public const short Config = 172;       // H->J  mode + delay
        public const short RespawnTimer = 173; // H->J  netId + seconds (or -1 = waiting for a living teammate)
        public const short TeamReset = 175;    // H->J  reason
        public const short Died = 220;         // H->J  "netId|NAME" (0.10.9: a teammate's death on everyone's HUD)
    }

    public class ConfigMsg : MessageBase
    {
        public byte mode; public float delay; public bool ff;
        public override void Serialize(NetworkWriter w) { w.Write(mode); w.Write(delay); w.Write(ff); }
        public override void Deserialize(NetworkReader r) { mode = r.ReadByte(); delay = r.ReadSingle(); ff = r.ReadBoolean(); }
    }

    public class TimerMsg : MessageBase
    {
        public uint netId; public float seconds;
        public override void Serialize(NetworkWriter w) { w.Write(netId); w.Write(seconds); }
        public override void Deserialize(NetworkReader r) { netId = r.ReadUInt32(); seconds = r.ReadSingle(); }
    }

    // ----------------------------------------------------------------- shared state
    public static class CoopDeath
    {
        public static bool Active { get { CoopConfig.EnsureInit(); return CoopConfig.Active && !GameplayManager.IsMultiplayer && (Session.CoopSession.InLevel || GameplayManager.IsMultiplayerActive); } }
        public static bool IsHost { get { return Active && CoopConfig.IsHost && Server.IsActive(); } }

        // host bookkeeping
        static readonly Dictionary<uint, float> s_death_time = new Dictionary<uint, float>();
        static readonly HashSet<uint> s_timer_sent = new HashSet<uint>();
        static float s_reset_at = -1f;
        static bool s_reset_latched;
        /// an exit has started this level. Exits win over deaths: no respawn timers, no hardcore/team-wipe restart; dead
        /// players are revived next to the exit by CoopFlow instead.
        public static bool ExitInProgress;

        // local display
        static float s_local_respawn_at = -1f; static int s_last_shown = -1;

        public static void ResetForLevel()
        {
            s_death_time.Clear(); s_timer_sent.Clear(); s_reset_at = -1f; s_reset_latched = false; ExitInProgress = false;
            s_local_respawn_at = -1f; s_last_shown = -1;
            Hud.CoopHud.ClearRespawn();
            Spectate.Stop(null);
        }

        static bool Alive(PlayerShip s) { return s != null && !(bool)s.m_dying && !(bool)s.m_dead; }

        public static List<PlayerShip> Ships()
        {
            var l = new List<PlayerShip>();
            foreach (var p in Overload.NetworkManager.m_Players) if (p != null && p.c_player_ship != null) l.Add(p.c_player_ship);
            return l;
        }

        // ---------------- host tick
        public static void HostTick()
        {
            // Not PLAYING-only: the host may have the map (AUTOMAP) or the Esc menu (MENUS) open; nothing is paused in co-op.
            if (!IsHost || !GameplayManager.LevelIsLoaded || GameplayManager.m_gameplay_state == GameplayState.EXIT || ExitInProgress) return;
            float now = Time.time;
            var ships = Ships();
            int alive = 0;
            foreach (var s in ships)
            {
                uint id = s.c_player.netId.Value;
                if (Alive(s)) { alive++; s_death_time.Remove(id); s_timer_sent.Remove(id); continue; }
                if (!s_death_time.ContainsKey(id))
                {
                    s_death_time[id] = now;
                    CoopLog.Write("DEATH", "player netId=" + id + " died; mode=" + CoopSettings.Effective + " alive=" + ships.FindAll(Alive).Count);
                    try { AnnounceDeath(s); } catch (Exception ex) { CoopLog.Error("AnnounceDeath", ex); }
                    if (CoopSettings.Effective == DeathMode.Hardcore) ScheduleReset("HARDCORE - A PLAYER DIED");
                }
            }
            // 0.7.0: countdown challenge respawns like multiplayer - the clock, not deaths, ends the run
            bool countdown = GameplayManager.IsChallengeMode && ChallengeManager.CountdownMode;
            if (s_reset_at < 0f && ships.Count > 0 && alive == 0 && !countdown) ScheduleReset("TEAM WIPED");
            // 0.10.9 (user, 12-02 run): the escape countdown ran out (21:57, after a secret level). Stock EscapeUpdate kills each machine's
            // OWN ship once (m_escape_count = -1) and expects single player's game over; in co-op the dead respawned, the timer stayed
            // negative (-53 s on the host) and the level never ended - the host was stuck until a joiner, rejoining with a fresh local
            // countdown, found the exit. A run-out timer restarts the level for everyone, like single player's reload.
            if (s_reset_at < 0f && GameplayManager.MustEscape && !GameplayManager.EscapeAlien && GameplayManager.EscapeTimer < 0f && !GameplayManager.IsChallengeMode
                && GameplayManager.Level != null && !GameplayManager.Level.IsSecret)
                ScheduleReset("THE ESCAPE TIMER RAN OUT");

            if (s_reset_at >= 0f)
            {
                if (now >= s_reset_at) DoReset();
                return;
            }

            if (CoopSettings.Effective != DeathMode.Respawn) return;
            foreach (var s in ships)
            {
                if (Alive(s)) continue;
                uint id = s.c_player.netId.Value;
                float t0; if (!s_death_time.TryGetValue(id, out t0)) continue;
                float left = t0 + CoopSettings.RespawnDelay - now;
                if (!s_timer_sent.Contains(id)) { SendTimer(id, left); s_timer_sent.Add(id); }
                if (left > 0f || !(bool)s.m_dead) continue; // wait for the cooldown and the death animation
                // 0.10.4 (user: the only player inside a lockdown died and nobody could get back in): a player who died inside a running
                // lockdown comes back inside - next to a living teammate in the room, or where they died if nobody is alive in there.
                bool lockInside = OlCoop.World.CoopLockdownRoom.Active && OlCoop.World.CoopLockdownRoom.Inside(s);
                if (lockInside)
                {
                    var inRoom = OlCoop.World.CoopLockdownRoom.LivingInside(null);
                    if (inRoom != null) { CoopLog.Write("DEATH", "died inside the lockdown; respawning next to netId=" + inRoom.c_player.netId.Value + " (also inside)"); ServerRespawn(s, inRoom); }
                    else RespawnNearSpot(s, s.c_transform.position, s.c_transform.rotation, "inside the lockdown, nobody alive in it");
                    s_death_time.Remove(id); s_timer_sent.Remove(id);
                    continue;
                }
                var anchor = PickAnchor(s);
                if (anchor == null)
                {
                    // countdown challenge with nobody alive: back at one of the level's start points
                    if (countdown && GameManager.m_level_data != null && GameManager.m_level_data.m_player_spawn_points != null && GameManager.m_level_data.m_player_spawn_points.Length > 0)
                    {
                        var sps = GameManager.m_level_data.m_player_spawn_points;
                        var sp0 = sps[UnityEngine.Random.Range(0, sps.Length)];
                        RespawnAt(s, sp0.position, sp0.orientation, "countdown challenge, nobody alive");
                    }
                    continue;
                }
                ServerRespawn(s, anchor);
                s_death_time.Remove(id); s_timer_sent.Remove(id);
            }
        }

        static PlayerShip PickAnchor(PlayerShip dead)
        {
            PlayerShip best = null; float bd = float.MaxValue;
            foreach (var s in Ships())
            {
                if (s == dead || !Alive(s)) continue;
                float d = (s.c_transform.position - dead.c_transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        /// 0.10.4: respawn at a free spot around a position (the same search as next to a teammate).
        static void RespawnNearSpot(PlayerShip s, Vector3 pos, Quaternion rot, string why)
        {
            var sp = new LevelData.SpawnPoint(pos, rot, 0);
            Session.CoopHost.IgnoreShip = s;
            try { Session.CoopHost.TryAroundPublic("lockdown room", pos, rot, UnityEngine.Random.Range(0, 12), ref sp); }
            finally { Session.CoopHost.IgnoreShip = null; }
            RespawnAt(s, sp.position, sp.orientation, why);
        }

        static void ServerRespawn(PlayerShip s, PlayerShip anchor)
        {
            var sp = new LevelData.SpawnPoint(anchor.c_transform.position - anchor.c_transform.forward * 4f, anchor.c_transform.rotation, 0);
            Session.CoopHost.IgnoreShip = s;
            try { Session.CoopHost.TryAroundPublic("teammate", anchor.c_transform.position, anchor.c_transform.rotation, UnityEngine.Random.Range(0, 12), ref sp); }
            finally { Session.CoopHost.IgnoreShip = null; }
            s.c_transform.position = sp.position; s.c_transform.rotation = sp.orientation;
            NetworkSpawnPlayer.StartSpawnInvul(s.c_player);
            s.c_player.m_input_deficit = 0;
            s.m_death_stats_recorded = false;
            Server.RespawnPlayer(s.c_player, sp.position, sp.orientation);
            CoopLog.Write("DEATH", "respawned netId=" + s.c_player.netId.Value + " near netId=" + anchor.c_player.netId.Value + " at " + sp.position.ToString("F1"));
        }

        /// Host: an exit started. Cancel a pending hardcore/team-wipe restart and stop death handling for the rest of the level.
        public static void CancelForExit()
        {
            if (ExitInProgress) return;
            ExitInProgress = true;
            if (s_reset_at >= 0f) CoopLog.Write("DEATH", "level restart cancelled: the team is exiting");
            s_reset_at = -1f; s_reset_latched = true;
        }

        /// Host: bring a dead ship back at an exact spot (used to put dead players into the exit sequence).
        public static void RespawnAt(PlayerShip s, Vector3 pos, Quaternion rot, string why)
        {
            s.c_transform.position = pos; s.c_transform.rotation = rot;
            NetworkSpawnPlayer.StartSpawnInvul(s.c_player);
            s.c_player.m_input_deficit = 0;
            s.m_death_stats_recorded = false;
            Server.RespawnPlayer(s.c_player, pos, rot);
            s_death_time.Remove(s.c_player.netId.Value); s_timer_sent.Remove(s.c_player.netId.Value);
            CoopLog.Write("DEATH", "revived netId=" + s.c_player.netId.Value + " at " + pos.ToString("F1") + " (" + why + ")");
        }

        /// Joiner: the team is exiting; don't leave for a restart that the host has cancelled.
        public static void CancelLeave()
        {
            if (s_leave_at < 0f) return;
            s_leave_at = -1f;
            CoopLog.Write("DEATH", "restart leave cancelled: the team is exiting");
        }

        /// 0.10.9 (user): tell everyone when a teammate dies. The dying player gets the stock death screen/messages already.
        static void AnnounceDeath(PlayerShip s)
        {
            if (s == null || s.c_player == null) return;
            string name = Hud.CoopHud.NameOf(s.c_player);
            if (string.IsNullOrEmpty(name)) name = "A TEAMMATE";
            name = name.ToUpperInvariant();
            uint id = s.c_player.netId.Value;
            if (!s.c_player.isLocalPlayer) ShowDeath(name);
            var m = new StringMessage(id + "|" + name);
            foreach (var c in NetworkServer.connections)
                if (c != null && c.connectionId != 0 && c.isConnected && Session.CoopHost.Verified.Contains(c.connectionId)) c.Send(DNet.Died, m);
        }
        public static void ShowDeath(string name)
        {
            GameplayManager.AddHUDMessage(name + " WAS DESTROYED", -1, true);
            CoopLog.Write("DEATH", "HUD: " + name + " was destroyed");
        }

        static void SendTimer(uint netId, float seconds)
        {
            var m = new TimerMsg { netId = netId, seconds = seconds };
            foreach (var c in NetworkServer.connections)
                if (c != null && c.connectionId != 0 && c.isConnected && Session.CoopHost.Verified.Contains(c.connectionId)) c.Send(DNet.RespawnTimer, m);
            OnTimer(netId, seconds); // host's own display
        }

        static string s_reset_reason;
        /// 0.10.9: set by a restart; StartLevel's postfix logs the host's restored loadout (stock RESTART LEVEL data).
        public static bool RestartPending;
        static string Ending { get { return GameplayManager.IsChallengeMode ? " - RUN OVER" : " - RESTARTING LEVEL"; } }
        static void ScheduleReset(string reason)
        {
            if (s_reset_latched) return;
            s_reset_latched = true;
            s_reset_at = Time.time + 4f;
            s_reset_reason = reason;
            CoopLog.Write("DEATH", "level reset scheduled: " + reason);
            var m = new StringMessage(reason);
            foreach (var c in NetworkServer.connections)
                if (c != null && c.connectionId != 0 && c.isConnected && Session.CoopHost.Verified.Contains(c.connectionId)) c.Send(DNet.TeamReset, m);
            GameplayManager.AddHUDMessage("CO-OP: " + reason + Ending, -1, true);
        }

        static void DoReset()
        {
            s_reset_at = -1f;
            if (GameplayManager.IsChallengeMode)
            {
                // 0.7.0: a co-op challenge run isn't restarted - it ends for everyone with the results screen
                OlCoop.Challenge.CoopChallenge.HostEndRun(s_reset_reason ?? "TEAM WIPED");
                return;
            }
            CoopLog.Write("DEATH", "restarting level for everyone");
            RestartPending = true;
            Spectate.Stop(GameManager.m_player_ship);
            GameplayManager.DoneLevel(GameplayManager.DoneReason.Quit);
            try { OlCoop.World.HostReady.SkipGateForRestart(); } catch (Exception ex) { CoopLog.Error("reset gate", ex); }
            GameplayManager.CreateRestartGame();
            GameplayManager.m_between_level_start = Time.realtimeSinceStartup;
            GameplayManager.SwitchToMenu(MenuState.PLAY_GAME);
        }

        static float s_leave_at = -1f;

        /// Joiner: the host is about to reload the level. Leave ours cleanly (the host's reload would otherwise unspawn our ship and
        /// leave the client half torn down), wait in the main menu while connected, and let the rejoin request fetch the new level.
        public static void JoinerLeaveForRestart()
        {
            if (!CoopConfig.IsJoiner) return;
            s_leave_at = Time.realtimeSinceStartup + 2f; // let the message be seen first; the host reloads after 4 s
        }

        public static void JoinerLeaveTick()
        {
            if (s_leave_at < 0f || Time.realtimeSinceStartup < s_leave_at) return;
            s_leave_at = -1f;
            if (!GameplayManager.LevelIsLoaded && GameManager.m_game_state != GameManager.GameState.GAMEPLAY) return;
            CoopLog.Write("DEATH", "leaving the level for the host's restart; will rejoin from the main menu");
            Spectate.Stop(null);
            Hud.CoopHud.ClearRespawn();
            GameplayManager.DoneLevel(GameplayManager.DoneReason.Quit);
            UIManager.DestroyAll(true);
            GameplayManager.SwitchToMenu(MenuState.MAIN_MENU);
            Session.CoopClient.RejoinSoon();
        }

        // ---------------- every peer
        public static void OnTimer(uint netId, float seconds)
        {
            var me = GameManager.m_local_player;
            if (me == null || me.netId.Value != netId) return;
            s_local_respawn_at = Time.time + Mathf.Max(0f, seconds);
            s_last_shown = -1;
            Hud.CoopHud.SetRespawnAt(s_local_respawn_at);
        }

        public static void LocalTick()
        {
            var ship = GameManager.m_player_ship;
            if (ship == null) return;
            // Only an alive ship clears the countdown: the host sends it when the ship starts DYING, before m_dead is set.
            if (!(bool)ship.m_dead && !(bool)ship.m_dying) { s_local_respawn_at = -1f; Hud.CoopHud.ClearRespawn(); return; }
            // The countdown itself is the yellow MP-style digits (Hud.CoopHud); only the end needs a message.
            if (CoopSettings.Effective == DeathMode.Respawn && s_local_respawn_at > 0f && s_last_shown != 0 && Time.time >= s_local_respawn_at)
            {
                s_last_shown = 0;
                GameplayManager.AddHUDMessage("RESPAWNING NEXT TO A TEAMMATE...", -1, true);
            }
        }

        // Called from our DeadUpdate replacement once the death fade finishes.
        public static void EnterDeadState(PlayerShip ship)
        {
            if (!ship.isLocalPlayer) return;
            PlayerShip.DeathPaused = false; // stock MP death pause (static, survives level loads); co-op never uses it
            UIManager.SetScreenFade(0f);
            UIManager.ShowCinematicBars(false);
            CoopLog.Write("DEATH", "local dead state reached; mode=" + CoopSettings.Effective);
            if (CoopSettings.Effective == DeathMode.Hardcore) return;
            Spectate.Start(ship);
            if (CoopSettings.Effective == DeathMode.Spectate)
                GameplayManager.AddHUDMessage("YOU DIED - SPECTATING UNTIL THE LEVEL ENDS (FIRE TO SWITCH)", -1, true);
        }



        /// Replacement for PlayerShip.DeadUpdate in co-op: never ends the level, keeps the ship dead until the host respawns it.
        public static void DeadUpdate(PlayerShip s)
        {
            if (s.m_dead_timer > 0f)
            {
                s.m_dead_timer -= RUtility.FRAMETIME_GAME;
                s.c_rigidbody.velocity *= 0.95f;
                if (s.isLocalPlayer) UIManager.SetScreenFade(Mathf.Clamp01(1f - s.m_dead_timer * 4f));
                if (s.m_dead_timer <= 0f) { s.m_dead_timer = -1f; EnterDeadState(s); }
            }
            if (s.isLocalPlayer) Spectate.Tick(s);
        }

        static readonly Dictionary<int, List<MeshRenderer>> s_hidden = new Dictionary<int, List<MeshRenderer>>();

        /// Hide only renderers that are currently visible, and later re-show exactly those (some ship meshes are normally off).
        public static void HideShip(PlayerShip s, bool hide) { HideShip(s, hide, false); }

        /// keepCockpit (0.6.4, spectating): hide only the outside model; the cockpit (PlayerShip.c_cockpit, active on remote ships too)
        /// stays visible, so the spectator sees the followed ship's interior.
        public static void HideShip(PlayerShip s, bool hide, bool keepCockpit)
        {
            if (s == null) return;
            Transform cockpit = keepCockpit && s.c_cockpit != null ? s.c_cockpit.transform : null;
            int key = s.GetInstanceID();
            List<MeshRenderer> list;
            if (hide)
            {
                if (!s_hidden.TryGetValue(key, out list)) { list = new List<MeshRenderer>(); s_hidden[key] = list; }
                // 0.6.14: never touch the viewer's UI surface (_ui_mesh sits under the local ship's camera rig). Hiding it is
                // what blanked the whole HUD - and the respawn timer - while spectating (log: uiRenderer=False).
                var v = GameManager.m_viewer; Transform ui = v != null ? v.c_ui_mesh_transform : null;
                foreach (var r in s.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.enabled && (cockpit == null || !r.transform.IsChildOf(cockpit)) && (ui == null || !r.transform.IsChildOf(ui))) { r.enabled = false; list.Add(r); }
            }
            else if (s_hidden.TryGetValue(key, out list))
            {
                foreach (var r in list) if (r != null) r.enabled = true;
                s_hidden.Remove(key);
            }
        }

        // ---- things the death sequence turns off that a mid-level respawn must turn back on
        static readonly Dictionary<int, bool> s_headlights = new Dictionary<int, bool>();
        static readonly MethodInfo m_toggle_headlights = AccessTools.Method(typeof(PlayerShip), "ToggleHeadlights");
        static readonly FieldInfo f_blur = AccessTools.Field(typeof(Viewer), "m_damage_blur_strength");
        static readonly FieldInfo f_overbright = AccessTools.Field(typeof(Viewer), "m_damage_overbrighten");

        public static void NoteDying(PlayerShip s) { if (s != null) s_headlights[s.GetInstanceID()] = s.m_headlights_on; }

        public static void FixAfterRespawn(PlayerShip s)
        {
            bool hl;
            if (s_headlights.TryGetValue(s.GetInstanceID(), out hl) && hl && !s.m_headlights_on && m_toggle_headlights != null)
                m_toggle_headlights.Invoke(s, null);
            s_headlights.Remove(s.GetInstanceID());

            if (s.c_mesh_collider != null) s.c_mesh_collider.enabled = true;
            if (s.c_level_collider != null) s.c_level_collider.enabled = true;
            if (s.c_rigidbody != null) { s.c_rigidbody.isKinematic = false; s.c_rigidbody.detectCollisions = true; }
            if (s.c_mesh_collider_trans != null && s.c_mesh_collider_trans.parent == null) s.c_mesh_collider_trans.position = s.c_transform.position;

            if (s.isLocalPlayer)
            {
                UIManager.SetScreenFade(0f);
                UIManager.ShowCinematicBars(false);
                var v = s.c_viewer ?? GameManager.m_viewer;
                if (v != null) { if (f_blur != null) f_blur.SetValue(v, 0f); if (f_overbright != null) f_overbright.SetValue(v, 0f); }
            }
            CoopLog.Write("DEATH", "after respawn netId=" + s.c_player.netId.Value + " local=" + s.isLocalPlayer +
                " meshCol=" + (s.c_mesh_collider != null && s.c_mesh_collider.enabled) + " levelCol=" + (s.c_level_collider != null && s.c_level_collider.enabled) +
                " kinematic=" + (s.c_rigidbody != null && s.c_rigidbody.isKinematic) + " detect=" + (s.c_rigidbody != null && s.c_rigidbody.detectCollisions) +
                " layer=" + s.gameObject.layer + " meshLayer=" + (s.c_mesh_collider != null ? s.c_mesh_collider.gameObject.layer : -1) +
                " detached=" + (s.c_mesh_collider_trans != null && s.c_mesh_collider_trans.parent == null) + " headlights=" + s.m_headlights_on);
        }
    }

    // ----------------------------------------------------------------- spectate camera
    public static class Spectate
    {
        static GameObject s_rig;
        static PlayerShip s_target;
        static PlayerShip s_owner;

        public static bool On { get { return s_rig != null; } }
        public static PlayerShip Target { get { return s_rig != null ? s_target : null; } }
        static bool s_cockpit_was_active = true;

        /// Where the followed pilot's eyes are: the ship's camera parent (cockpit view), else the ship's centre.
        static Transform Eye(PlayerShip t) { return t.m_camera_parent != null ? t.m_camera_parent : t.c_transform; }

        static void ShowCockpit(PlayerShip t, bool on)
        {
            if (t == null || t.c_cockpit == null) return;
            if (on) { s_cockpit_was_active = t.c_cockpit.activeSelf; if (!s_cockpit_was_active) t.c_cockpit.SetActive(true); }
            else if (!s_cockpit_was_active) t.c_cockpit.SetActive(false);
        }

        // 0.4.20: spectators saw a darker level and no headlights from the ship they followed (11:13 run). A remote ship's lights are
        // ordinary Auto lights competing for the few per-pixel light slots, while our own ship's lights are dead/off. While following a
        // ship, its lights render per-pixel and death screen effects are cleared; its light state is logged to confirm the cause.
        static readonly List<KeyValuePair<Light, LightRenderMode>> s_lights = new List<KeyValuePair<Light, LightRenderMode>>();
        static readonly FieldInfo f_blur = AccessTools.Field(typeof(Viewer), "m_damage_blur_strength");
        static readonly FieldInfo f_over = AccessTools.Field(typeof(Viewer), "m_damage_overbrighten");

        static void BoostLights(PlayerShip t)
        {
            RestoreLights();
            if (t == null || t.c_lights == null) return;
            foreach (var l in t.c_lights)
                if (l != null) { s_lights.Add(new KeyValuePair<Light, LightRenderMode>(l, l.renderMode)); l.renderMode = LightRenderMode.ForcePixel; }
            LogLights("following", t);
        }

        static void RestoreLights()
        {
            foreach (var kv in s_lights) if (kv.Key != null) kv.Key.renderMode = kv.Value;
            s_lights.Clear();
        }

        static void KeepLights(PlayerShip t)
        {
            if (t == null || t.c_lights == null) return;
            var v = GameManager.m_viewer;
            if (v != null) { try { if (f_blur != null) f_blur.SetValue(v, 0f); if (f_over != null) f_over.SetValue(v, 0f); } catch { } }
        }

        static void LogLights(string why, PlayerShip t)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.Append(why).Append(" netId=").Append(t.c_player.netId.Value).Append(" headlightsOn=").Append(t.m_headlights_on)
                  .Append(" unlock=").Append(t.c_player.m_unlock_headlight).Append(" pixelLights=").Append(QualitySettings.pixelLightCount).Append(" lights=");
                for (int i = 0; i < t.c_lights.Length; i++)
                {
                    var l = t.c_lights[i];
                    if (l == null) { sb.Append("[null]"); continue; }
                    sb.Append("[").Append(i).Append(' ').Append(l.type).Append(" on=").Append(l.enabled && l.gameObject.activeInHierarchy)
                      .Append(" i=").Append(l.intensity.ToString("F2")).Append(" r=").Append(l.range.ToString("F0")).Append(' ').Append(l.renderMode).Append("]");
                }
                CoopLog.Write("SPECT", sb.ToString());
            }
            catch (Exception ex) { CoopLog.Error("LogLights", ex); }
        }

        static int s_last_frame = -1;
        static float s_next_log, s_next_light_log;
        static int s_reparents;

        static Transform Cam()
        {
            var c = Camera.main;
            if (c != null) return c.transform;
            return s_owner != null ? s_owner.c_camera_transform : null;
        }

        static void Attach()
        {
            var cam = Cam();
            if (cam == null || s_rig == null || cam.parent == s_rig.transform) return;
            if (s_reparents++ < 5)
                CoopLog.Write("SPECT", "camera re-attached (was parent=" + (cam.parent != null ? cam.parent.name : "null") + ")");
            cam.parent = s_rig.transform;
            cam.localPosition = Vector3.zero;
            cam.localRotation = Quaternion.identity;
        }

        public static void Start(PlayerShip owner)
        {
            if (s_rig != null) return;
            s_owner = owner;
            s_reparents = 0;
            PlayerShip.DeathPaused = false;
            s_rig = new GameObject("olcoop_spectate_cam");
            s_rig.transform.position = owner.c_transform.position;
            s_rig.transform.rotation = owner.c_transform.rotation;
            var cam = Cam();
            CoopLog.Write("SPECT", "start owner=" + owner.c_player.netId.Value + " cam=" + (cam != null ? cam.name : "null") +
                " camIsShipCam=" + (cam == owner.c_camera_transform) + " ships=" + CoopDeath.Ships().Count);
            Attach();
            MoveHud(owner, true);
            Next(+1);
        }

        // 0.6.5: the HUD is drawn on the viewer's UI mesh, which sits under the ship's camera controller (MenuManager.RecoverFromDeathMenu
        // puts it back there); the death sequence also destroys the HUD element. Carry the mesh with the spectate camera and make sure
        // the HUD exists, so the spectator sees the normal HUD (drawn with the followed ship's values, see HUD9).
        static Transform s_ui_parent;
        static Vector3 s_ui_pos, s_ui_scale = Vector3.one; static Quaternion s_ui_rot = Quaternion.identity; static bool s_ui_saved;
        static void MoveHud(PlayerShip owner, bool toRig)
        {
            try
            {
                var ui = owner != null && owner.c_viewer != null ? owner.c_viewer.c_ui_mesh_transform : null;
                if (ui == null) return;
                if (toRig)
                {
                    s_ui_parent = ui.parent;
                    s_ui_pos = ui.localPosition; s_ui_rot = ui.localRotation; s_ui_scale = ui.localScale; s_ui_saved = true;
                    CoopLog.Write("SPECT", "HUD surface was under '" + (ui.parent != null ? ui.parent.name : "null") + "' at " + s_ui_pos.ToString("F2") +
                        " rot " + s_ui_rot.eulerAngles.ToString("F0") + " scale " + s_ui_scale.ToString("F2") + (GameplayManager.VRActive ? " (VR)" : ""));
                    ui.parent = s_rig.transform; ui.localPosition = Vector3.zero; ui.localRotation = Quaternion.identity;
                    if (!UIManager.TypeExists(UIElementType.HUD)) UIManager.CreateUIElement(UIManager.SCREEN_CENTER, 7000, UIElementType.HUD);
                    CoopLog.Write("SPECT", "HUD moved to the spectate camera");
                }
                else
                {
                    // 0.10.16 (user, VR host: the final cutscene's story text was upside down / mirrored after the host had died and
                    // spectated 3 times in that level). Stop put the HUD/menu surface under the ship's camera controller at zero
                    // position/rotation instead of back where the game had it, so in VR it stayed misplaced for the rest of the session.
                    // Put it back exactly: same parent, position, rotation and scale.
                    var parent = s_ui_parent != null ? s_ui_parent : (owner.c_cam_controller != null ? owner.c_cam_controller : null);
                    ui.parent = parent;
                    if (s_ui_saved) { ui.localPosition = s_ui_pos; ui.localRotation = s_ui_rot; ui.localScale = s_ui_scale; }
                    else { ui.localPosition = Vector3.zero; ui.localRotation = Quaternion.identity; }
                    CoopLog.Write("SPECT", "HUD surface restored under '" + (ui.parent != null ? ui.parent.name : "null") + "' at " + ui.localPosition.ToString("F2") +
                        " rot " + ui.localRotation.eulerAngles.ToString("F0") + " scale " + ui.localScale.ToString("F2") + (s_ui_saved ? "" : " (no saved placement)"));
                    s_ui_saved = false;
                }
            }
            catch (Exception ex) { CoopLog.Error("MoveHud", ex); }
        }

        /// 0.7.5: where the ship's camera belongs. PlayerShip.StartDying records the camera's CURRENT parent as m_camera_parent; a
        /// second death while spectating records our rig (destroyed on stop). Never hand the camera back to the rig or to nothing.
        public static Transform SafeCameraHome(PlayerShip o)
        {
            if (o == null) return null;
            var p = o.m_camera_parent;
            bool bad = p == null || (s_rig != null && (p == s_rig.transform || p.IsChildOf(s_rig.transform))) || p.name == "olcoop_spectate_cam" || p.name == "VR_death_cam_parent" && !GameplayManager.VRActive;
            if (!bad) return p;
            var home = o.c_cam_controller != null ? o.c_cam_controller : o.c_transform;
            if (s_safe_logs++ < 5) CoopLog.Write("SPECT", "camera home was '" + (p != null ? p.name : "null") + "'; using '" + home.name + "'");
            return home;
        }
        static int s_safe_logs;

        public static void Stop(PlayerShip owner)
        {
            if (s_rig == null) return;
            { var oo = owner ?? s_owner; if (oo != null) { var h = SafeCameraHome(oo); if (h != oo.m_camera_parent) oo.m_camera_parent = h; } }
            var o = owner ?? s_owner;
            var cam = Cam();
            if (o != null && cam != null)
            {
                cam.parent = o.c_cam_controller != null ? o.c_cam_controller : o.m_camera_parent;
                cam.localPosition = Vector3.zero;
                cam.localRotation = Quaternion.identity;
                o.ResetCameraPosition();
            }
            CoopLog.Write("SPECT", "stop");
            if (o != null) MoveHud(o, false);
            if (s_target != null) { CoopDeath.HideShip(s_target, false); ShowCockpit(s_target, false); }
            RestoreLights();
            // Never destroy the game's camera with the rig: move anything still parented to it back to the ship first.
            var home = o != null ? (o.c_cam_controller != null ? o.c_cam_controller : o.m_camera_parent) : null;
            for (int i = s_rig.transform.childCount - 1; i >= 0; i--)
            {
                var ch = s_rig.transform.GetChild(i);
                CoopLog.Write("SPECT", "rescued '" + ch.name + "' from the spectate rig");
                ch.parent = home;
                ch.localPosition = Vector3.zero; ch.localRotation = Quaternion.identity;
            }
            UnityEngine.Object.Destroy(s_rig);
            s_rig = null; s_target = null; s_owner = null;
            SpectateView.Restore();
        }

        static void Next(int dir)
        {
            var ships = CoopDeath.Ships();
            var living = ships.FindAll(x => x != s_owner && !(bool)x.m_dying && !(bool)x.m_dead);
            if (living.Count == 0) { if (Time.time >= s_next_log) CoopLog.Write("SPECT", "no living teammate to follow (ships=" + ships.Count + ")"); return; }
            int i = Mathf.Max(-1, living.IndexOf(s_target));
            var t = living[((i + dir) % living.Count + living.Count) % living.Count];
            if (s_target != null && s_target != t) { CoopDeath.HideShip(s_target, false); ShowCockpit(s_target, false); }
            s_target = t;
            // first-person view from inside their ship: hull hidden; their cockpit shown only if OUR cockpit setting shows one (0.6.10:
            // the view must look like our own normal play)
            bool cockpit = s_target.IsCockpitVisible;
            CoopDeath.HideShip(s_target, true, cockpit);
            if (cockpit) ShowCockpit(s_target, true); else s_cockpit_was_active = true; // nothing to restore
            NormalView();
            BoostLights(s_target);
            try { SpectateView.Refresh(s_target, true); } catch (Exception ex) { CoopLog.Error("SpectateView", ex); }
            GameplayManager.AddHUDMessage("SPECTATING " + Hud.CoopHud.NameOf(s_target.c_player), -1, true);
            CoopLog.Write("SPECT", "following netId=" + s_target.c_player.netId.Value);
        }

        /// 0.6.10: the death camera (PlayerShip.StartDyingCamera, re-run by UpdateDyingCamera) turns on the cinematic bars and the dark UI
        /// backdrop, and the HUD alpha (UIElement.HUD_ALPHA, raised only by our own living ship's Update) stays faded. Spectating looks
        /// like normal play: no bars, normal UI background, full HUD.
        static int s_hud_fixes;
        /// 0.6.12: keep our viewer's UI surface (Viewer.c_ui_mesh_transform: the curved mesh showing the UI render texture) on the
        /// spectate camera every frame, like the camera itself (Attach); log what moved it.
        public static void KeepHud()
        {
            if (s_rig == null) return;
            var v = GameManager.m_viewer;
            var ui = v != null ? v.c_ui_mesh_transform : null;
            if (ui == null) return;
            if (ui.parent != s_rig.transform || ui.localPosition != Vector3.zero)
            {
                if (s_hud_fixes++ < 10) CoopLog.Write("SPECT", "UI surface was on '" + (ui.parent != null ? ui.parent.name : "null") + "' " + ui.localPosition.ToString("F2") + "; put back on the spectate camera");
                ui.parent = s_rig.transform; ui.localPosition = Vector3.zero; ui.localRotation = Quaternion.identity;
            }
            var mr = ui.GetComponent<MeshRenderer>();
            if (mr != null && !mr.enabled) { mr.enabled = true; if (s_hud_fixes++ < 10) CoopLog.Write("SPECT", "UI surface renderer was off; switched on"); }
            if (!ui.gameObject.activeSelf) { ui.gameObject.SetActive(true); if (s_hud_fixes++ < 10) CoopLog.Write("SPECT", "UI surface was switched off; switched on"); }
        }

        public static void NormalView()
        {
            KeepHud();
            UIManager.ShowCinematicBars(false);
            UIManager.ui_bg_dark = false;
            UIElement.HUD_ALPHA = 1f;
        }

        static bool s_was_playing;
        public static void Tick(PlayerShip owner)
        {
            if (s_rig == null) return;
            if (s_last_frame == Time.frameCount) return; // called from DeadUpdate and from the per-frame hook
            s_last_frame = Time.frameCount;
            PlayerShip.DeathPaused = false;
            Attach(); // stock code (dying camera, Esc-while-dead pause) can steal the camera
            if (Time.time >= s_next_log)
            {
                s_next_log = Time.time + 5f;
                var cam = Cam();
                CoopLog.Write("SPECT", "tick target=" + (s_target != null ? s_target.c_player.netId.Value.ToString() : "none") +
                    " cam=" + (cam != null ? cam.position.ToString("F1") + " parent=" + (cam.parent != null ? cam.parent.name : "null") : "null") +
                    " camEnabled=" + (Camera.main != null && Camera.main.enabled));
            }
            if (s_target == null || (bool)s_target.m_dying || (bool)s_target.m_dead) { if (s_target != null) { CoopDeath.HideShip(s_target, false); ShowCockpit(s_target, false); } s_target = null; Next(+1); }
            bool playing = GameplayManager.m_gameplay_state == GameplayState.PLAYING;
            // 0.6.14: Esc while spectating opens the pause menu. Stock GameManager.DoPauseGameplay refuses while our ship is m_dying.
            bool wasPlaying = s_was_playing; s_was_playing = playing;
            if (playing && wasPlaying && Controls.JustPressed(CCInput.PAUSE)) // wasPlaying: the Esc that closed the menu must not reopen it
            {
                CoopLog.Write("SPECT", "Esc while spectating: opening the pause menu");
                GameplayManager.SwitchToMenu(MenuState.PAUSE_MENU);
                return;
            }
            if (playing && Controls.JustPressed(CCInput.FIRE_WEAPON)) Next(+1);
            if (s_target == null) return;
            KeepLights(s_target);
            if (playing) NormalView(); else KeepHud();
            try { SpectateView.Refresh(s_target, false); } catch (Exception ex) { CoopLog.Error("SpectateView", ex); }
            if (Time.time >= s_next_light_log) { s_next_light_log = Time.time + 15f; LogLights("tick", s_target); }
            var eye = Eye(s_target);
            s_rig.transform.position = eye.position;
            s_rig.transform.rotation = Quaternion.Slerp(s_rig.transform.rotation, eye.rotation, 0.35f);
        }
    }

    /// <summary>
    /// 0.6.9 spectator lighting. The level's chunks, lights, reflection probes and ambient sounds are switched on and off around
    /// GameManager.m_player_ship (ChunkManager.ActivateChunks / DisableLights / UpdateLights / DisableReflectionProbes /
    /// AmbientSoundsEnable: segment visibility from its SegmentIndex, lights within 60 u of its position). While spectating that is
    /// our own wreck, often far away, so the followed player's area was dark or half lit ("random" depending on where we died).
    /// While following a ship these run as if it were ours (SP1), and they are re-run when it changes segment (Refresh).
    /// Other players' copies keep SegmentIndex 0 on joiners, so the followed ship's segment is computed from its position.
    /// </summary>
    public static class SpectateView
    {
        static int s_seg = -1, s_applied = -2;
        static int s_logged;

        public static int TargetSegment(PlayerShip t)
        {
            int seg = RobotManager.FindSegmentContainingWorldPosition(t.c_transform.position, s_seg, false);
            if (seg < 0) seg = RobotManager.FindSegmentContainingWorldPosition(t.c_transform.position, -1, false);
            if (seg >= 0) s_seg = seg;
            return s_seg;
        }

        /// Spectate tick: the followed ship entered another segment (or we just started/switched): re-run the visibility updates.
        public static void Refresh(PlayerShip t, bool force)
        {
            if (t == null) return;
            int seg = TargetSegment(t);
            if (seg < 0 || (!force && seg == s_applied)) return;
            s_applied = seg;
            ChunkManager.ActivateChunks();
            ChunkManager.DisableReflectionProbes();
            ChunkManager.DisableLights();
            if (s_logged++ < 10) CoopLog.Write("SPECT", "level lights/chunks now follow netId=" + t.c_player.netId.Value + " (seg " + seg + ")");
        }

        /// Spectating ended: put the level view back on our own ship.
        public static void Restore()
        {
            s_seg = -1; s_applied = -2;
            try
            {
                var me = GameManager.m_player_ship;
                if (me == null || me.SegmentIndex < 0) return;
                ChunkManager.ActivateChunks(); ChunkManager.DisableReflectionProbes(); ChunkManager.DisableLights();
            }
            catch (Exception ex) { CoopLog.Error("SpectateView.Restore", ex); }
        }

        public struct Saved { public PlayerShip ship; public PlayerShip target; public int seg; public bool valid; }

        public static Saved SwapIn()
        {
            var r = default(Saved);
            var t = Spectate.Target;
            if (t == null || t.c_player == null || !CoopConfig.Active) return r;
            int seg = TargetSegment(t);
            if (seg < 0) return r;
            r.ship = GameManager.m_player_ship; r.target = t; r.seg = t.SegmentIndex; r.valid = true;
            t.SegmentIndex = seg;
            t.c_transform_position = t.c_transform.position;
            GameManager.m_player_ship = t;
            return r;
        }

        public static void SwapOut(Saved st)
        {
            if (!st.valid) return;
            GameManager.m_player_ship = st.ship;
            if (st.target != null && st.target != st.ship) st.target.SegmentIndex = st.seg;
        }
    }

    [HarmonyPatch]
    static class SP1_SpectatedLevelView
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var n in new[] { "ActivateChunks", "DisableReflectionProbes", "DisableLights", "UpdateLights", "AmbientSoundsEnable" })
            {
                var m = AccessTools.Method(typeof(ChunkManager), n);
                if (m != null) yield return m;
            }
        }
        static void Prefix(out SpectateView.Saved __state) { __state = default(SpectateView.Saved); try { __state = SpectateView.SwapIn(); } catch (Exception ex) { CoopLog.Error("SP1", ex); } }
        static Exception Finalizer(SpectateView.Saved __state, Exception __exception)
        {
            SpectateView.SwapOut(__state);
            if (__exception != null) CoopLog.Error("SP1 body", __exception);
            return null;
        }
    }

    // ================================================================= patches

    [HarmonyPatch(typeof(Client), "RegisterHandlers")]
    static class D0_ClientHandlers
    {
        static void Postfix()
        {
            CoopConfig.EnsureInit();
            if (!CoopConfig.IsJoiner || Client.GetClient() == null) return;
            var c = Client.GetClient();
            c.RegisterHandler(DNet.Config, msg =>
            {
                var m = msg.ReadMessage<ConfigMsg>();
                CoopSettings.Mode = (DeathMode)m.mode; CoopSettings.RespawnDelay = m.delay; CoopSettings.FriendlyFire = m.ff; CoopSettings.FromHost = true;
                CoopLog.Write("SETTINGS", "host settings: " + CoopSettings.Describe() + " friendlyFire=" + m.ff);
                FriendlyFireRules.Apply();
            });
            c.RegisterHandler(DNet.RespawnTimer, msg => { var m = msg.ReadMessage<TimerMsg>(); CoopDeath.OnTimer(m.netId, m.seconds); });
            c.RegisterHandler(DNet.Died, msg =>
            {
                var v = msg.ReadMessage<StringMessage>().value ?? "";
                int bar = v.IndexOf('|'); uint id; string name = bar >= 0 ? v.Substring(bar + 1) : v;
                if (bar > 0 && uint.TryParse(v.Substring(0, bar), out id) && GameManager.m_local_player != null && GameManager.m_local_player.netId.Value == id) return;
                CoopDeath.ShowDeath(name);
            });
            c.RegisterHandler(DNet.TeamReset, msg =>
            {
                var m = msg.ReadMessage<StringMessage>();
                CoopLog.Write("DEATH", "host: " + m.value);
                GameplayManager.AddHUDMessage("CO-OP: " + m.value + (GameplayManager.IsChallengeMode ? " - RUN OVER" : " - RESTARTING LEVEL"), -1, true);
            });
        }
    }

    /// D1: co-op replacement for the single-player DeadUpdate (which ended the level on EVERY peer for ANY ship).
    [HarmonyPatch(typeof(PlayerShip), "DeadUpdate")]
    static class D1_DeadUpdate
    {
        static bool Prefix(PlayerShip __instance)
        {
            if (!CoopDeath.Active) return true;
            try { CoopDeath.DeadUpdate(__instance); } catch (Exception ex) { CoopLog.Error("D1", ex); }
            return false;
        }
    }

    /// D2: safety net - nothing in co-op may open the single-player death menu.
    [HarmonyPatch(typeof(GameplayManager), "PlayerHasDied")]
    static class D2_NoSpDeathMenu
    {
        static bool Prefix()
        {
            // Also while our in-level flag is set: stock code can flip game type / IsMultiplayerActive mid-level (host restart).
            if (OlCoop.Challenge.CoopChallenge.AllowResults) return true; // 0.7.0: our own end of a co-op challenge run
            if (!CoopDeath.Active && !(CoopConfig.Active && Session.CoopSession.InLevel)) return true;
            CoopLog.Write("DEATH", "blocked single-player death menu (co-op)");
            return false;
        }
    }

    /// D3: keep the ship's mesh intact (it is reused on respawn); just hide it.
    [HarmonyPatch(typeof(PlayerShip), "ExplodeCockpit")]
    static class D3_NoCockpitBreakup
    {
        static bool Prefix(PlayerShip __instance)
        {
            if (!CoopDeath.Active) return true;
            CoopDeath.HideShip(__instance, true);
            return false;
        }
    }

    /// D4: hide the MP dead-player input block (loadout toggle, MP death pause, scoreboard) for the local dead ship.
    [HarmonyPatch(typeof(PlayerShip), "Update")]
    static class D4_DeadInputSpRules
    {
        static void Prefix(PlayerShip __instance, out bool __state)
        {
            __state = false;
            if (__instance.isLocalPlayer && ((bool)__instance.m_dying || (bool)__instance.m_dead) && CoopDeath.Active)
                __state = Session.SpRulesScope.Enter();
        }
        static Exception Finalizer(bool __state, Exception __exception) { Session.SpRulesScope.Exit(__state); return __exception; }
    }

    /// D6: no MP-style self respawn.
    [HarmonyPatch(typeof(PlayerShip), "CmdReadyToRespawn")]
    static class D6_NoSelfRespawn
    {
        static bool Prefix() { return !CoopDeath.Active; }
    }

    /// D7: corpses take no damage (stops repeated death RPCs/stats).
    [HarmonyPatch(typeof(PlayerShip), "ApplyDamage")]
    static class D7_NoDamageWhenDead
    {
        static bool Prefix(PlayerShip __instance) { return !(CoopDeath.Active && (bool)__instance.m_dead); }
    }

    /// D8: keep the campaign loadout on respawn (MP loadout would lock all weapons; host uses lobby id 0).
    [HarmonyPatch(typeof(NetworkSpawnPlayer), "SetMultiplayerLoadout")]
    static class D8_NoMpLoadout
    {
        static bool Prefix() { return !(CoopConfig.Active && !GameplayManager.IsMultiplayer); }
    }

    /// D9: respawn restore keeps ammo, shows the ship again, ends spectating.
    [HarmonyPatch(typeof(Player), "RestorePlayerShipDataAfterRespawn")]
    static class D9_RestoreKeepAmmo
    {
        static void Prefix(Player __instance, out int __state) { __state = __instance.m_ammo; }
        static void Postfix(Player __instance, int __state)
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer) return;
            __instance.m_ammo = __state;
            var s = __instance.c_player_ship;
            if (s == null) return;
            CoopDeath.HideShip(s, false);
            CoopDeath.FixAfterRespawn(s);
            if (s.isLocalPlayer)
            {
                Spectate.Stop(s);
                if (!UIManager.TypeExists(UIElementType.HUD)) UIManager.CreateUIElement(UIManager.SCREEN_CENTER, 1500, UIElementType.HUD);
                GameplayManager.AddHUDMessage("RESPAWNED", -1, true);
            }
            CoopLog.Write("DEATH", "restore after respawn netId=" + __instance.netId.Value + " local=" + s.isLocalPlayer);
        }
    }

    /// Per-level reset of death state.
    [HarmonyPatch(typeof(LevelData), "Awake")]
    static class D14_LevelReset
    {
        static void Prefix() { if (CoopConfig.Active) CoopDeath.ResetForLevel(); }
    }

    /// Host decisions + local HUD countdown, every frame.
    [HarmonyPatch(typeof(GameplayManager), "Update")]
    static class D11_Tick
    {
        static void Postfix()
        {
            try { CoopDeath.JoinerLeaveTick(); } catch (Exception ex) { CoopLog.Error("D11 leave", ex); }
            if (!CoopDeath.Active) return;
            try { CoopDeath.HostTick(); CoopDeath.LocalTick(); var ls = GameManager.m_player_ship; if (ls != null && (bool)ls.m_dead) Spectate.Tick(ls); } catch (Exception ex) { CoopLog.Error("D11", ex); }
        }
    }

    /// Settings are loaded at startup; the host announces them when the level starts.
    [HarmonyPatch(typeof(NetworkMatch), "StartPreGame")]
    static class D12_AnnounceMode
    {
        [HarmonyPriority(Priority.Low)]
        static void Postfix()
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer) return;
            GameplayManager.AddHUDMessage("CO-OP DEATH MODE: " + CoopSettings.Describe().ToUpperInvariant(), -1, true);
            GameplayManager.AddHUDMessage("FRIENDLY FIRE " + (CoopSettings.FriendlyFire ? "ON" : "OFF"), -1, true);
            FriendlyFireRules.Apply();
        }
    }

    /// Remember headlight state when a ship starts dying (death turns them off; respawn turns them back on).
    [HarmonyPatch(typeof(PlayerShip), "StartDying")]
    static class D16_NoteDying
    {
        static void Prefix(PlayerShip __instance) { if (CoopDeath.Active) CoopDeath.NoteDying(__instance); }
    }

    // ================================================================= friendly fire
    /// FRIENDLY FIRE OFF: players never damage each other (shots, splash, ramming). ON: they do; direct hits are enabled by
    /// letting player-shot layers collide with other players' ship colliders, while a shot always ignores its own ship.
    public static class FriendlyFireRules
    {
        static int s_proj_layer = -1, s_ship_layer = -1;
        static bool s_orig_ignore, s_changed;

        public static bool IsTeammateDamage(PlayerShip victim, GameObject owner)
        {
            if (owner == null || victim == null) return false;
            var p = owner.GetComponent<Player>() ?? owner.GetComponentInParent<Player>();
            if (p == null) { var ps = owner.GetComponent<PlayerShip>() ?? owner.GetComponentInParent<PlayerShip>(); if (ps != null) p = ps.c_player; }
            return p != null && p != victim.c_player;
        }

        public static void LearnLayers(Projectile proj)
        {
            if (proj == null || proj.c_collider == null || proj.m_owner_player == null) return;
            if (s_proj_layer < 0) s_proj_layer = proj.c_collider.gameObject.layer;
            if (s_ship_layer < 0 && proj.m_owner_player.c_player_ship != null && proj.m_owner_player.c_player_ship.c_mesh_collider != null)
                s_ship_layer = proj.m_owner_player.c_player_ship.c_mesh_collider.gameObject.layer;
            Apply();
        }

        public static void Apply()
        {
            if (s_proj_layer < 0 || s_ship_layer < 0) return;
            bool want = CoopConfig.Active && !GameplayManager.IsMultiplayer && CoopSettings.FriendlyFire;
            if (want && !s_changed)
            {
                s_orig_ignore = Physics.GetIgnoreLayerCollision(s_proj_layer, s_ship_layer);
                Physics.IgnoreLayerCollision(s_proj_layer, s_ship_layer, false);
                s_changed = true;
                CoopLog.Write("FF", "friendly fire ON: layer " + s_proj_layer + " (player shots) now collides with " + s_ship_layer + " (ships), was ignore=" + s_orig_ignore);
            }
            else if (!want && s_changed)
            {
                Physics.IgnoreLayerCollision(s_proj_layer, s_ship_layer, s_orig_ignore);
                s_changed = false;
                CoopLog.Write("FF", "friendly fire OFF: layer collision restored");
            }
        }

        /// A shot never hits its own ship. Projectiles are pooled and reused, so first clear any ignore pairs left over from a
        /// previous owner (otherwise a recycled shot could never hit that player - the "inconsistent" friendly fire).
        public static void IgnoreOwner(Projectile proj)
        {
            if (proj == null || proj.c_collider == null) return;
            foreach (var p in Overload.NetworkManager.m_Players)
            {
                if (p == null || p.c_player_ship == null) continue;
                bool own = proj.m_owner_player != null && p == proj.m_owner_player;
                var ship = p.c_player_ship;
                if (ship.c_mesh_collider != null) Physics.IgnoreCollision(proj.c_collider, ship.c_mesh_collider, own);
                if (ship.c_level_collider != null) Physics.IgnoreCollision(proj.c_collider, ship.c_level_collider, own);
            }
        }
    }

    [HarmonyPatch(typeof(PlayerShip), "ApplyDamage")]
    static class FF1_NoTeammateDamage
    {
        /// FRIENDLY FIRE ON: teammates take half damage from each other (user request after the 19:34-20:53 run).
        public const float TeammateDamageScale = 0.5f;

        static bool Prefix(PlayerShip __instance, ref DamageInfo di)
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer) return true;
            if (!FriendlyFireRules.IsTeammateDamage(__instance, di.owner)) return true;
            if (!CoopSettings.FriendlyFire) return false;
            di.damage *= TeammateDamageScale;
            return true;
        }
    }

    [HarmonyPatch(typeof(Projectile), "Fire")]
    static class FF2_ProjectileFire
    {
        [HarmonyPriority(Priority.Low)]
        static void Postfix(Projectile __instance)
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer) return;
            try { FriendlyFireRules.LearnLayers(__instance); FriendlyFireRules.IgnoreOwner(__instance); }
            catch (Exception ex) { CoopLog.Error("FF2", ex); }
        }
    }
}

namespace OlCoop.Death
{
    /// 0.10.9 (user: a restart must give the host AND joiners the loadout they had when the level started). The host gets it from
    /// stock StartLevel (m_restarting_level -> Player.Deserialize(m_level_start_player_data)); the joiner from CoopLoadout.RestartingLevel.
    /// Log the host's loadout after the restart so a test run shows it; re-apply the snapshot if StartLevel didn't (flag still set).
    [HarmonyLib.HarmonyPatch(typeof(Overload.GameplayManager), "StartLevel")]
    static class D20_HostRestartLoadout
    {
        static void Postfix()
        {
            if (!CoopDeath.RestartPending) return;
            CoopDeath.RestartPending = false;
            try
            {
                var lp = Overload.GameManager.m_local_player;
                if (lp == null || !OlCoop.Robots.CoopRobots.IsHost) return;
                if (Overload.GameplayManager.m_restarting_level && Overload.GameplayManager.m_level_start_player_data != null)
                {
                    lp.Deserialize(Overload.GameplayManager.m_level_start_player_data);
                    Overload.GameplayManager.m_restarting_level = false;
                    CoopLog.Write("COMBAT", "host: restart - stock code didn't restore our start loadout; restored it");
                }
                CoopLog.Write("COMBAT", "host: restart - our loadout: " + OlCoop.Combat.CoopLoadout.CaptureOf(lp).Describe());
            }
            catch (System.Exception ex) { CoopLog.Error("D20", ex); }
        }
    }
}
