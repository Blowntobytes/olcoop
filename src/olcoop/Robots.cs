using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using Overload;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Networking.NetworkSystem;

namespace OlCoop.Robots
{
    /// <summary>
    /// Robots (docs/phase2a-design.md): host-authoritative robots, player-judged hits.
    /// Host: runs robot AI, targets the nearest player, streams robot state/spawns/deaths/fire to joiners, owns hp and deaths.
    /// Joiner: robots are kinematic puppets driven by host state; local AI, deaths, drops and matcen spawns are off.
    /// Damage (0.8.2): each player judges their own hits on their own screen and sends them to the host (P6/P21), so hitting
    /// a robot does not depend on ping. The host's re-simulated copies of joiner shots stopped being a damage source.
    /// </summary>
    public static class RNet
    {
        public const short LevelInfo = 171;     // H->J int difficulty (sent before SceneLoad)
        public const short Manifest = 162;      // H->J reply to RegistryReady
        public const short RegistryReady = 163; // J->H joiner built its registry
        public const short StateBatch = 165;    // H->J unreliable-sequenced
        public const short Spawn = 166;         // H->J reliable
        public const short Death = 167;         // H->J reliable
        public const short Explode = 168;       // H->J reliable
        public const short FireBatch = 169;     // H->J reliable (joiners judge these shots' damage on their own ship since 0.8.2 - a lost shot would be damage immunity)
        public const short Hit = 214;           // J->H RobotHitMsg (joiner's local hit on a robot)
        public const short NeedRobot = 218;     // J->H IntegerMessage (0.10.8): I get state for this robot id but never got its spawn

        public const int ChReliable = 0, ChUnrelSeq = 1, ChUnrel = 2;
    }

    // ----------------------------------------------------------------- messages
    public class RegistryReadyMsg : MessageBase
    {
        public uint hash; public ushort count;
        public override void Serialize(NetworkWriter w) { w.Write(hash); w.Write(count); }
        public override void Deserialize(NetworkReader r) { hash = r.ReadUInt32(); count = r.ReadUInt16(); }
    }

    public class ManifestMsg : MessageBase
    {
        public uint hash; public ushort count; public byte[] alive = new byte[0];
        public override void Serialize(NetworkWriter w) { w.Write(hash); w.Write(count); w.WriteBytesAndSize(alive, alive.Length); }
        public override void Deserialize(NetworkReader r) { hash = r.ReadUInt32(); count = r.ReadUInt16(); alive = r.ReadBytesAndSize(); }
    }

    public struct RState
    {
        public ushort id; public byte flags, mode, sub, dmgFlash; public ushort hp;
        public int anim; public byte animT, animSpeed; // 0.6.16: animator layer 0 state (shortNameHash) + normalized time (0-255)
        public Vector3 pos, vel; public Quaternion rot;
        public const byte F_ACTIVE = 1, F_CLOAK = 2, F_HEADLIGHT = 4, F_STASIS = 8, F_REVEALED = 16;
    }

    public class StateBatchMsg : MessageBase
    {
        public float hostTime; public List<RState> e = new List<RState>();
        public override void Serialize(NetworkWriter w)
        {
            w.Write(hostTime); w.Write((byte)e.Count);
            foreach (var s in e)
            {
                w.Write(s.id); w.Write(s.flags); w.Write(s.mode); w.Write(s.sub);
                w.Write(s.pos); w.Write(s.rot);
                w.Write((short)Mathf.Clamp(s.vel.x * 100f, -32767, 32767)); w.Write((short)Mathf.Clamp(s.vel.y * 100f, -32767, 32767)); w.Write((short)Mathf.Clamp(s.vel.z * 100f, -32767, 32767));
                w.Write(s.hp); w.Write(s.dmgFlash);
                w.Write(s.anim); w.Write(s.animT); w.Write(s.animSpeed);
            }
        }
        public override void Deserialize(NetworkReader r)
        {
            hostTime = r.ReadSingle(); int n = r.ReadByte(); e.Clear();
            for (int i = 0; i < n; i++)
            {
                var s = new RState();
                s.id = r.ReadUInt16(); s.flags = r.ReadByte(); s.mode = r.ReadByte(); s.sub = r.ReadByte();
                s.pos = r.ReadVector3(); s.rot = r.ReadQuaternion();
                s.vel = new Vector3(r.ReadInt16() / 100f, r.ReadInt16() / 100f, r.ReadInt16() / 100f);
                s.hp = r.ReadUInt16(); s.dmgFlash = r.ReadByte();
                s.anim = r.ReadInt32(); s.animT = r.ReadByte(); s.animSpeed = r.ReadByte();
                e.Add(s);
            }
        }
    }

    public class SpawnMsg : MessageBase
    {
        public ushort id; public int etype; public bool super_, variant, hidden; public Vector3 pos; public Quaternion rot;
        public override void Serialize(NetworkWriter w) { w.Write(id); w.Write(etype); w.Write(super_); w.Write(variant); w.Write(hidden); w.Write(pos); w.Write(rot); }
        public override void Deserialize(NetworkReader r) { id = r.ReadUInt16(); etype = r.ReadInt32(); super_ = r.ReadBoolean(); variant = r.ReadBoolean(); hidden = r.ReadBoolean(); pos = r.ReadVector3(); rot = r.ReadQuaternion(); }
    }

    public class DeathMsg : MessageBase
    {
        public ushort id; public int explosionType; public bool instant, exploded; public uint killer; public int weapon; public Vector3 pos, vel;
        public override void Serialize(NetworkWriter w) { w.Write(id); w.Write(explosionType); w.Write(instant); w.Write(exploded); w.Write(killer); w.Write(weapon); w.Write(pos); w.Write(vel); }
        public override void Deserialize(NetworkReader r) { id = r.ReadUInt16(); explosionType = r.ReadInt32(); instant = r.ReadBoolean(); exploded = r.ReadBoolean(); killer = r.ReadUInt32(); weapon = r.ReadInt32(); pos = r.ReadVector3(); vel = r.ReadVector3(); }
    }

    public class ExplodeMsg : MessageBase
    {
        public ushort id; public Vector3 pos;
        public override void Serialize(NetworkWriter w) { w.Write(id); w.Write(pos); }
        public override void Deserialize(NetworkReader r) { id = r.ReadUInt16(); pos = r.ReadVector3(); }
    }

    /// A joiner's locally judged hit on a robot: the DamageInfo fields the host needs to re-create it (owner is added there).
    public class RobotHitMsg : MessageBase
    {
        public ushort id; public float damage, stun, pushForce, pushTorque; public byte type, weapon; public Vector3 pos, pushDir;
        public override void Serialize(NetworkWriter w)
        {
            w.Write(id); w.Write(damage); w.Write(stun); w.Write(pushForce); w.Write(pushTorque);
            w.Write(type); w.Write(weapon); w.Write(pos); w.Write(pushDir);
        }
        public override void Deserialize(NetworkReader r)
        {
            id = r.ReadUInt16(); damage = r.ReadSingle(); stun = r.ReadSingle(); pushForce = r.ReadSingle(); pushTorque = r.ReadSingle();
            type = r.ReadByte(); weapon = r.ReadByte(); pos = r.ReadVector3(); pushDir = r.ReadVector3();
        }
    }

    public struct RFire { public ushort id; public int proj, team, upgrade; public float strength; public bool savePos; public Vector3 pos; public Quaternion rot; }

    public class FireBatchMsg : MessageBase
    {
        public List<RFire> e = new List<RFire>();
        public override void Serialize(NetworkWriter w)
        {
            w.Write((byte)e.Count);
            foreach (var f in e) { w.Write(f.id); w.Write((byte)f.proj); w.Write((byte)f.team); w.Write((byte)f.upgrade); w.Write(f.strength); w.Write(f.savePos); w.Write(f.pos); w.Write(f.rot); }
        }
        public override void Deserialize(NetworkReader r)
        {
            int n = r.ReadByte(); e.Clear();
            for (int i = 0; i < n; i++)
            {
                var f = new RFire();
                f.id = r.ReadUInt16(); f.proj = r.ReadByte(); f.team = r.ReadByte(); f.upgrade = r.ReadByte(); f.strength = r.ReadSingle(); f.savePos = r.ReadBoolean(); f.pos = r.ReadVector3(); f.rot = r.ReadQuaternion();
                e.Add(f);
            }
        }
    }

    // ----------------------------------------------------------------- registry + shared state
    public class Puppet
    {
        public float t0 = -1f, t1 = -1f; public Vector3 p0, p1, v1; public Quaternion r0, r1;
        public byte lastMode = 255;
        public int lastAnim;
        // 0.6.2 prediction: what is on screen minus the prediction, decayed to zero, so a new host state never snaps the robot.
        public Vector3 err; public Quaternion rerr = Quaternion.identity; public bool rebase, shown;
    }

    public static class CoopRobots
    {
        public static readonly Dictionary<ushort, Robot> ById = new Dictionary<ushort, Robot>();
        public static readonly Dictionary<int, ushort> IdOf = new Dictionary<int, ushort>(); // key: Robot.GetInstanceID()
        public static readonly Dictionary<ushort, Puppet> Puppets = new Dictionary<ushort, Puppet>();
        public static readonly HashSet<ushort> DeathSent = new HashSet<ushort>();
        public static readonly HashSet<int> LocallyDying = new HashSet<int>();
        public static ushort PlacedCount;
        public static ushort NextDynamic = 0x8000;
        public static uint Hash;
        public static bool ApplyingRemoteSpawn, ApplyingRemoteFire, InJoinerExplode;
        public static int HostDifficulty = -1;

        // counters (RSYNC log every 5 s)
        public static int TxEntries, TxMsgs, TxBytes, RxEntries, RxUnknown, RxFire, TxFire, SuppressedSpews, Retargets, HostRobotHits, HostRobotFires, TxHits, RxHits;
        static float s_next_report;

        static readonly FieldInfo f_explosion_type = AccessTools.Field(typeof(Robot), "m_explosion_type");
        static readonly FieldInfo f_instant = AccessTools.Field(typeof(Robot), "m_instant_explode");
        static readonly FieldInfo f_hide_frames = AccessTools.Field(typeof(Robot), "m_hide_frames");
        static readonly FieldInfo f_spawn_effect_on = AccessTools.Field(typeof(Robot), "m_spawn_effect_on");
        static readonly MethodInfo m_start_exploding = AccessTools.Method(typeof(Robot), "StartExploding");
        static readonly MethodInfo m_draw_spawn = AccessTools.Method(typeof(Robot), "DrawSpawnMesh");

        public static bool Active { get { CoopConfig.EnsureInit(); return CoopConfig.Active && !GameplayManager.IsMultiplayer; } }
        public static bool IsHost { get { return Active && CoopConfig.IsHost && Server.IsActive(); } }
        public static bool IsJoiner { get { return Active && CoopConfig.IsJoiner && !Server.IsActive(); } }

        public static bool TryId(Robot r, out ushort id) { id = 0; return r != null && IdOf.TryGetValue(r.GetInstanceID(), out id); }
        public static bool IsPuppet(Robot r) { ushort id; return IsJoiner && !r.m_is_guide_bot && TryId(r, out id); }

        public static void Register(Robot r, ushort id)
        {
            ById[id] = r; IdOf[r.GetInstanceID()] = id;
            if (CoopConfig.IsJoiner && r.c_rigidbody != null) { r.c_rigidbody.isKinematic = true; r.c_rigidbody.interpolation = RigidbodyInterpolation.None; }
        }

        static string HierPath(Transform t)
        {
            var parts = new List<string>();
            while (t != null) { parts.Add(t.name + "#" + t.GetSiblingIndex()); t = t.parent; }
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }

        public static void BuildRegistry()
        {
            ById.Clear(); IdOf.Clear(); Puppets.Clear(); DeathSent.Clear(); LocallyDying.Clear();
            NextDynamic = 0x8000;
            var list = new List<KeyValuePair<string, Robot>>();
            foreach (var r in Resources.FindObjectsOfTypeAll<Robot>())
            {
                if (r == null || !r.gameObject.scene.IsValid() || !r.gameObject.scene.isLoaded) continue;
                if (r.m_is_guide_bot || r.robot_type == EnemyType.GUIDEBOT) continue;
                list.Add(new KeyValuePair<string, Robot>(HierPath(r.transform) + "|" + (int)r.robot_type, r));
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            uint h = 2166136261;
            for (int i = 0; i < list.Count; i++)
            {
                Register(list[i].Value, (ushort)i);
                foreach (char c in list[i].Key) { h ^= c; h *= 16777619; }
            }
            Hash = h; PlacedCount = (ushort)list.Count;
            int inactive = 0; foreach (var kv in list) if (!kv.Value.gameObject.activeInHierarchy) inactive++;
            CoopLog.Write("RSYNC", "registry n=" + list.Count + " hash=" + Hash.ToString("X8") + " inactiveAtInit=" + inactive +
                " role=" + (CoopConfig.IsHost ? "host" : "joiner") + (list.Count > 0 ? " first='" + list[0].Key + "'" : ""));
        }

        public static void Report()
        {
            float now = Time.realtimeSinceStartup;
            if (now < s_next_report) return;
            s_next_report = now + 5f;
            if (IsHost)
                CoopLog.Write("RSYNC", "host tx entries=" + TxEntries + " msgs=" + TxMsgs + " bytes/s=" + (TxBytes / 5) + " fire=" + TxFire + " robotShots=" + HostRobotFires + " robotHitsTaken=" + HostRobotHits + " joinerHits=" + RxHits + " retargets=" + Retargets + " registered=" + ById.Count);
            else if (IsJoiner)
                CoopLog.Write("RSYNC", "joiner rx entries=" + RxEntries + " unknownId=" + RxUnknown + " fire=" + RxFire + " hitsSent=" + TxHits + " suppressedSpews=" + SuppressedSpews + " registered=" + ById.Count + " dying=" + LocallyDying.Count);
            TxEntries = TxMsgs = TxBytes = RxEntries = RxUnknown = RxFire = TxFire = SuppressedSpews = Retargets = HostRobotHits = HostRobotFires = TxHits = RxHits = 0;
        }

        // ---------- joiner-side helpers
        public static void CosmeticTick(Robot r)
        {
            int hf = (int)f_hide_frames.GetValue(r);
            if (hf > 0) { hf--; f_hide_frames.SetValue(r, hf); if (hf == 0) r.UnhideMesh(); }
            if ((bool)f_spawn_effect_on.GetValue(r)) m_draw_spawn.Invoke(r, null);
            if (GameManager.m_player_ship != null) r.UpdateTargetInfo();
            r.UpdateMaterialGlows();
        }

        public static void ApplyDeath(DeathMsg m)
        {
            Robot r;
            if (!ById.TryGetValue(m.id, out r) || r == null) { CoopLog.Write("RSYNC", "death for unknown id " + m.id); return; }
            if (!r.alive || r.m_dying) return;
            bool visible = r.gameObject.activeInHierarchy;
            CoopLog.Write("RSYNC", "apply death id=" + m.id + " type=" + r.robot_type + " visible=" + visible + " killer=" + m.killer);
            if (!visible)
            {
                RobotManager.m_master_robot_list.Remove(r);
                r.alive = false;
                UnityEngine.Object.Destroy(r.gameObject);
                return;
            }
            r.m_hp = -1f;
            r.AI_mode = AIModeType.DYING;
            f_instant.SetValue(r, m.instant);
            if (r.c_rigidbody != null) { r.c_rigidbody.isKinematic = false; r.c_rigidbody.velocity = m.vel; }
            LocallyDying.Add(r.GetInstanceID());
            var di = new DamageInfo { damage = 1f, pos = m.pos, weapon = (ProjPrefab)m.weapon };
            m_start_exploding.Invoke(r, new object[] { di });
            f_explosion_type.SetValue(r, Enum.ToObject(f_explosion_type.FieldType, m.explosionType));
            if (m.exploded && r.alive) r.ExplodeNow();
        }

        public static int GetExplosionType(Robot r) { return Convert.ToInt32(f_explosion_type.GetValue(r)); }
        public static bool GetInstant(Robot r) { return (bool)f_instant.GetValue(r); }
    }

    // ----------------------------------------------------------------- host: targeting
    public static class CoopTargets
    {
        class Choice { public PlayerShip ship; public float next; public PlayerShip lastHitBy; public float lastHitTime = -100f; }
        static readonly Dictionary<int, Choice> s_choice = new Dictionary<int, Choice>();
        static readonly FieldInfo f_player_ship = AccessTools.Field(typeof(Robot), "m_player_ship");
        static readonly FieldInfo f_target_rb = AccessTools.Field(typeof(Robot), "target_rigidbody");
        static readonly FieldInfo f_believed_loc = AccessTools.Field(typeof(Robot), "m_believed_player_location");
        static readonly FieldInfo f_last_vis_seg = AccessTools.Field(typeof(Robot), "AI_last_visible_player_segment");
        const int LOS_MASK = 67256321;
        const float RECHECK = 0.4f, HIT_MEMORY = 4f, HIT_WEIGHT = 0.45f, STICKY = 0.75f;

        struct Saved { public Transform t; public Vector3 p; public object ship; public bool valid; public bool cloak; public Player lp; }
        [ThreadStatic] static Saved s_saved;

        static Choice Get(Robot r)
        {
            Choice c; int key = r.GetInstanceID();
            if (!s_choice.TryGetValue(key, out c)) { c = new Choice(); s_choice[key] = c; }
            return c;
        }

        /// Host: remember who last damaged this robot (aggro).
        public static void NoteHit(Robot r, GameObject owner)
        {
            if (r == null || owner == null) return;
            var ps = owner.GetComponent<PlayerShip>();
            if (ps == null) { var p = owner.GetComponent<Player>(); if (p != null) ps = p.c_player_ship; }
            if (ps == null) return;
            var c = Get(r);
            c.lastHitBy = ps; c.lastHitTime = Time.time;
            c.next = 0f; // re-evaluate right away
        }

        /// Threat score (lower = more interesting): distance, halved-ish for whoever shot us recently, sticky for the current target.
        static PlayerShip Choose(Robot r)
        {
            var c = Get(r);
            float now = Time.time;
            if (c.ship != null && now < c.next && Usable(c.ship)) return c.ship;
            c.next = now + RECHECK;
            Vector3 rp = r.c_transform.position;
            PlayerShip best = null, nearest = null; float bestScore = float.MaxValue, nearestD = float.MaxValue;
            foreach (var p in Overload.NetworkManager.m_Players)
            {
                if (p == null || p.c_player_ship == null || !Usable(p.c_player_ship)) continue;
                var ship = p.c_player_ship;
                float d = Vector3.Distance(ship.c_transform.position, rp);
                if (d < nearestD) { nearestD = d; nearest = ship; }
                bool visible = SeesShip(rp, ship, d);
                bool hitMe = c.lastHitBy == ship && now - c.lastHitTime < HIT_MEMORY;
                if (!visible && !hitMe) continue;
                float score = d;
                if (hitMe) score *= HIT_WEIGHT;
                if (ship == c.ship) score *= STICKY;
                if (score < bestScore) { bestScore = score; best = ship; }
            }
            var chosen = best ?? (c.ship != null && Usable(c.ship) ? c.ship : nearest) ?? GameManager.m_player_ship;
            if (chosen != c.ship)
            {
                bool had = c.ship != null;
                c.ship = chosen;
                if (had)
                {
                    CoopRobots.Retargets++;
                    // point the robot's memory at the new target so it turns/paths toward it
                    if (f_believed_loc != null) f_believed_loc.SetValue(r, chosen.c_transform.position);
                    if (f_last_vis_seg != null && chosen.c_moving_object != null) f_last_vis_seg.SetValue(r, chosen.c_moving_object.CurrentSegmentIndex);
                }
            }
            return chosen;
        }

        /// Same test as the robot's own Robot.VisibilityRaycast (mask 67256832: Player_Level, Level, Door, Lava; the first hit must be
        /// the ship's root object). The old LOS_MASK linecast counted layer 0 objects as blocking and differed from what the robot
        /// itself checks, so a robot could be handed a target it can't see while a visible joiner was passed over.
        const int VIS_MASK = 67256832;
        static bool SeesShip(Vector3 rp, PlayerShip ship, float d)
        {
            if (d < 0.01f) return true;
            RaycastHit hit;
            Vector3 dir = (ship.c_transform.position - rp) / d;
            return Physics.Raycast(rp, dir, out hit, d + 1f, VIS_MASK) && hit.collider != null && hit.collider.gameObject == ship.gameObject;
        }

        static bool Usable(PlayerShip s) { return s != null && !(bool)s.m_dying && !(bool)s.m_dead && s.gameObject.activeInHierarchy; }

        public static void Push(Robot r)
        {
            s_saved.valid = false;
            if (Overload.NetworkManager.m_Players.Count < 2) return; // solo: stock behaviour
            var target = Choose(r);
            if (target == null) return;
            // always keep the per-robot fields pointing at the chosen target (they persist between ticks)
            if (r.target_go != target.gameObject) { r.target_go = target.gameObject; f_target_rb.SetValue(r, target.c_rigidbody); }
            if (target == GameManager.m_player_ship) return;
            // 0.6.16: PlayerShip.SegmentIndex is only kept current for the LOCAL ship (RobotManager/GameplayManager copy it from
            // c_moving_object); a joiner's ship on the host kept 0. The robot AI reads m_player_ship.SegmentIndex for its last-seen
            // segment, pathing and "same segment -> ATTACK" (claws), so robots hunting a joiner chased segment 0 and only attacked
            // when the host came near (16:09 run: claw hits on the joiner started when the host arrived).
            if (target.c_moving_object != null) { int sg = target.c_moving_object.CurrentSegmentIndex; if (sg >= 0 && target.SegmentIndex != sg) { target.SegmentIndex = sg; NoteSegFix(target); } }
            s_saved.t = Robot.c_target_transform; s_saved.p = Robot.c_target_transform_position; s_saved.ship = f_player_ship.GetValue(null); s_saved.valid = true;
            Robot.c_target_transform = target.c_transform;
            Robot.c_target_transform_position = target.c_transform.position;
            f_player_ship.SetValue(null, target);
            // 0.10.4 (user: robots chase cloaked players): the stock AI's cloak checks (Robot.cs target position, lose-track, firing)
            // all read GameManager.m_local_player.m_cloaked - the HOST's flag. While this robot thinks about a joiner, the host's flag
            // shows the joiner's (plain field, not the SyncVar setter: nothing is sent), restored in Pop.
            var lp = GameManager.m_local_player;
            if (lp != null && target.c_player != null) { s_saved.lp = lp; s_saved.cloak = lp.m_cloaked; lp.m_cloaked = target.c_player.m_cloaked; }
            else s_saved.lp = null;
        }

        static int s_seg_logs;
        static void NoteSegFix(PlayerShip t) { if (s_seg_logs++ < 5) CoopLog.Write("RSYNC", "host: robot target netId=" + t.c_player.netId.Value + " segment set to " + t.SegmentIndex + " (was stale)"); }

        public static void Pop(Robot r)
        {
            if (!s_saved.valid) return;
            Robot.c_target_transform = s_saved.t; Robot.c_target_transform_position = s_saved.p; f_player_ship.SetValue(null, s_saved.ship);
            if (s_saved.lp != null) { s_saved.lp.m_cloaked = s_saved.cloak; s_saved.lp = null; }
            s_saved.valid = false;
        }

        public static void Clear() { s_choice.Clear(); }
    }

    // ----------------------------------------------------------------- host: sending
    public static class RobotHostNet
    {
        static float s_next_send, s_next_key;
        static readonly List<RFire> s_fire = new List<RFire>();
        static readonly List<ushort> s_pending_spawn = new List<ushort>();
        static readonly Dictionary<ushort, RState> s_last = new Dictionary<ushort, RState>();

        static IEnumerable<NetworkConnection> Joiners()
        {
            foreach (var c in NetworkServer.connections)
                if (c != null && c.connectionId != 0 && c.isConnected && Session.CoopHost.Verified.Contains(c.connectionId)) yield return c;
        }

        static bool HasJoiners() { foreach (var c in Joiners()) return true; return false; }

        static void SendAll(short type, MessageBase msg, int ch)
        {
            foreach (var c in Joiners()) c.SendByChannel(type, msg, ch);
        }

        public static void QueueFire(RFire f) { if (HasJoiners()) s_fire.Add(f); }
        public static void QueueSpawn(ushort id) { s_pending_spawn.Add(id); }

        public static void SendSpawnNow(NetworkConnection only, ushort id, Robot r)
        {
            var m = new SpawnMsg { id = id, etype = (int)r.robot_type, super_ = r.m_super, variant = r.m_variant, hidden = r.m_init_hidden, pos = r.c_transform.position, rot = r.c_transform.rotation };
            if (only != null) only.SendByChannel(RNet.Spawn, m, RNet.ChReliable); else SendAll(RNet.Spawn, m, RNet.ChReliable);
            if (only == null) CoopLog.Write("RSYNC", "spawn id=0x" + id.ToString("X4") + " etype=" + r.robot_type + " pos=" + m.pos.ToString("F1"));
        }

        public static void SendDeath(Robot r, ushort id, uint killer, int weapon, bool exploded)
        {
            if (!CoopRobots.DeathSent.Add(id)) return;
            var m = new DeathMsg { id = id, explosionType = CoopRobots.GetExplosionType(r), instant = CoopRobots.GetInstant(r), exploded = exploded, killer = killer, weapon = weapon, pos = r.c_transform.position, vel = r.c_rigidbody != null ? r.c_rigidbody.velocity : Vector3.zero };
            SendAll(RNet.Death, m, RNet.ChReliable);
            CoopLog.Write("RSYNC", "death id=" + id + " type=" + r.robot_type + " killer=" + killer + (exploded ? " (instant)" : ""));
        }

        public static void SendExplode(ushort id, Vector3 pos) { SendAll(RNet.Explode, new ExplodeMsg { id = id, pos = pos }, RNet.ChReliable); }

        static RState Capture(ushort id, Robot r)
        {
            var s = new RState { id = id, pos = r.c_transform.position, rot = r.c_transform.rotation, vel = r.c_rigidbody != null ? r.c_rigidbody.velocity : Vector3.zero,
                mode = (byte)r.AI_mode, sub = (byte)r.AI_submode, hp = (ushort)Mathf.Clamp(Mathf.Ceil(r.m_hp), 0, 65535), dmgFlash = (byte)Mathf.Clamp(r.m_dmg_flash * 100f, 0, 255) };
            if (r.gameObject.activeInHierarchy) s.flags |= RState.F_ACTIVE;
            if (r.m_cloaked_robot) s.flags |= RState.F_CLOAK;
            if (r.m_headlight_on) s.flags |= RState.F_HEADLIGHT;
            if (r.m_stasis) s.flags |= RState.F_STASIS;
            // 0.10.25 (user, 12-25: level 15 boss still invisible and unhittable for the joiner). The 12-25 logs: during the fight the
            // host streamed the boss (tx ~19 entries/s, only robot active), the joiner received them (rx matched, unknownId=0), but the
            // joiner never logged "revealed id=0" - so the host's boss had m_init_hidden still set while it was out and fighting, and
            // F_REVEALED was never sent; the joiner kept its copy switched off (spawned hidden), so it was invisible and could not be
            // hit, while its shots (sent separately) still landed. A robot that is switched on here is visible here: send it as revealed.
            if (!r.m_init_hidden || r.gameObject.activeInHierarchy) s.flags |= RState.F_REVEALED;
            var an = RobotJoinNet.f_anim != null ? RobotJoinNet.f_anim.GetValue(r) as Animator : null;
            if (an != null && an.isActiveAndEnabled)
            {
                var st = an.GetCurrentAnimatorStateInfo(0);
                s.anim = st.shortNameHash; s.animT = (byte)Mathf.Clamp(Mathf.Repeat(st.normalizedTime, 1f) * 255f, 0f, 255f);
                s.animSpeed = (byte)Mathf.Clamp(an.speed * 50f, 0f, 255f);
            }
            return s;
        }

        static bool Changed(RState a, RState b)
        {
            return a.flags != b.flags || a.mode != b.mode || a.anim != b.anim || a.animSpeed != b.animSpeed || a.sub != b.sub || a.hp != b.hp || a.dmgFlash != b.dmgFlash ||
                   (a.pos - b.pos).sqrMagnitude > 0.0004f || Quaternion.Angle(a.rot, b.rot) > 1f;
        }

        public static void Tick()
        {
            if (!HasJoiners()) { s_fire.Clear(); s_pending_spawn.Clear(); return; }
            // spawns first (reliable channel keeps order with deaths)
            foreach (var id in s_pending_spawn) { Robot r; if (CoopRobots.ById.TryGetValue(id, out r) && r != null) SendSpawnNow(null, id, r); }
            s_pending_spawn.Clear();

            if (s_fire.Count > 0)
            {
                for (int i = 0; i < s_fire.Count; i += 30)
                {
                    var m = new FireBatchMsg(); m.e.AddRange(s_fire.GetRange(i, Math.Min(30, s_fire.Count - i)));
                    SendAll(RNet.FireBatch, m, RNet.ChReliable);
                    CoopRobots.TxFire += m.e.Count;
                }
                s_fire.Clear();
            }

            float now = Time.realtimeSinceStartup;
            if (now < s_next_send) return;
            s_next_send = now + 0.05f; // 20 Hz
            bool key = now >= s_next_key; if (key) s_next_key = now + 1f;
            var batch = new StateBatchMsg { hostTime = now };
            foreach (var kv in CoopRobots.ById)
            {
                var r = kv.Value;
                if (r == null || !r.alive) continue;
                bool active = r.gameObject.activeInHierarchy;
                RState last; bool had = s_last.TryGetValue(kv.Key, out last);
                if (!active && (!had || (last.flags & RState.F_ACTIVE) == 0)) continue;
                var s = Capture(kv.Key, r);
                if (!key && had && !Changed(s, last)) continue;
                s_last[kv.Key] = s;
                batch.e.Add(s);
                if (batch.e.Count == 20) { Flush(batch); batch = new StateBatchMsg { hostTime = now }; }
            }
            if (batch.e.Count > 0) Flush(batch);
        }

        static void Flush(StateBatchMsg b)
        {
            SendAll(RNet.StateBatch, b, RNet.ChUnrelSeq);
            CoopRobots.TxMsgs++; CoopRobots.TxEntries += b.e.Count; CoopRobots.TxBytes += 5 + b.e.Count * 43;
        }

        public static void ResetForLevel() { s_last.Clear(); s_fire.Clear(); s_pending_spawn.Clear(); CoopTargets.Clear(); HostAnimators.Reset(); }

        // ---- handlers
        public static bool ApplyingJoinerHit;

        /// Host: apply a joiner's locally judged robot hit, credited to that joiner's ship (same pattern as CoopWorld.OnHit).
        /// A robot already dead or dying here means the joiner shot a corpse it had not seen die yet - dropped silently.
        public static void OnHit(NetworkMessage msg)
        {
            try
            {
                var m = msg.ReadMessage<RobotHitMsg>();
                Robot r;
                if (!CoopRobots.ById.TryGetValue(m.id, out r) || r == null || !r.alive || r.m_dying) return;
                GameObject owner = null;
                foreach (var p in Overload.NetworkManager.m_Players)
                    if (p != null && p.connectionToClient != null && p.connectionToClient.connectionId == msg.conn.connectionId && p.c_player_ship != null) owner = p.c_player_ship.gameObject;
                var di = new DamageInfo { damage = m.damage, type = (DamageType)m.type, weapon = (ProjPrefab)m.weapon, stun_multiplier = m.stun,
                    push_force = m.pushForce, push_torque = m.pushTorque, pos = m.pos, push_dir = m.pushDir, owner = owner };
                CoopRobots.RxHits++;
                ApplyingJoinerHit = true;
                try { r.ApplyDamage(di); } finally { ApplyingJoinerHit = false; }
            }
            catch (Exception ex) { CoopLog.Error("RobotHostNet.OnHit", ex); }
        }

        /// The joiner discards its own robots and rebuilds the host's exact current set (works for saves, mid-level joins, NG+).
        static int s_need_logged;
        /// 0.10.8: a joiner is missing a robot we stream: send its spawn (alive ones only).
        public static void OnNeedRobot(NetworkMessage msg)
        {
            try
            {
                ushort id = (ushort)msg.ReadMessage<IntegerMessage>().value;
                Robot r;
                bool ok = CoopRobots.ById.TryGetValue(id, out r) && r != null && r.alive && !r.m_dying;
                if (ok) SendSpawnNow(msg.conn, id, r);
                if (s_need_logged++ < 30) CoopLog.Write("RSYNC", "host: conn " + msg.conn.connectionId + " was missing robot id=0x" + id.ToString("X4") + (ok ? " (" + r.robot_type + " at " + r.transform.position.ToString("F0") + "): spawn re-sent" : ": not alive here, nothing sent"));
            }
            catch (Exception ex) { CoopLog.Error("OnNeedRobot", ex); }
        }

        public static void OnRegistryReady(NetworkMessage msg)
        {
            var m = msg.ReadMessage<RegistryReadyMsg>();
            msg.conn.Send(RNet.Manifest, new ManifestMsg { hash = CoopRobots.Hash, count = CoopRobots.PlacedCount });
            int sent = 0, hidden = 0;
            foreach (var kv in CoopRobots.ById)
            {
                var r = kv.Value;
                if (r == null || !r.alive || r.m_dying) continue;
                SendSpawnNow(msg.conn, kv.Key, r);
                sent++; if (r.m_init_hidden) hidden++;
            }
            CoopLog.Write("RSYNC", "world sync -> conn " + msg.conn.connectionId + ": sent " + sent + " robots (" + hidden + " hidden) of " + CoopRobots.ById.Count +
                " registered; joiner had " + m.count + " local");
        }
    }

    // ----------------------------------------------------------------- joiner: receiving
    public static class RobotJoinNet
    {
        static float s_offset; static bool s_offset_valid;
        static readonly Dictionary<ushort, RState> s_pending = new Dictionary<ushort, RState>();

        static float HostNow() { return Time.realtimeSinceStartup - s_offset; }

        public static void SendRegistryReady()
        {
            var c = Client.GetClient();
            if (c == null || !c.isConnected) return;
            c.Send(RNet.RegistryReady, new RegistryReadyMsg { hash = CoopRobots.Hash, count = CoopRobots.PlacedCount });
            CoopLog.Write("RSYNC", "registry ready sent hash=" + CoopRobots.Hash.ToString("X8") + " n=" + CoopRobots.PlacedCount);
        }

        /// Joiner: our shot hit a robot on our screen. The host owns hp and deaths, so send it the hit.
        public static void SendHit(Robot r, DamageInfo di)
        {
            ushort id;
            var c = Client.GetClient();
            if (c == null || !CoopRobots.TryId(r, out id)) return;
            c.Send(RNet.Hit, new RobotHitMsg { id = id, damage = di.damage, type = (byte)di.type, weapon = (byte)di.weapon, stun = di.stun_multiplier,
                pushForce = di.push_force, pushTorque = di.push_torque, pos = di.pos, pushDir = di.push_dir });
            CoopRobots.TxHits++;
            if (s_hits_logged++ < 20) CoopLog.Write("RSYNC", "joiner: hit robot " + id + " dmg=" + di.damage.ToString("F1") + " weapon=" + di.weapon + " -> host");
        }
        static int s_hits_logged;

        public static void OnLevelInfo(NetworkMessage msg)
        {
            CoopRobots.HostDifficulty = msg.ReadMessage<IntegerMessage>().value;
            CoopLog.Write("RSYNC", "host difficulty " + CoopRobots.HostDifficulty);
        }

        /// Host is about to send its full robot set: remove every robot we loaded locally.
        public static void OnManifest(NetworkMessage msg)
        {
            msg.ReadMessage<ManifestMsg>();
            int removed = 0;
            foreach (var r in new List<Robot>(CoopRobots.ById.Values))
            {
                if (r == null) continue;
                RobotManager.m_master_robot_list.Remove(r);
                r.alive = false;
                UnityEngine.Object.Destroy(r.gameObject);
                removed++;
            }
            CoopRobots.ById.Clear(); CoopRobots.IdOf.Clear(); CoopRobots.Puppets.Clear(); CoopRobots.LocallyDying.Clear();
            WorldSynced = true;
            CoopLog.Write("RSYNC", "world sync: removed " + removed + " local robots, waiting for host's set");
        }

        public static bool WorldSynced;

        // 0.10.8 (user: invisible bot; 0.10.3 log: the host streamed 3 live robots the joiner never created, for minutes): a robot we
        // get state for but don't have is asked for (msg 218, once per id per 3 s); the host answers with its spawn if it is alive.
        static readonly Dictionary<ushort, float> s_asked = new Dictionary<ushort, float>();
        static int s_ask_logged;
        static void AskForRobot(ushort id)
        {
            if (!WorldSynced) return; // the host's full set is still on its way
            float now = Time.realtimeSinceStartup, t;
            if (s_asked.TryGetValue(id, out t) && now - t < 3f) return;
            s_asked[id] = now;
            var c = Client.GetClient();
            if (c == null || !c.isConnected) return;
            c.Send(RNet.NeedRobot, new IntegerMessage(id));
            if (s_ask_logged++ < 30) CoopLog.Write("RSYNC", "joiner: host sends state for robot id=0x" + id.ToString("X4") + " that we don't have; asked for it");
        }
        public static void ResetAsks() { s_asked.Clear(); s_ask_logged = 0; }

        public static void OnState(NetworkMessage msg)
        {
            var m = msg.ReadMessage<StateBatchMsg>();
            float sample = Time.realtimeSinceStartup - m.hostTime;
            if (!s_offset_valid || sample < s_offset) { s_offset = sample; s_offset_valid = true; } else s_offset += (sample - s_offset) * 0.01f;
            foreach (var s in m.e)
            {
                CoopRobots.RxEntries++;
                Robot r;
                if (!CoopRobots.ById.TryGetValue(s.id, out r) || r == null) { CoopRobots.RxUnknown++; AskForRobot(s.id); continue; }
                Puppet p;
                if (!CoopRobots.Puppets.TryGetValue(s.id, out p)) { p = new Puppet(); CoopRobots.Puppets[s.id] = p; }
                if (p.t1 < 0f) { p.t0 = m.hostTime - 0.05f; p.p0 = s.pos; p.r0 = s.rot; }
                else { p.t0 = p.t1; p.p0 = p.p1; p.r0 = p.r1; }
                p.t1 = m.hostTime; p.p1 = s.pos; p.r1 = s.rot; p.v1 = s.vel; p.rebase = true;
                ApplyFields(r, s, p);
            }
        }

        static int s_forceon_logs;
        static void ApplyFields(Robot r, RState s, Puppet p)
        {
            if (r.m_dying || !r.alive) return;
            var mode = (AIModeType)s.mode;
            if (r.AI_mode != mode) r.AI_mode = mode;
            r.AI_submode = (AISubmodeType)s.sub;
            r.m_hp = s.hp;
            r.m_dmg_flash = Mathf.Max(r.m_dmg_flash, s.dmgFlash / 100f);
            r.m_cloaked_robot = (s.flags & RState.F_CLOAK) != 0;
            r.m_headlight_on = (s.flags & RState.F_HEADLIGHT) != 0;
            if ((s.flags & RState.F_REVEALED) != 0 && r.m_init_hidden) { r.RevealRobot(); CoopLog.Write("RSYNC", "revealed id=" + s.id + (r.m_is_boss ? " (BOSS " + r.robot_type + ")" : "")); }
            // 0.10.25: the host has it switched on, so it is visible there - never leave our copy switched off (covers a host older
            // than 0.10.25 too, which did not set F_REVEALED for an active-but-flagged-hidden boss).
            else if ((s.flags & RState.F_ACTIVE) != 0 && !r.gameObject.activeSelf && (r.m_init_hidden || r.m_is_boss))
            {
                r.m_init_hidden = false; r.gameObject.SetActive(true);
                if (r.m_is_boss || s_forceon_logs++ < 40) CoopLog.Write("RSYNC", "joiner: robot id=" + s.id + " " + r.robot_type + (r.m_is_boss ? " (BOSS)" : "") + " is switched on at the host but was off here; switched on");
            }
            CheckVisible(r, s);
            // 0.10.15 (user, 12-09: the alien boss was invisible for both joiners, only the host saw it; the joiner's copy of BOSS3 died
            // with visible=False). RobotManager.ActivateRobot switches off any robot outside the joiner's "relevant" segments, and
            // RobotInRelevantSegment trusts m_current_segment while m_believed_valid_current_segment is set - a puppet moved by the
            // host's updates never updates its segment (the AI that does it only runs on the host), so a boss that moves around its
            // arena was culled by a stale segment. Make the game look its segment up from the current position.
            r.m_believed_valid_current_segment = false;
            BossWatch.Rx(s.id);
            p.lastMode = s.mode;
            ApplyAnim(r, s, p);
        }

        // 0.10.9 (user: "some bots were invisible still on client side"; no log line showed why). The host sends state only for robots
        // that exist and are revealed there; a joiner copy that is switched off (or has no renderer on) while the host says it is revealed
        // can only be seen as an invisible attacker. Check each robot once when its first state arrives (and again every 10 s),
        // switch a wrongly hidden copy on, and log what was found.
        static readonly System.Collections.Generic.Dictionary<ushort, float> s_vis_checked = new System.Collections.Generic.Dictionary<ushort, float>();
        static int s_vis_logs;
        public static void ResetVisibleChecks() { s_vis_checked.Clear(); }
        static void CheckVisible(Robot r, RState s)
        {
            if ((s.flags & RState.F_REVEALED) == 0) return;
            float now = Time.realtimeSinceStartup, at;
            if (s_vis_checked.TryGetValue(s.id, out at) && now - at < 10f) return;
            s_vis_checked[s.id] = now;
            var go = r.gameObject;
            if (!go.activeSelf)
            {
                go.SetActive(true);
                if (s_vis_logs++ < 30) CoopLog.Write("RSYNC", "joiner: robot id=" + s.id + " " + r.robot_type + " is revealed on the host but was switched off here; switched on");
                return;
            }
            if (r.m_cloaked_robot) return;
            int on = 0, all = 0;
            foreach (var rend in go.GetComponentsInChildren<Renderer>(false)) { if (rend is ParticleSystemRenderer) continue; all++; if (rend.enabled) on++; }
            if (all > 0 && on == 0)
            {
                foreach (var rend in go.GetComponentsInChildren<Renderer>(false)) if (!(rend is ParticleSystemRenderer)) rend.enabled = true;
                if (s_vis_logs++ < 30) CoopLog.Write("RSYNC", "joiner: robot id=" + s.id + " " + r.robot_type + " had all " + all + " renderer(s) off while not cloaked; turned on");
            }
            else if (!go.activeInHierarchy && s_vis_logs++ < 30)
                CoopLog.Write("RSYNC", "joiner: robot id=" + s.id + " " + r.robot_type + " is under a switched-off parent (" + (go.transform.parent != null ? go.transform.parent.name : "?") + ")");
        }

        /// 0.6.16: robot animations (claw swings, Shredder charge/blade arms, waking...) are started by the AI, which only runs on the
        /// host. Play the host's current animator state on the puppet when it differs; the controller runs it on from there.
        public static readonly FieldInfo f_anim = AccessTools.Field(typeof(Robot), "c_anim");
        static int s_anim_logs;
        static void ApplyAnim(Robot r, RState s, Puppet p)
        {
            if (s.anim == 0 || f_anim == null) return;
            var an = f_anim.GetValue(r) as Animator;
            if (an == null || !an.isActiveAndEnabled) return;
            // 0.6.17: the host's speed too (robots sleep with animator speed 0; the AI sets it back to 1 when it plays a state)
            an.speed = s.animSpeed / 50f;
            // 0.6.17: only when the HOST's state changes. 0.6.16 compared with the puppet's current state, which reads back the old
            // state until the animator next evaluates, so the same state was restarted with every update (glitchy claw animation).
            if (s.anim == p.lastAnim) return;
            p.lastAnim = s.anim;
            if (!an.HasState(0, s.anim)) return;
            an.Play(s.anim, 0, s.animT / 255f);
            if (s_anim_logs++ < 20) CoopLog.Write("RSYNC", "puppet id=" + s.id + " " + r.robot_type + " animation " + s.anim + " speed " + (s.animSpeed / 50f).ToString("F2") + " from the host");
        }

        // ---- display time
        // Up to 0.6.1 robots were drawn 0.1 s behind the newest host state (interpolation between two 20 Hz states). With the
        // one-way network delay on top, a joiner saw and shot at robots ~150 ms in the past at CA-WI distance, while its shots are
        // judged on the host against the robots' present. Now (default) they are drawn where they should be on the host *now* plus
        // the shot's trip there: HostNow() (= host clock of the newest state's send time, i.e. one-way delay behind) + round trip,
        // capped at CoopConfig.RobotLeadMax, by dead reckoning from the last state's position and velocity. A new state moves the
        // prediction; the difference to what is on screen fades out over ~0.1 s (Puppet.err), with a snap above 4 units.
        // -cooprobots interp restores the old display for A/B tests.
        const float SnapDistance = 4f, ErrTau = 0.1f, MaxExtrapolation = 0.35f;
        static float s_next_render_log; static int s_snaps; static float s_err_sum; static int s_err_n;

        public static float Lead()
        {
            float rtt = OlCoop.Session.CoopLobby.MyRtt;
            return rtt < 0f ? 0f : Mathf.Clamp(rtt, 0f, CoopConfig.RobotLeadMax);
        }

        public static void Tick()
        {
            if (!s_offset_valid) return;
            if (!CoopConfig.RobotPredict) { TickInterp(); return; }
            float lead = Lead();
            float render = HostNow() + lead;
            float k = Mathf.Exp(-Time.deltaTime / ErrTau);
            foreach (var kv in CoopRobots.Puppets)
            {
                Robot r;
                if (!CoopRobots.ById.TryGetValue(kv.Key, out r) || r == null || !r.alive || r.m_dying) continue;
                var p = kv.Value;
                if (p.t1 < 0f) continue;
                float ex = Mathf.Clamp(render - p.t1, 0f, MaxExtrapolation);
                Vector3 target = p.p1 + p.v1 * ex; Quaternion trot = p.r1;
                if (p.rebase)
                {
                    p.rebase = false;
                    if (p.shown)
                    {
                        Vector3 e = r.c_transform.position - target;
                        if (e.sqrMagnitude > SnapDistance * SnapDistance) { p.err = Vector3.zero; p.rerr = Quaternion.identity; s_snaps++; }
                        else { p.err = e; p.rerr = r.c_transform.rotation * Quaternion.Inverse(trot); s_err_sum += e.magnitude; s_err_n++; }
                    }
                }
                p.err *= k;
                p.rerr = Quaternion.Slerp(Quaternion.identity, p.rerr, k);
                Place(r, target + p.err, p.rerr * trot);
                p.shown = true;
            }
            if (Time.realtimeSinceStartup >= s_next_render_log)
            {
                s_next_render_log = Time.realtimeSinceStartup + 15f;
                float rtt = OlCoop.Session.CoopLobby.MyRtt;
                CoopLog.Write("RSYNC", "joiner robots: predict lead=" + Mathf.RoundToInt(lead * 1000f) + " ms (rtt " + (rtt < 0f ? "?" : Mathf.RoundToInt(rtt * 1000f) + " ms") +
                    ", cap " + Mathf.RoundToInt(CoopConfig.RobotLeadMax * 1000f) + ") corrections avg " + (s_err_n > 0 ? (s_err_sum / s_err_n).ToString("F2") : "0") + " u over " + s_err_n + ", snaps " + s_snaps);
                s_err_sum = 0f; s_err_n = 0; s_snaps = 0;
            }
        }

        static void Place(Robot r, Vector3 pos, Quaternion rot)
        {
            if ((r.c_transform.position - pos).sqrMagnitude > 0.25f) r.m_believed_valid_current_segment = false;
            r.c_transform.position = pos; r.c_transform.rotation = rot;
            r.c_transform_position = pos; r.c_transform_rotation = rot;
            r.c_transform_forward = rot * Vector3.forward; r.c_transform_right = rot * Vector3.right; r.c_transform_up = rot * Vector3.up;
        }

        /// 0.6.1 display: 0.1 s behind the newest host state.
        static void TickInterp()
        {
            float render = HostNow() - 0.1f;
            foreach (var kv in CoopRobots.Puppets)
            {
                Robot r;
                if (!CoopRobots.ById.TryGetValue(kv.Key, out r) || r == null || !r.alive || r.m_dying) continue;
                var p = kv.Value;
                if (p.t1 < 0f) continue;
                Vector3 pos; Quaternion rot;
                if (render <= p.t1 && p.t1 > p.t0)
                {
                    float t = Mathf.Clamp01((render - p.t0) / (p.t1 - p.t0));
                    pos = Vector3.Lerp(p.p0, p.p1, t); rot = Quaternion.Slerp(p.r0, p.r1, t);
                }
                else
                {
                    float ex = Mathf.Clamp(render - p.t1, 0f, 0.2f);
                    pos = p.p1 + p.v1 * ex; rot = p.r1;
                }
                Place(r, pos, rot);
            }
        }

        static int s_unhidden_logs;
        public static void OnSpawn(NetworkMessage msg)
        {
            var m = msg.ReadMessage<SpawnMsg>();
            Robot existing;
            if (CoopRobots.ById.TryGetValue(m.id, out existing) && existing != null) return;
            GameObject go;
            CoopRobots.ApplyingRemoteSpawn = true;
            try { go = RobotManager.SpawnNewRobotNoParent(m.pos, m.etype, true); }
            finally { CoopRobots.ApplyingRemoteSpawn = false; }
            if (go == null) { CoopLog.Write("RSYNC", "remote spawn failed id=" + m.id); return; }
            var r = go.GetComponent<Robot>();
            go.transform.rotation = m.rot;
            if (m.super_ && !r.m_super) r.MakeRobotSuper();
            if (m.variant && !r.m_variant) r.MakeRobotVariant();
            CoopRobots.Register(r, m.id);
            if (m.hidden) { r.m_init_hidden = true; go.SetActive(false); }
            else if (r.m_init_hidden)
            {
                // 0.10.9 (user: a later alien boss was invisible on the client, only its shots showed). Robot.Start switches the
                // GameObject off when m_init_hidden is set, and the BOSS3B prefab has it set: the host reveals what it spawns
                // itself, but every copy the joiner made (0x8003-0x8008 in the 12-04 log) died with visible=False. The host sent
                // them as revealed, so clear the flag before Start runs.
                r.m_init_hidden = false;
                if (s_unhidden_logs++ < 20) CoopLog.Write("RSYNC", "apply spawn id=0x" + m.id.ToString("X4") + " " + (EnemyType)m.etype + ": prefab starts hidden, host has it revealed - kept visible");
            }
            s_spawned++;
            if (m.id >= 0x8000 || s_spawned % 25 == 0) CoopLog.Write("RSYNC", "apply spawn id=0x" + m.id.ToString("X4") + " etype=" + (EnemyType)m.etype + " total=" + s_spawned + (m.hidden ? " hidden" : ""));
        }

        public static void OnDeath(NetworkMessage msg)
        {
            try { CoopRobots.ApplyDeath(msg.ReadMessage<DeathMsg>()); } catch (Exception ex) { CoopLog.Error("OnDeath", ex); }
        }

        public static void OnExplode(NetworkMessage msg)
        {
            var m = msg.ReadMessage<ExplodeMsg>();
            Robot r;
            if (CoopRobots.ById.TryGetValue(m.id, out r) && r != null && r.alive)
            {
                if (!r.gameObject.activeInHierarchy) { RobotManager.m_master_robot_list.Remove(r); r.alive = false; UnityEngine.Object.Destroy(r.gameObject); return; }
                try { r.ExplodeNow(); } catch (Exception ex) { CoopLog.Error("OnExplode", ex); }
            }
        }

        public static void OnFire(NetworkMessage msg)
        {
            var m = msg.ReadMessage<FireBatchMsg>();
            foreach (var f in m.e)
            {
                Robot r;
                if (!CoopRobots.ById.TryGetValue(f.id, out r) || r == null || !r.alive) continue;
                CoopRobots.RxFire++;
                CoopRobots.ApplyingRemoteFire = true;
                try { ProjectileManager.FireProjectileRobot(r, (ProjPrefab)f.proj, f.pos, f.rot, r.c_go, f.strength, (ProjTeam)f.team, (WeaponUnlock)f.upgrade, f.savePos); }
                catch (Exception ex) { CoopLog.Error("OnFire", ex); }
                finally { CoopRobots.ApplyingRemoteFire = false; }
            }
        }

        static int s_spawned;
        public static void ResetForLevel() { s_pending.Clear(); s_spawned = 0; WorldSynced = false; ResetAsks(); }
    }

    // ================================================================= patches

    /// Handler registration (piggybacks on the session registration points).
    [HarmonyPatch(typeof(Server), "RegisterHandlers")]
    static class R0_ServerHandlers
    {
        static void Postfix()
        {
            CoopConfig.EnsureInit();
            if (!CoopConfig.IsHost) return;
            NetworkServer.RegisterHandler(RNet.RegistryReady, RobotHostNet.OnRegistryReady);
            NetworkServer.RegisterHandler(RNet.Hit, RobotHostNet.OnHit);
            NetworkServer.RegisterHandler(RNet.NeedRobot, RobotHostNet.OnNeedRobot);
        }
    }

    [HarmonyPatch(typeof(Client), "RegisterHandlers")]
    static class R0_ClientHandlers
    {
        static void Postfix()
        {
            CoopConfig.EnsureInit();
            if (!CoopConfig.IsJoiner || Client.GetClient() == null) return;
            var c = Client.GetClient();
            c.RegisterHandler(RNet.LevelInfo, RobotJoinNet.OnLevelInfo);
            c.RegisterHandler(RNet.Manifest, RobotJoinNet.OnManifest);
            c.RegisterHandler(RNet.StateBatch, RobotJoinNet.OnState);
            c.RegisterHandler(RNet.Spawn, RobotJoinNet.OnSpawn);
            c.RegisterHandler(RNet.Death, RobotJoinNet.OnDeath);
            c.RegisterHandler(RNet.Explode, RobotJoinNet.OnExplode);
            c.RegisterHandler(RNet.FireBatch, RobotJoinNet.OnFire);
        }
    }

    /// P1: build the id registry on both peers once the level's robots exist.
    [HarmonyPatch(typeof(RobotManager), "InitializeForNewLevel")]
    static class P1_Registry
    {
        static void Postfix(bool loading_saved_game)
        {
            if (!CoopRobots.Active) return;
            try
            {
                RobotHostNet.ResetForLevel(); RobotJoinNet.ResetForLevel();
                CoopRobots.BuildRegistry();
                if (loading_saved_game) CoopLog.Write("RSYNC", "WARNING: level loaded from a save; joiners may not match robot ids");
                if (CoopRobots.IsJoiner) RobotJoinNet.SendRegistryReady();
            }
            catch (Exception ex) { CoopLog.Error("P1", ex); }
        }
    }

    /// P2: robots spawned during play. Host assigns a dynamic id; joiner destroys any local (non-host) spawn.
    [HarmonyPatch(typeof(RobotManager), "SpawnNewRobotNoParent")]
    static class P2_DynamicSpawn
    {
        static void Postfix(int etype, GameObject __result)
        {
            if (!CoopRobots.Active || __result == null || etype == (int)EnemyType.GUIDEBOT) return;
            try
            {
                var r = __result.GetComponent<Robot>();
                if (r == null) return;
                if (CoopRobots.IsHost)
                {
                    ushort id = CoopRobots.NextDynamic++;
                    CoopRobots.Register(r, id);
                    RobotHostNet.QueueSpawn(id);
                }
                else if (CoopRobots.IsJoiner && !CoopRobots.ApplyingRemoteSpawn)
                {
                    RobotManager.m_master_robot_list.Remove(r);
                    r.alive = false;
                    UnityEngine.Object.Destroy(__result);
                    CoopLog.Write("RSYNC", "orphan local spawn destroyed etype=" + (EnemyType)etype);
                }
            }
            catch (Exception ex) { CoopLog.Error("P2", ex); }
        }
    }

    /// P3: joiner never spawns from matcens (host does, and replicates).
    [HarmonyPatch(typeof(RobotMatcen), "SpawnRobot")]
    static class P3_NoJoinerMatcen
    {
        static bool Prefix() { return !CoopRobots.IsJoiner; }
    }

    /// P4: Robot.Update. Joiner: cosmetic tick only. Host: per-robot target swap.
    [HarmonyPatch(typeof(Robot), "Update")]
    static class P4_RobotUpdate
    {
        static bool Prefix(Robot __instance)
        {
            if (!CoopRobots.Active) return true;
            if (CoopRobots.IsJoiner)
            {
                if (!CoopRobots.IsPuppet(__instance) || CoopRobots.LocallyDying.Contains(__instance.GetInstanceID())) return true;
                if (GameplayManager.GamePaused) return false;
                try { CoopRobots.CosmeticTick(__instance); } catch (Exception ex) { CoopLog.Error("P4 cosmetic", ex); }
                return false;
            }
            if (CoopRobots.IsHost && !__instance.m_is_guide_bot) CoopTargets.Push(__instance);
            return true;
        }
        static Exception Finalizer(Robot __instance, Exception __exception)
        {
            if (CoopRobots.IsHost) CoopTargets.Pop(__instance);
            return __exception;
        }
    }

    /// P5: Robot.FixedUpdate. Joiner: no AI/physics/pathing unless dying locally. Host: per-robot target swap.
    [HarmonyPatch(typeof(Robot), "FixedUpdate")]
    static class P5_RobotFixedUpdate
    {
        static bool Prefix(Robot __instance)
        {
            if (!CoopRobots.Active) return true;
            if (CoopRobots.IsJoiner)
            {
                if (!CoopRobots.IsPuppet(__instance) || CoopRobots.LocallyDying.Contains(__instance.GetInstanceID())) return true;
                // 0.6.10: melee robots (Shredder = BLADESA) spin their blades in their AI tick (Robot.cs: MaybeSpinBlades(CHARGE &&
                // ATTACK)), which never runs on a puppet; the host's AI mode/submode arrive with every state, so spin from those.
                if (__instance.m_is_melee && !__instance.m_dying)
                {
                    try { __instance.MaybeSpinBlades(__instance.AI_mode == AIModeType.CHARGE && __instance.AI_submode == AISubmodeType.ATTACK); }
                    catch (Exception ex) { CoopLog.Error("P5 blades", ex); }
                }
                return false;
            }
            if (CoopRobots.IsHost && !__instance.m_is_guide_bot) { CoopTargets.Push(__instance); HostAnimators.Keep(__instance); }
            return true;
        }
        static Exception Finalizer(Robot __instance, Exception __exception)
        {
            if (CoopRobots.IsHost) CoopTargets.Pop(__instance);
            return __exception;
        }
    }

    /// 0.6.18: robot animators are culled when the HOST's camera can't see the robot (prefab culling mode), so their state never advances.
    /// Claws only change AI state when the current animation finishes (ClawSetAnimationState / MaybePlayQueuedAnimation read
    /// normalizedTime): a claw near a joiner but out of the host's view stayed in "waking" for minutes and just turned to face him
    /// (16:51 run: claw id 3 in waking 16:54:35-16:57:17). The host animates every robot regardless of its own view.
    public static class HostAnimators
    {
        static readonly HashSet<int> s_done = new HashSet<int>();
        static int s_logs;
        public static void Keep(Robot r)
        {
            if (!s_done.Add(r.GetInstanceID())) return;
            var an = RobotJoinNet.f_anim != null ? RobotJoinNet.f_anim.GetValue(r) as Animator : null;
            if (an == null || an.cullingMode == AnimatorCullingMode.AlwaysAnimate) return;
            if (s_logs++ < 5) CoopLog.Write("RSYNC", "host: " + r.robot_type + " animator was " + an.cullingMode + "; now always animates (robots near joiners need it)");
            an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        public static void Reset() { s_done.Clear(); }
    }

    /// P6 (0.8.2): a robot hit is judged by the player who sees it. The joiner's own shots and splash reach this prefix
    /// locally (P21 widens the engine's server gate), get forwarded to the host, and never change local hp - the host owns
    /// hp and deaths and its state stream carries the result back. The host in turn stops taking its re-simulated copies of
    /// joiner shots as a damage source (every hit would land twice), EXCEPT the nova/devastator bomblets: Projectile.Explode
    /// spawns those only where Server.IsActive(), so they never exist on a joiner and stay host-judged.
    [HarmonyPatch(typeof(Robot), "ApplyDamage")]
    static class P6_HitsJudgedByWhoSeesThem
    {
        static bool Prefix(Robot __instance, DamageInfo di, ref bool __result)
        {
            if (CoopRobots.IsHost)
            {
                CoopRobots.HostRobotHits++; CoopTargets.NoteHit(__instance, di.owner);
                if (!RobotHostNet.ApplyingJoinerHit && IsJoinerShot(di)) { __result = false; return false; }
                return true;
            }
            if (!CoopRobots.IsPuppet(__instance)) return true;
            __instance.m_dmg_flash = Mathf.Min(1f, __instance.m_dmg_flash + 0.1f);
            if (IsMyShot(di) && !__instance.m_dying) RobotJoinNet.SendHit(__instance, di);
            __result = false;
            return false;
        }

        /// Other players' shots are drawn here too (msg 70); each player reports only their own.
        static bool IsMyShot(DamageInfo di)
        {
            var me = GameManager.m_player_ship;
            return me != null && di.owner != null && (di.owner == me.gameObject || di.owner.transform.IsChildOf(me.transform));
        }

        static bool IsJoinerShot(DamageInfo di)
        {
            if (di.weapon == ProjPrefab.missile_smart_mini || di.weapon == ProjPrefab.missile_devastator_mini) return false;
            if (di.owner == null) return false;
            var ship = di.owner.GetComponent<PlayerShip>() ?? di.owner.GetComponentInParent<PlayerShip>();
            return ship != null && !ship.isLocalPlayer;
        }
    }

    /// P21 (0.8.2): the engine applies projectile impact damage only on the server (NetworkManager.IsServer() around the
    /// SendMessage in ProcessCollision and OnTriggerEnter), so a joiner could never judge its own hits. Widen the gate to
    /// co-op joiners; every receiver the message can reach is already intercepted there: Robot -> P6 (forward to host),
    /// Destroyable -> W2 (forward to host), PlayerShip -> its own server gate + Combat.cs H1, SimpleShield and RobotDebris
    /// are purely cosmetic.
    [HarmonyPatch]
    static class P21_JoinerImpactsApplyDamage
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Projectile), "ProcessCollision");
            yield return AccessTools.Method(typeof(Projectile), "OnTriggerEnter");
        }

        static readonly MethodInfo m_is_server = AccessTools.Method(typeof(Overload.NetworkManager), "IsServer");
        static readonly MethodInfo m_widened = AccessTools.Method(typeof(P21_JoinerImpactsApplyDamage), nameof(ServerOrCoopJoiner));
        public static bool ServerOrCoopJoiner() { return Overload.NetworkManager.IsServer() || CoopRobots.IsJoiner; }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            int n = 0;
            foreach (var ins in instructions)
            {
                if (ins.opcode == OpCodes.Call && Equals(ins.operand, m_is_server))
                {
                    yield return new CodeInstruction(OpCodes.Call, m_widened) { labels = ins.labels, blocks = ins.blocks };
                    n++;
                    continue;
                }
                yield return ins;
            }
            CoopLog.Write("INIT", "joiner-judged hits: " + __originalMethod.Name + " " + n + " server gate(s) widened");
        }
    }

    /// P7: host broadcasts a robot's death as soon as it starts exploding.
    [HarmonyPatch(typeof(Robot), "StartExploding")]
    static class P7_HostDeath
    {
        static void Postfix(Robot __instance, DamageInfo di)
        {
            if (!CoopRobots.IsHost) return;
            ushort id;
            if (!CoopRobots.TryId(__instance, out id)) return;
            try
            {
                uint killer = 0;
                if (di.owner != null) { var p = di.owner.GetComponent<Player>(); if (p != null) killer = p.netId.Value; }
                RobotHostNet.SendDeath(__instance, id, killer, (int)di.weapon, false);
            }
            catch (Exception ex) { CoopLog.Error("P7", ex); }
        }
    }

    /// P8: ExplodeNow. Joiner: idempotent and suppresses local item drops. Host: broadcast the explosion.
    [HarmonyPatch(typeof(Robot), "ExplodeNow")]
    static class P8_ExplodeNow
    {
        static bool Prefix(Robot __instance)
        {
            if (!CoopRobots.IsJoiner) return true;
            if (!__instance.alive) return false;
            CoopRobots.InJoinerExplode = true;
            return true;
        }
        static void Postfix(Robot __instance)
        {
            if (CoopRobots.IsJoiner) { CoopRobots.InJoinerExplode = false; CoopRobots.LocallyDying.Remove(__instance.GetInstanceID()); return; }
            if (!CoopRobots.IsHost) return;
            ushort id;
            if (!CoopRobots.TryId(__instance, out id)) return;
            try
            {
                RobotHostNet.SendDeath(__instance, id, 0, 0, true); // no-op if StartExploding already sent it
                RobotHostNet.SendExplode(id, __instance.c_transform.position);
            }
            catch (Exception ex) { CoopLog.Error("P8", ex); }
        }
    }

    /// P9: on the joiner, drops come from the host as networked items; drop the local spew.
    [HarmonyPatch(typeof(Item), "Spew")]
    static class P9_NoJoinerDeathDrops
    {
        static bool Prefix()
        {
            if (CoopRobots.IsJoiner && CoopRobots.InJoinerExplode) { CoopRobots.SuppressedSpews++; return false; }
            return true;
        }
    }

    /// P10: host forwards every robot shot so joiners see it (and, since 0.8.2, judge its damage on their own ship - Combat.cs H1).
    [HarmonyPatch(typeof(ProjectileManager), "FireProjectileRobot")]
    static class P10_HostRobotFire
    {
        static void Postfix(Robot robot, ProjPrefab type, Vector3 pos, Quaternion rot, float strength, ProjTeam proj_team, WeaponUnlock upgrade_lvl, bool save_pos)
        {
            if (!CoopRobots.IsHost || robot == null || robot.m_dying) return;
            CoopRobots.HostRobotFires++;
            ushort id;
            if (!CoopRobots.TryId(robot, out id)) return;
            RobotHostNet.QueueFire(new RFire { id = id, proj = (int)type, team = (int)proj_team, upgrade = (int)upgrade_lvl, strength = strength, savePos = save_pos, pos = pos, rot = rot });
        }
    }

    /// P11: host simulates robots relevant to ANY player, not just the host ship.
    [HarmonyPatch(typeof(RobotManager), "RobotInRelevantSegment")]
    static class P11_RelevantToAnyPlayer
    {
        static void Postfix(Robot robot, ref bool __result)
        {
            if (__result || !CoopRobots.IsHost || robot == null) return;
            int seg = robot.m_current_segment;
            if (seg < 0) return;
            var vis = GameManager.m_level_data.m_segment_visibility;
            foreach (var p in Overload.NetworkManager.m_Players)
            {
                if (p == null || p.isLocalPlayer || p.c_player_ship == null || p.c_player_ship.c_moving_object == null) continue;
                int s = p.c_player_ship.c_moving_object.CurrentSegmentIndex;
                if (s >= 0 && vis[s, seg] > 0) { __result = true; return; }
            }
        }
    }

    /// P15-P18 (0.6.5): the host switches robots, items, doors and props on and off by what is visible from *its* ship
    /// (RobotManager.*InRelevantSegment use GameManager.m_player_ship.SegmentIndex), and only re-checks when *its* ship changes
    /// segment (UpdateChunkActivationDueToPlayerMovement). P11 already counted robots near joiners, but the check never re-ran while
    /// the host stayed in one segment (map open, dead, waiting): robots around a flying joiner stayed switched off on the host, so
    /// lurking claws never woke ("claws sometimes ignore players"). Items and props (destructible buttons) near a joiner but far from
    /// the host were off on the host too - items then never reached the joiner (README known issue "pickups don't always show up"),
    /// and a switched-off button can't be hit there. Count every player's view, and re-check when any player changes segment.
    public static class CoopRelevance
    {
        static readonly Dictionary<uint, int> s_last_seg = new Dictionary<uint, int>();
        static int s_logged;

        public static bool VisibleToAnotherPlayer(int seg)
        {
            if (seg < 0) return false;
            var vis = GameManager.m_level_data.m_segment_visibility;
            if (vis == null) return false;
            foreach (var p in Overload.NetworkManager.m_Players)
            {
                if (p == null || p.isLocalPlayer || p.c_player_ship == null || p.c_player_ship.c_moving_object == null || (bool)p.c_player_ship.m_dead) continue;
                int s = p.c_player_ship.c_moving_object.CurrentSegmentIndex;
                if (s >= 0 && vis[s, seg] > 0) return true;
            }
            return false;
        }

        /// True once when any other player's ship entered a new segment since the last check.
        public static bool AnotherPlayerMoved()
        {
            bool moved = false;
            foreach (var p in Overload.NetworkManager.m_Players)
            {
                if (p == null || p.isLocalPlayer || p.c_player_ship == null || p.c_player_ship.c_moving_object == null) continue;
                int s = p.c_player_ship.c_moving_object.CurrentSegmentIndex;
                int last; uint id = p.netId.Value;
                if (!s_last_seg.TryGetValue(id, out last) || last != s) { s_last_seg[id] = s; if (s >= 0) moved = true; }
            }
            if (moved && s_logged++ < 3) CoopLog.Write("RSYNC", "host: a joiner changed segment; re-checking which robots/items/doors/props are active");
            return moved;
        }
        public static void Reset() { s_last_seg.Clear(); }
    }

    [HarmonyPatch(typeof(RobotManager), "UpdateChunkActivationDueToPlayerMovement")]
    static class P15_RecheckWhenJoinerMoves
    {
        static void Postfix(ref bool __result)
        {
            if (!CoopRobots.IsHost) return;
            try { if (CoopRelevance.AnotherPlayerMoved()) __result = true; } catch (Exception ex) { CoopLog.Error("P15", ex); }
        }
    }

    [HarmonyPatch(typeof(RobotManager), "ItemInRelevantSegment")]
    static class P16_ItemsForAnyPlayer
    {
        static void Postfix(Item item, ref bool __result)
        {
            if (__result || !CoopRobots.IsHost || item == null) return;
            try { if (CoopRelevance.VisibleToAnotherPlayer(item.m_current_segment)) __result = true; } catch (Exception ex) { CoopLog.Error("P16", ex); }
        }
    }

    [HarmonyPatch(typeof(RobotManager), "DoorInRelevantSegment")]
    static class P17_DoorsForAnyPlayer
    {
        static void Postfix(DoorBase door, ref bool __result)
        {
            if (__result || !CoopRobots.IsHost || door == null) return;
            try { if (CoopRelevance.VisibleToAnotherPlayer(door.SegmentIndex)) __result = true; } catch (Exception ex) { CoopLog.Error("P17", ex); }
        }
    }

    [HarmonyPatch(typeof(RobotManager), "PropInRelevantSegment")]
    static class P18_PropsForAnyPlayer
    {
        static void Postfix(PropBase prop, ref bool __result)
        {
            if (__result || !CoopRobots.IsHost || prop == null) return;
            try { if (CoopRelevance.VisibleToAnotherPlayer(prop.SegmentIndex)) __result = true; } catch (Exception ex) { CoopLog.Error("P18", ex); }
        }
    }

    /// P19/P20 (0.6.5): waking sleeping robots with gunfire. ProjectileManager.FireProjectile sets the host's own
    /// m_player_projectile_fired for EVERY player projectile (also the host's copy of a joiner's shot); 0.25 s later RobotManager.Update
    /// wakes sleeping/lurking robots within 15 u of the HOST's ship (MaybeAwakenRobots). So a joiner firing next to sleeping claws woke
    /// nothing there (and could wake robots next to the host). A joiner's shot now wakes robots around that joiner's ship instead.
    public static class CoopAwaken
    {
        struct Pending { public Vector3 pos; public float at; }
        static readonly Dictionary<uint, Pending> s_pending = new Dictionary<uint, Pending>();
        static int s_logged;
        public static void Queue(PlayerShip ship)
        {
            Pending p;
            if (s_pending.TryGetValue(ship.c_player.netId.Value, out p)) { p.pos = ship.c_transform.position; s_pending[ship.c_player.netId.Value] = p; return; }
            s_pending[ship.c_player.netId.Value] = new Pending { pos = ship.c_transform.position, at = (float)GameplayManager.m_game_time + 0.25f };
        }
        public static void Tick()
        {
            if (s_pending.Count == 0) return;
            float now = GameplayManager.m_game_time;
            List<uint> done = null;
            foreach (var kv in s_pending)
                if (now >= kv.Value.at)
                {
                    RobotManager.MaybeAwakenRobots(kv.Value.pos);
                    if (s_logged++ < 5) CoopLog.Write("RSYNC", "host: joiner netId=" + kv.Key + " fired; waking sleeping robots near it (" + kv.Value.pos.ToString("F0") + ")");
                    (done ?? (done = new List<uint>())).Add(kv.Key);
                }
            if (done != null) foreach (var k in done) s_pending.Remove(k);
        }
    }

    [HarmonyPatch(typeof(ProjectileManager), "FireProjectile")]
    static class P19_JoinerShotsWakeTheirArea
    {
        struct St { public bool fired; public float ts; public bool valid; }
        static void Prefix(out St __state)
        {
            __state = default(St);
            if (!CoopRobots.IsHost || GameManager.m_local_player == null) return;
            __state.fired = GameManager.m_local_player.m_player_projectile_fired; __state.ts = GameManager.m_local_player.m_awaken_timestamp; __state.valid = true;
        }
        static void Postfix(GameObject owner, ProjTeam proj_team, ProjPrefab type, St __state)
        {
            if (!__state.valid || proj_team != ProjTeam.PLAYER || owner == null || type == ProjPrefab.proj_flare || type == ProjPrefab.proj_flare_sticky) return;
            try
            {
                var ship = owner.GetComponent<PlayerShip>() ?? owner.GetComponentInParent<PlayerShip>();
                if (ship == null || ship.isLocalPlayer) return;
                GameManager.m_local_player.m_player_projectile_fired = __state.fired;   // not the host's shot
                GameManager.m_local_player.m_awaken_timestamp = __state.ts;
                CoopAwaken.Queue(ship);
            }
            catch (Exception ex) { CoopLog.Error("P19", ex); }
        }
    }

    [HarmonyPatch(typeof(RobotManager), "Update")]
    static class P20_AwakenTick
    {
        static void Postfix() { if (!CoopRobots.IsHost) return; try { CoopAwaken.Tick(); } catch (Exception ex) { CoopLog.Error("P20", ex); } }
    }

    /// P14: per-frame network work. Host: send. Joiner: interpolate puppets.
    [HarmonyPatch(typeof(RobotManager), "Update")]
    static class P14_RobotNetTick
    {
        static void Postfix()
        {
            if (!CoopRobots.Active) return;
            try
            {
                if (CoopRobots.IsHost) RobotHostNet.Tick();
                else if (CoopRobots.IsJoiner) RobotJoinNet.Tick();
                CoopRobots.Report();
            }
            catch (Exception ex) { CoopLog.Error("P14", ex); }
        }
    }
}

namespace OlCoop.Robots
{
    /// 0.10.15: a boss puppet on a joiner is never switched off by the game's relevance culling (it is the one robot that must be seen),
    /// and every 5 s the joiner logs each boss's visibility state, so an invisible boss shows up in the log with its cause.
    public static class BossWatch
    {
        static readonly Dictionary<ushort, float> s_rx = new Dictionary<ushort, float>();
        static float s_next; static int s_lines, s_forced;
        public static void Rx(ushort id) { s_rx[id] = Time.realtimeSinceStartup; }
        public static void Reset() { s_rx.Clear(); s_lines = 0; s_lastLine.Clear(); }

        public static bool KeepOn(Robot r)
        {
            if (r == null || !r.m_is_boss || r.m_init_hidden || !r.alive || r.m_dying) return false;
            ushort id;
            if (!CoopRobots.TryId(r, out id)) return false;
            if (!r.gameObject.activeSelf)
            {
                r.gameObject.SetActive(true);
                if (s_forced++ < 20) CoopLog.Write("BOSS", "joiner: boss id=" + id + " " + r.robot_type + " was being switched off by the game's distance culling; kept on");
            }
            return true;
        }

        static readonly Dictionary<ushort, string> s_lastLine = new Dictionary<ushort, string>();
        public static void Tick()
        {
            if (Time.realtimeSinceStartup < s_next || s_lines >= 3000) return;
            s_next = Time.realtimeSinceStartup + 5f;
            foreach (var kv in CoopRobots.ById)
            {
                var r = kv.Value;
                if (r == null || !r.m_is_boss || !r.alive) continue;
                // 0.10.25: the 0.10.15 version stopped after 300 lines - on 12-25 that ran out 20 minutes before the boss fight. Now:
                // a line when anything changes, and every 5 s only while the boss is switched on; host logs its side too.
                string key = r.gameObject.activeSelf + "|" + r.m_init_hidden + "|" + r.AI_mode;
                string prev; bool changed = !s_lastLine.TryGetValue(kv.Key, out prev) || prev != key;
                s_lastLine[kv.Key] = key;
                if (!changed && !r.gameObject.activeInHierarchy) continue;
                if (CoopRobots.IsHost)
                {
                    CoopLog.Write("BOSS", "host: id=" + kv.Key + " " + r.robot_type + " active=" + r.gameObject.activeSelf + "/" + r.gameObject.activeInHierarchy +
                        " hidden=" + r.m_init_hidden + " hp=" + r.m_hp.ToString("F0") + " mode=" + r.AI_mode + " pos=" + r.c_transform.position.ToString("F0") + " (sent as " + (!r.m_init_hidden || r.gameObject.activeInHierarchy ? "revealed" : "hidden") + ")");
                    s_lines++; continue;
                }
                int on = 0, all = 0;
                foreach (var rend in r.gameObject.GetComponentsInChildren<Renderer>(true)) { if (rend is ParticleSystemRenderer) continue; all++; if (rend.enabled && rend.gameObject.activeInHierarchy) on++; }
                float rx; string age = s_rx.TryGetValue(kv.Key, out rx) ? (Time.realtimeSinceStartup - rx).ToString("F1") + " s ago" : "never";
                CoopLog.Write("BOSS", "joiner: id=" + kv.Key + " " + r.robot_type + " active=" + r.gameObject.activeSelf + "/" + r.gameObject.activeInHierarchy +
                    " hidden=" + r.m_init_hidden + " renderers " + on + "/" + all + " cloak=" + r.m_cloaked_robot + " mode=" + r.AI_mode +
                    " hostUpdate=" + age + " pos=" + r.c_transform.position.ToString("F0") + " seg=" + r.m_current_segment + (r.m_believed_valid_current_segment ? " (trusted)" : ""));
                s_lines++;
            }
        }
    }

    [HarmonyPatch(typeof(RobotManager), "ActivateRobot")]
    static class BW1_BossNotCulled
    {
        static bool Prefix(Robot cur_robot)
        {
            if (!CoopRobots.IsJoiner) return true;
            try { return !BossWatch.KeepOn(cur_robot); } catch (Exception ex) { CoopLog.Error("BW1", ex); return true; }
        }
    }

    [HarmonyPatch(typeof(GameManager), "Update")]
    static class BW2_Tick
    {
        static void Postfix() { try { BossWatch.Tick(); } catch (Exception ex) { CoopLog.Error("BW2", ex); } }
    }

    [HarmonyPatch(typeof(GameplayManager), "LoadLevel")]
    static class BW3_Reset
    {
        static void Prefix() { BossWatch.Reset(); }
    }
}
