using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OlCoop
{
    /// <summary>
    /// Mod identity and global switches. Loaded by olmod as Mod-olcoop.dll when the game
    /// is started with "olmod.exe -modded". Removing the DLL fully uninstalls the mod.
    /// </summary>
    public static class CoopConfig
    {
        /// <summary>Logging is read-only; it can be turned off with -coopnolog.</summary>
        public static bool LoggingEnabled = true;
        /// <summary>Seconds between periodic state dumps while a level is running.</summary>
        public static float DumpInterval = 5f;
        /// <summary>Joiner robot display: true = predicted to the host's present + ping (0.6.2), false = old 100 ms interpolation
        /// (-cooprobots interp). -cooprobotlead &lt;ms&gt; caps how far ahead robots are predicted (default 150).</summary>
        public static bool RobotPredict = true;
        public static float RobotLeadMax = 0.15f;

        /// <summary>-coophost: this instance hosts a co-op session (listens on Port).</summary>
        public static bool IsHost;
        /// <summary>-coopjoin &lt;ip&gt;: this instance joins the host at JoinIp:Port from the main menu.</summary>
        public static string JoinIp;
        /// <summary>-coopport &lt;n&gt; (default 7777).</summary>
        public static int Port = 7777;
        /// <summary>Joining a Steam friend's game: the host's Steam id. Set from the CO-OP screen or a Steam invite.</summary>
        public static ulong JoinSteamId;
        public static bool IsJoiner { get { return !string.IsNullOrEmpty(JoinIp) || JoinSteamId != 0; } }
        public static string JoinTarget { get { return JoinSteamId != 0 ? "steam:" + JoinSteamId : JoinIp + ":" + Port; } }

        // ---- 0.5.0: the role can be chosen in the game (CO-OP screen) instead of on the command line
        public static void SetHost()
        {
            JoinIp = null; JoinSteamId = 0; IsHost = true;
            CoopLog.Write("ROLE", "now HOST");
            // The game's server may already be running (it starts with the main menu in some flows); give it our handlers.
            if (Overload.Server.IsActive())
            {
                try { AccessTools.Method(typeof(Overload.Server), "RegisterHandlers").Invoke(null, null); CoopLog.Write("ROLE", "server already running; co-op handlers added"); }
                catch (Exception ex) { CoopLog.Error("SetHost RegisterHandlers", ex); }
            }
        }
        public static void SetJoinSteam(ulong hostId)
        {
            IsHost = false; JoinIp = null; JoinSteamId = hostId;
            OlCoop.Session.CoopClient.ResetForNewHost();
            CoopLog.Write("ROLE", "now JOINER of steam:" + hostId);
        }
        public static void SetJoinIp(string ip)
        {
            IsHost = false; JoinSteamId = 0; JoinIp = ip;
            OlCoop.Session.CoopClient.ResetForNewHost();
            CoopLog.Write("ROLE", "now JOINER of " + ip + ":" + Port);
        }
        public static void ClearRole()
        {
            CoopLog.Write("ROLE", "left co-op (was " + (IsHost ? "host" : IsJoiner ? "joiner of " + JoinTarget : "nothing") + ")");
            IsHost = false; JoinIp = null; JoinSteamId = 0;
        }
        /// <summary>True only when started with -coophost or -coopjoin. Every behaviour change is gated on this.</summary>
        public static bool Active { get { return IsHost || IsJoiner; } }

        static bool s_init;
        public static void EnsureInit()
        {
            if (s_init) return;
            s_init = true;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-coopnolog") LoggingEnabled = false;
                if (args[i] == "-coophost") IsHost = true;
                if (args[i] == "-coopjoin" && i + 1 < args.Length) JoinIp = args[i + 1];
                if (args[i] == "-coopport" && i + 1 < args.Length) int.TryParse(args[i + 1], out Port);
                if (args[i] == "-cooprobots" && i + 1 < args.Length) RobotPredict = args[i + 1].ToLowerInvariant() != "interp";
                if (args[i] == "-cooprobotlead" && i + 1 < args.Length)
                {
                    float ms;
                    if (float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ms))
                        RobotLeadMax = Mathf.Clamp(ms, 0f, 300f) / 1000f;
                }
                if (args[i] == "-coopdump" && i + 1 < args.Length)
                {
                    float f;
                    if (float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out f) && f > 0.2f)
                        DumpInterval = f;
                }
            }
            CoopLog.Open();
            OlCoop.Death.CoopSettings.Load();
            CoopLog.Write("INIT", CoopVersion.Full + " protocol=" + CoopVersion.Protocol +
                " game=" + typeof(Overload.GameManager).Assembly.GetName().Version +
                " logging=" + LoggingEnabled + " dumpInterval=" + DumpInterval +
                " robots=" + (RobotPredict ? "predict(max " + (int)(RobotLeadMax * 1000f) + " ms)" : "interp") +
                " coop=" + (IsHost ? "HOST" : IsJoiner ? "JOIN " + JoinTarget : "off (choose HOST or JOIN on the CO-OP screen)") + " port=" + Port);
            if (IsHost && IsJoiner) { CoopLog.Write("INIT", "both -coophost and -coopjoin given; acting as joiner only"); IsHost = false; }
            OlmodCheck.Run();
        }
    }

    /// <summary>
    /// 0.8.0: olcoop ships its own olmod 0.5.14 (Overload\olcoop\). Checks that the GameMod.dll actually loaded is that exact
    /// build (SHA1 of the official olmod-0.5.14.zip) and lists any other Mod-*.dll olmod loaded from the same folder.
    /// A mismatch is logged ("[INIT] olmod MISMATCH") and shown on the main menu and CO-OP screen. Never throws.
    /// </summary>
    public static class OlmodCheck
    {
        public const string KnownSha1 = "1071d138dc29d03a70fe282b2daf1f29563c963e"; // GameMod.dll from olmod-0.5.14.zip
        public static bool Mismatch;
        public static string Warning = "";

        public static void Run()
        {
            try
            {
                string path = null;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "GameMod") { try { path = a.Location; } catch { } break; }
                string dir = Environment.GetEnvironmentVariable("OLMODDIR");
                if (string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(dir)) path = Path.Combine(dir, "GameMod.dll");
                string sha = "unknown";
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    using (var h = System.Security.Cryptography.SHA1.Create())
                    using (var f = File.OpenRead(path))
                        sha = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
                string ours = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string others = "";
                if (!string.IsNullOrEmpty(ours))
                    foreach (string m in Directory.GetFiles(ours, "Mod-*.dll"))
                        if (!Path.GetFileName(m).Equals("Mod-olcoop.dll", StringComparison.OrdinalIgnoreCase)) others += " " + Path.GetFileName(m);
                bool bundled = !string.IsNullOrEmpty(ours) && Path.GetFileName(ours).Equals("olcoop", StringComparison.OrdinalIgnoreCase);
                Mismatch = sha != KnownSha1;
                CoopLog.Write("INIT", "olmod " + (Mismatch ? "MISMATCH" : "OK (bundled 0.5.14)") + " sha1=" + sha + " GameMod=" + path +
                    " OLMODDIR=" + dir + " folder=" + (bundled ? "olcoop (standalone)" : ours + " (NOT the standalone olcoop folder)") +
                    " otherMods=" + (others == "" ? "none" : others.Trim()));
                if (Mismatch) Warning = "WARNING: OLMOD IS NOT THE BUNDLED 0.5.14 - START THE GAME WITH THE OLCOOP SHORTCUT";
                else if (others != "") Warning = "WARNING: OTHER MODS LOADED:" + others.ToUpperInvariant();
            }
            catch (Exception ex) { CoopLog.Error("OlmodCheck", ex); }
        }
    }

    /// <summary>
    /// Writes to Overload\olcoop_logs\olcoop-YYYYMMDD-HHMMSS.log and mirrors to the Unity log
    /// (output_log.txt / Player.log) with an [olcoop] prefix. Never throws.
    /// </summary>
    public static class CoopLog
    {
        static StreamWriter s_writer;
        public static string FilePath;

        public static void Open()
        {
            if (!CoopConfig.LoggingEnabled || s_writer != null) return;
            try
            {
                string baseDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (string.IsNullOrEmpty(baseDir)) baseDir = ".";
                string dir = Path.Combine(baseDir, "olcoop_logs");
                Directory.CreateDirectory(dir);
                FilePath = Path.Combine(dir, "olcoop-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-pid" +
                    System.Diagnostics.Process.GetCurrentProcess().Id + ".log");
                s_writer = new StreamWriter(FilePath, false);
                s_writer.AutoFlush = true;
            }
            catch (Exception ex)
            {
                Debug.Log("[olcoop] could not open log file: " + ex.Message);
            }
        }

        public static int Lines;
        public static readonly System.Collections.Generic.Dictionary<string, int> TagCounts = new System.Collections.Generic.Dictionary<string, int>();

        public static void Write(string tag, string msg)
        {
            CoopConfig.EnsureInit();
            if (!CoopConfig.LoggingEnabled) return;
            try
            {
                // 0.10.29: counted for the [HITCH] stutter logger (each line is a disk write plus a Unity Debug.Log).
                Lines++; int c; TagCounts.TryGetValue(tag, out c); TagCounts[tag] = c + 1;
                string line = DateTime.Now.ToString("HH:mm:ss.fff") + " [" + tag + "] " + msg;
                if (s_writer != null) s_writer.WriteLine(line);
                Debug.Log("[olcoop] " + line);
            }
            catch { }
        }

        public static void Error(string where, Exception ex)
        {
            Write("ERROR", where + ": " + ex);
        }
    }

    /// <summary>Harmony entry point: olmod calls PatchAll on this assembly; this prefix runs our init once.</summary>
    [HarmonyPatch(typeof(Overload.GameManager), "Awake")]
    static class CoopInitPatch
    {
        static void Postfix()
        {
            try { CoopConfig.EnsureInit(); } catch (Exception ex) { Debug.Log("[olcoop] init failed: " + ex); }
        }
    }
}
