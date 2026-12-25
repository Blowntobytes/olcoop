using System;
using System.Reflection;
using HarmonyLib;
using Overload;
using UnityEngine;

namespace OlCoop.Session
{
    /// <summary>
    /// Fixes for side effects of switching IsMultiplayerActive on inside a campaign game
    /// (found in the first two-instance test, 2026-10-03: host froze from per-frame exceptions).
    /// </summary>
    public static class CoopNetcodeSideEffects
    {
        /// Called whenever co-op netcode turns on. The MP quick-chat buffer is only initialised by the MP lobby;
        /// in a campaign game its colour slots default to non-NONE with null sender strings and the HUD throws every frame.
        static bool? s_saved_client_physics;

        public static void OnNetcodeOn()
        {
            NetworkMessageManager.ClearQCMessages();
            CoopLog.Write("NET", "cleared MP quick-chat buffer");
            // olmod's "client-side physics" input protocol only works against dedicated olmod servers ("cphysics" tweak);
            // a campaign host decodes the legacy input packet. Use legacy input on both peers while co-op is on.
            if (s_saved_client_physics == null) s_saved_client_physics = GameMod.MPServerOptimization.enabled;
            GameMod.MPServerOptimization.enabled = false;
            CoopLog.Write("NET", "olmod client-side physics OFF for co-op (was " + s_saved_client_physics + ")");
        }

        public static void OnNetcodeOff()
        {
            if (s_saved_client_physics == null) return;
            GameMod.MPServerOptimization.enabled = s_saved_client_physics.Value;
            s_saved_client_physics = null;
            CoopLog.Write("NET", "olmod client-side physics restored");
        }
    }

    /// olmod's client-physics sender (MPServerOptimization_FixedUpdateProcessControlsInternal.Postfix) assumes a ship that is
    /// both local and on a server never exists (olmod servers are dedicated). Our co-op host is exactly that, and its
    /// per-tick NRE aborted PlayerShip.FixedUpdateAll, so the joiner's ship was never simulated on the host.
    /// On the host the local ship needs no "send input to server" step, so skip it there.
    [HarmonyPatch]
    static class F1_OlmodPhysicsSendOnHost
    {
        public const string OlmodTarget = "GameMod.MPServerOptimization+MPServerOptimization_FixedUpdateProcessControlsInternal:Postfix";
        static Type s_type;

        static bool Prepare()
        {
            s_type = AccessTools.TypeByName("GameMod.MPServerOptimization+MPServerOptimization_FixedUpdateProcessControlsInternal");
            if (s_type == null) CoopLog.Write("INIT", "olmod MPServerOptimization physics postfix not found; F1 not needed");
            return s_type != null;
        }

        static MethodBase TargetMethod() { return AccessTools.Method(s_type, "Postfix"); }

        static bool Prefix()
        {
            if (!CoopConfig.Active || !Server.IsActive()) return true;
            var force = AccessTools.Field(s_type, "force");
            var torque = AccessTools.Field(s_type, "torque");
            if (force != null) force.SetValue(null, Vector3.zero);
            if (torque != null) torque.SetValue(null, Vector3.zero);
            return false;
        }
    }

    [HarmonyPatch(typeof(NetworkMatch), "StartPreGame")]
    static class F2_ClearQcOnNetcodeOn
    {
        [HarmonyPriority(Priority.Last)]
        static void Postfix()
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer || !GameplayManager.IsMultiplayerActive) return;
            try { CoopNetcodeSideEffects.OnNetcodeOn(); } catch (Exception ex) { CoopLog.Error("F2", ex); }
        }
    }

    /// MP detaches each ship's mesh collider in PlayerShip.Start (only when IsMultiplayer) and keeps it in sync every tick
    /// (PlayerShip.cs:3983 / olmod interpolation). In a campaign game that never happens, c_mesh_collider_trans stays null,
    /// and olmod's remote-ship interpolation throws every frame (run 3: joiner stuck loading).
    [HarmonyPatch(typeof(PlayerShip), "Start")]
    static class F3_DetachMeshColliderLikeMP
    {
        static void Postfix(PlayerShip __instance)
        {
            CoopConfig.EnsureInit();
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer) return;
            // Host keeps the single-player layout: robot line-of-sight (Robot.VisibilityRaycast) only counts a hit on the
            // ship's own GameObject, and a detached collider made every robot blind (Phase 2a run 2). Joiners need the MP
            // layout for olmod's remote-ship smoothing and run no robot AI.
            if (Server.IsActive()) return;
            if (__instance.c_mesh_collider == null || __instance.c_mesh_collider_trans != null) return;
            __instance.c_mesh_collider_trans = __instance.c_mesh_collider.transform;
            __instance.c_mesh_collider_trans.parent = null;
            CoopLog.Write("NET", "ship " + (__instance.c_player != null ? __instance.c_player.netId.ToString() : "?") + ": mesh collider detached (MP layout)");
        }
    }

    [HarmonyPatch(typeof(PlayerShip), "OnDestroy")]
    static class F4_CleanupDetachedCollider
    {
        static void Postfix(PlayerShip __instance)
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer) return;
            var t = __instance.c_mesh_collider_trans;
            if (t != null && t.parent == null) UnityEngine.Object.Destroy(t.gameObject);
        }
    }

    /// Safety net: in co-op, an exception in olmod's remote-ship smoothing must not abort GameManager.Update
    /// (which also runs the level/menu state machine). Swallow and log (rate-limited).
    [HarmonyPatch]
    static class F5_GuardOlmodShipReckoning
    {
        public const string OlmodTarget = "GameMod.MPClientShipReckoning:updatePlayerPositions";
        static int s_count;

        static bool Prepare() { return AccessTools.TypeByName("GameMod.MPClientShipReckoning") != null; }
        static MethodBase TargetMethod() { return AccessTools.Method(AccessTools.TypeByName("GameMod.MPClientShipReckoning"), "updatePlayerPositions"); }

        static Exception Finalizer(Exception __exception)
        {
            if (__exception == null || !CoopConfig.Active || GameplayManager.IsMultiplayer) return __exception;
            s_count++;
            if (s_count <= 5 || s_count % 1000 == 0) CoopLog.Write("ERROR", "olmod ship smoothing threw (#" + s_count + ", suppressed): " + __exception);
            return null;
        }
    }

    [HarmonyPatch(typeof(GameplayManager), "DoneLevel")]
    static class F6_RestoreOnLevelDone
    {
        static void Postfix()
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer) return;
            try { CoopNetcodeSideEffects.OnNetcodeOff(); } catch (Exception ex) { CoopLog.Error("F6", ex); }
        }
    }

    /// Projectiles are created/collide under single-player rules in co-op. With IsMultiplayerActive the game makes every
    /// projectile team ENEMY and puts player shots on the MP projectile layer (Projectile.Fire, Projectile.cs:1360/1859),
    /// so player shots could not damage robots; ProcessCollision also skips waking robots (567). Damage tuning is SP too.
    public static class SpRulesScope
    {
        public static bool Enter()
        {
            if (!GameplayManager.IsMultiplayerActive || !CoopConfig.Active || GameplayManager.IsMultiplayer) return false;
            GameplayManager.IsMultiplayerActive = false;
            return true;
        }
        public static void Exit(bool entered) { if (entered) GameplayManager.IsMultiplayerActive = true; }
    }

    [HarmonyPatch(typeof(Projectile), "Fire")]
    static class F7_ProjectileFireSpRules
    {
        static void Prefix(out bool __state) { __state = SpRulesScope.Enter(); }
        static Exception Finalizer(bool __state, Exception __exception) { SpRulesScope.Exit(__state); return __exception; }
    }

    [HarmonyPatch(typeof(Projectile), "ProcessCollision")]
    static class F8_ProjectileCollisionSpRules
    {
        static void Prefix(out bool __state) { __state = SpRulesScope.Enter(); }
        static Exception Finalizer(bool __state, Exception __exception) { SpRulesScope.Exit(__state); return __exception; }
    }

    /// olmod's projectile extrapolation (MPClientExtrapolation.LerpProjectile, called from FireProjectile) dereferences
    /// c_proj.m_owner_player, which is null for robot shots, and uses legacy Network.isServer (always false under UNET).
    /// Its throw aborted Robot.MaybeFire before the fire timer reset, so the robot fired every frame (Phase 2a run 3).
    [HarmonyPatch]
    static class F9_OlmodLerpProjectileGuard
    {
        public const string OlmodTarget = "GameMod.MPClientExtrapolation:LerpProjectile";
        static bool Prepare() { return AccessTools.TypeByName("GameMod.MPClientExtrapolation") != null; }
        static MethodBase TargetMethod() { return AccessTools.Method(AccessTools.TypeByName("GameMod.MPClientExtrapolation"), "LerpProjectile"); }
        static bool Prefix(Projectile c_proj)
        {
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer) return true;
            return c_proj != null && c_proj.m_owner_player != null && !Server.IsActive();
        }
    }

    /// The MP kill feed is drawn whenever IsMultiplayerActive and throws IndexOutOfRange on robot kills. Co-op has no kill feed.
    [HarmonyPatch(typeof(UIElement), "DrawRecentKillsMP")]
    static class F10_NoMpKillFeed
    {
        static bool Prefix() { return !(CoopConfig.Active && !GameplayManager.IsMultiplayer); }
    }

    /// N20 (0.7.13): no weapon-wheel slow motion in co-op. GameplayManager.Update sets SLOW_MO_AMOUNT 0.16667 while WheelSelectActive
    /// outside multiplayer scenes (co-op levels are campaign scenes) and GameManager.Update copies it to Time.timeScale - for that one
    /// player only, so its ship (and the host's copy, driven by its inputs) ran at a sixth of the speed. WheelSelectActive is only
    /// cleared at game start or by the ship's own wheel code, so a wheel interrupted by death could keep it on into later levels.
    /// (13:39 run: joiner moved ~9 u in 15 s after a team-wipe restart, boost no help; timeScale wasn't logged, now it is.)
    [HarmonyPatch(typeof(GameplayManager), "Update")]
    static class N20_NoWheelSlowMoInCoop
    {
        // 0.10.31 (user: the weapon wheel slow motion should not be in place during co-op sessions). GameplayManager.Update reads
        // WheelSelectActive once (IL_0026), only to pick the wheel's 0.16667 slow motion - and that branch also skips the time bomb's
        // SLOW_MO_TIMER countdown. Hide the flag from that one read: the wheel never slows the game in co-op, and a time bomb's slow
        // motion counts down and eases back the stock way even with the wheel open. (0.10.30 snapped any non-wheel slow motion to 1
        // after the timer ran out; 0.7.13-0.10.29 also cut a time bomb's ease-back short.) The flag is restored right after.
        static int s_logged;
        static void Prefix(out bool __state)
        {
            __state = false;
            if (!CoopConfig.Active || GameplayManager.IsMultiplayer || !GameplayManager.WheelSelectActive) return;
            __state = true; GameplayManager.WheelSelectActive = false;
            if (s_logged++ < 5) CoopLog.Write("NET", "co-op: weapon wheel open - its slow motion is off in co-op (slow-mo " + GameplayManager.SLOW_MO_AMOUNT.ToString("F2") + "/" + GameplayManager.SLOW_MO_TIMER.ToString("F1") + " s left as the game runs it)");
        }
        static void Postfix(bool __state) { if (__state) GameplayManager.WheelSelectActive = true; }
    }

    [HarmonyPatch(typeof(GameplayManager), "LoadLevel")]
    static class N21_ResetWheel
    {
        static void Prefix() { if (CoopConfig.Active) GameplayManager.WheelSelectActive = false; }
    }
}

namespace OlCoop.Net
{
    /// N22 (0.10.4, user: a joiner sees a time bomb explode only after the slow motion): olmod's CreeperSyncExplode prefix on
    /// Projectile.Explode holds a CLIENT's creeper/time-bomb explosion until the host's olmod msg 131 arrives (or the projectile is 4 s
    /// past its lifetime). Co-op runs with IsMultiplayerActive, so it applies, but msg 131 never reaches co-op joiners (sent only to
    /// clients with olmod net version 1) - the joiner's explosion waited out its lifetime, which the time bomb's slow motion stretches.
    /// In co-op, let every machine explode its own copy right away (damage: each player's own shots are judged where they're seen).
    [HarmonyLib.HarmonyPatch]
    static class N22_NoOlmodExplodeHold
    {
        public const string OlmodTarget = "GameMod.CreeperSyncExplode:Prefix";
        static bool Prepare() { return HarmonyLib.AccessTools.TypeByName("GameMod.CreeperSyncExplode") != null; }
        static System.Reflection.MethodBase TargetMethod() { return HarmonyLib.AccessTools.Method(HarmonyLib.AccessTools.TypeByName("GameMod.CreeperSyncExplode"), "Prefix"); }
        static bool Prefix(ref bool __result)
        {
            if (!CoopConfig.Active || Overload.GameplayManager.IsMultiplayer) return true;
            __result = true; // olmod's prefix says "run the stock Explode"
            return false;
        }
    }

    /// N24 (0.10.32, 12-25 11:00 run: "[ERROR] steam server receive: KeyNotFoundException" on the host every time a joiner's
    /// loadout arrived - 11:03:17 and 11:09:12): olmod's MPTweaksOnLoadoutDataMessage.Postfix (on Server.OnLoadoutDataMessage) is
    /// online-lobby validation - "requires OLMod", disabled modifiers, classic spawns - and can disconnect the sender. In co-op its
    /// ClientModifiersValid reads NetworkMatch.m_player_loadout_data[conn] (get_Item, no check) for a conn that has no entry, and the
    /// exception escaped into UNET's HandleReader, which stops reading the rest of that packet. None of its checks apply to co-op.
    [HarmonyLib.HarmonyPatch]
    static class N24_NoOlmodLobbyLoadoutCheck
    {
        public const string OlmodTarget = "GameMod.MPTweaksOnLoadoutDataMessage:Postfix";
        static int s_logged;
        static bool Prepare() { return HarmonyLib.AccessTools.TypeByName("GameMod.MPTweaksOnLoadoutDataMessage") != null; }
        static System.Reflection.MethodBase TargetMethod() { return HarmonyLib.AccessTools.Method(HarmonyLib.AccessTools.TypeByName("GameMod.MPTweaksOnLoadoutDataMessage"), "Postfix"); }
        static bool Prefix()
        {
            if (!CoopConfig.Active || Overload.GameplayManager.IsMultiplayer) return true;
            if (s_logged++ < 3) CoopLog.Write("NET", "co-op: skipped olmod's online-lobby loadout check (not used in co-op)");
            return false;
        }
    }

    /// N23 (0.10.4, user: another player's Thunderbolt sounds like your own): Projectile.Fire plays the Thunderbolt fire sound 2D when
    /// `flag` is set, and flag = "owner is the local player" only while IsMultiplayerActive - which F7 turns off around Fire, so every
    /// player's Thunderbolt played at our ears. Play other players' Thunderbolt at the muzzle (PlayCuePos), our own stays 2D.
    [HarmonyLib.HarmonyPatch(typeof(global::Projectile), "Fire")]
    static class N23a_RemoteFire
    {
        [System.ThreadStatic] public static bool Remote;
        static void Prefix(UnityEngine.GameObject owner)
        {
            Remote = false;
            if (!CoopConfig.Active || owner == null) return;
            var p = owner.GetComponent<Overload.Player>();
            Remote = p != null && !p.isLocalPlayer;
        }
        static System.Exception Finalizer(System.Exception __exception) { Remote = false; return __exception; }

        // 0.10.6: 0.10.4/0.10.5 patched SFXCueManager.PlayThunderboltFire directly - Harmony then ran SFXCueManager's static constructor
        // (Resources.Load of the sound presets) at mod load, before Unity was ready: native crash on startup (unity.log 21:50:50). Instead,
        // Fire's call to it is rerouted through ThunderFire (the class is only touched when a Thunderbolt actually fires).
        static readonly System.Reflection.MethodInfo m_orig = HarmonyLib.AccessTools.Method(typeof(Overload.SFXCueManager), "PlayThunderboltFire");
        static readonly System.Reflection.MethodInfo m_ours = HarmonyLib.AccessTools.Method(typeof(N23a_RemoteFire), "ThunderFire");
        public static void ThunderFire(bool in_2d, float str, UnityEngine.Vector3 pos) { Overload.SFXCueManager.PlayThunderboltFire(in_2d && !Remote, str, pos); }
        static System.Collections.Generic.IEnumerable<HarmonyLib.CodeInstruction> Transpiler(System.Collections.Generic.IEnumerable<HarmonyLib.CodeInstruction> code)
        {
            int n = 0;
            foreach (var ins in code)
            {
                if ((ins.opcode == System.Reflection.Emit.OpCodes.Call) && Equals(ins.operand, m_orig)) { ins.operand = m_ours; n++; }
                yield return ins;
            }
            CoopLog.Write("INIT", "remote Thunderbolt fire sound: " + n + " call(s) rerouted");
        }
    }
}

namespace OlCoop.Net
{
    /// N24 (0.10.5, user: homing missiles must never follow a cloaked player): Projectile.HasAuthorityToFindTarget lets a CLIENT look for
    /// a target only while it has none (in real MP the server re-targets and propagates). A joiner's copy of a robot missile that had
    /// locked onto the joiner kept steering at it after the joiner cloaked - FindPlayerTarget, the only place with the cloak check, was
    /// never called again. In co-op a cloaked player is now never a live homing target: TargetAlive() says no, the stock loop drops the
    /// lock, and the next search (FindPlayerTarget / FindEnemyTarget) skips the cloaked ship. Any missile, any machine, any owner.
    [HarmonyLib.HarmonyPatch(typeof(global::Projectile), "TargetAlive")]
    static class N24_NoHomingOnCloaked
    {
        static readonly System.Reflection.FieldInfo f_player = HarmonyLib.AccessTools.Field(typeof(global::Projectile), "m_cur_target_player");
        static readonly System.Reflection.FieldInfo f_target = HarmonyLib.AccessTools.Field(typeof(global::Projectile), "m_cur_target");
        static int s_logged;
        static void Postfix(global::Projectile __instance, ref bool __result)
        {
            if (!__result || !CoopConfig.Active || Overload.GameplayManager.IsMultiplayer) return;
            try
            {
                var p = f_player != null ? f_player.GetValue(__instance) as Overload.Player : null;
                if (p == null && f_target != null)
                {
                    var t = f_target.GetValue(__instance) as UnityEngine.Transform;
                    var ship = t != null ? t.GetComponent<Overload.PlayerShip>() : null;
                    if (ship != null) p = ship.c_player;
                }
                if (p == null || !p.m_cloaked) return;
                __result = false;
                if (s_logged++ < 10) CoopLog.Write("COMBAT", "homing projectile lost its lock on cloaked netId=" + p.netId.Value + (p.isLocalPlayer ? " (us)" : ""));
            }
            catch (System.Exception ex) { CoopLog.Error("N24", ex); }
        }
    }
}

namespace OlCoop.Net
{
    /// N25 (0.10.9, user: "near the alien energy sockets my energy gets drained to 10 every time - 'ENERGY INCREASED TO 10'"): the weak
    /// recharge field (AlienTriggerEnergyWeak) calls Player.AddWeakEnergy(15/s, max 10) on the server, which only tops a ship up to 10.
    /// olmod's MPSniperPacketsAddWeakEnergy postfix then sends msg 135 to the client UNCONDITIONALLY, and olmod's client handler sets
    /// energy = Min(energy + amount, 10) - every tick in the field cut a joiner's energy to 10. In co-op that postfix is skipped; N26
    /// gives the joiner the stock top-up itself (energy is the joiner's own under olmod's sniper packets).
    [HarmonyLib.HarmonyPatch]
    static class N25_NoOlmodWeakEnergyPacket
    {
        public const string OlmodTarget = "GameMod.MPSniperPacketsAddWeakEnergy:Postfix";
        static bool Prepare() { return HarmonyLib.AccessTools.TypeByName("GameMod.MPSniperPacketsAddWeakEnergy") != null; }
        static System.Reflection.MethodBase TargetMethod() { return HarmonyLib.AccessTools.Method(HarmonyLib.AccessTools.TypeByName("GameMod.MPSniperPacketsAddWeakEnergy"), "Postfix"); }
        static bool Prefix() { return !CoopConfig.Active || Overload.GameplayManager.IsMultiplayer; }
    }

    /// N26: the joiner's own ship in a weak recharge field gets the stock top-up (to max_energy) locally.
    [HarmonyLib.HarmonyPatch(typeof(Overload.Player), "AddWeakEnergy")]
    static class N26_JoinerWeakEnergy
    {
        static int s_logged;
        static void Prefix(Overload.Player __instance, float energy, float max_energy)
        {
            if (!CoopConfig.IsJoiner || Overload.GameplayManager.IsMultiplayer || UnityEngine.Networking.NetworkServer.active || !__instance.isLocalPlayer) return;
            float e = (float)__instance.m_energy;
            if (e >= max_energy) return;
            __instance.m_energy = UnityEngine.Mathf.Min(e + energy, max_energy);
            if (s_logged++ < 3) CoopLog.Write("ITEM", "joiner: weak recharge field: energy " + e.ToString("F1") + " -> " + ((float)__instance.m_energy).ToString("F1") + " (max " + max_energy + ")");
        }
    }

    /// N27 (0.10.9, user: "the sound I make running into a wall transfers to the host even though I am far away"):
    /// PlayerShip.PlayLevelCollideSound plays a 2D cue for whichever ship hit the level, and the host simulates every ship. In co-op
    /// only the local ship's wall bumps are heard (stock MP never simulates other players' collisions on a client).
    [HarmonyLib.HarmonyPatch(typeof(Overload.PlayerShip), "PlayLevelCollideSound")]
    static class N27_OnlyMyWallBumps
    {
        static bool Prefix(Overload.PlayerShip __instance)
        {
            if (!CoopConfig.Active || Overload.GameplayManager.IsMultiplayer) return true;
            return __instance.isLocalPlayer;
        }
    }
}

namespace OlCoop.Net
{
    /// N28 (0.10.9, user: "the energy center charges only one player at a time; if another player enters it stops charging").
    /// TriggerEnergy.OnTriggerStay runs only on the server: AddEnergyDefault on the HOST's copy of each ship, and olmod forwards it to
    /// a joiner only while that copy reads below 100 - but a joiner's energy is its own (olmod sniper packets), so the host's copy is
    /// a stale number and the joiner's charging stopped and started at random. In co-op each machine charges its own ship: the host's
    /// trigger skips other players' ships, a joiner's trigger tops up its own (15 per second, max 100, like the stock code).
    [HarmonyLib.HarmonyPatch(typeof(global::TriggerEnergy), "OnTriggerStay")]
    static class N28_EachChargesOwnShip
    {
        static int s_logged;
        static bool Prefix(UnityEngine.Collider other)
        {
            if (!CoopConfig.Active || Overload.GameplayManager.IsMultiplayer || other == null) return true;
            var p = other.GetComponent<Overload.Player>();
            if (p == null) return true;
            if (UnityEngine.Networking.NetworkServer.active) return p.isLocalPlayer;
            if (!p.isLocalPlayer) return false;
            float e = (float)p.m_energy;
            if (e >= 100f) return false;
            p.m_energy = UnityEngine.Mathf.Min(e + 15f * RUtility.FRAMETIME_FIXED, 100f);
            if (p.c_player_ship != null) p.c_player_ship.m_energy_flash = UnityEngine.Mathf.Min(1f, p.c_player_ship.m_energy_flash + 0.5f * 15f * RUtility.FRAMETIME_FIXED);
            if (s_logged++ < 3) CoopLog.Write("ITEM", "joiner: energy center charging our ship: " + e.ToString("F1") + " -> " + ((float)p.m_energy).ToString("F1"));
            return false;
        }
    }
}
