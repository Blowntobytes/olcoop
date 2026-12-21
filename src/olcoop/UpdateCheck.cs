using System;
using System.Collections;
using System.Text.RegularExpressions;
using HarmonyLib;
using Overload;
using UnityEngine;
using UnityEngine.Networking;
using Version = System.Version;

namespace OlCoop.Session
{
    /// 0.10.21 (user: "check for update on launch ... much as olmod does"). Same approach as olmod's VersionHandling:
    /// on GameplayManager.Initialize, a coroutine GETs the GitHub releases list (10 s timeout), takes the newest non-draft release's
    /// tag_name, pulls the x.y.z number out of it and compares with ours. If GitHub has a newer one, the main menu shows
    /// "OLCOOP UPDATE AVAILABLE" and a "GET OLCOOP x.y.z" button that opens the releases page in the browser. Nothing is downloaded
    /// or installed automatically. Any failure (offline, rate limit) is logged and nothing is shown.
    public static class UpdateCheck
    {
        public const string ApiUrl = "https://api.github.com/repos/Blowntobytes/olcoop/releases";
        public const string PageUrl = "https://github.com/Blowntobytes/olcoop/releases";
        public const int ButtonId = 41;
        public static Version Running, Latest;
        public static string LatestTag;
        static bool s_started;

        public static bool Available { get { return Running != null && Latest != null && Latest > Running; } }

        static Version Parse(string s)
        {
            var m = Regex.Match(s ?? "", @"\d+\.\d+\.\d+");
            return m.Success ? new Version(m.Value) : null;
        }

        public static void Start()
        {
            if (s_started || GameManager.m_gm == null) return;
            s_started = true;
            Running = Parse(CoopVersion.Full);
            GameManager.m_gm.StartCoroutine(Request());
        }

        static IEnumerator Request()
        {
            var req = UnityWebRequest.Get(ApiUrl);
            req.timeout = 10;
            yield return req.SendWebRequest();
            try
            {
                if (req.isNetworkError || req.isHttpError) { CoopLog.Write("UPDATE", "update check failed: " + req.error); yield break; }
                var arr = Newtonsoft.Json.Linq.JArray.Parse(req.downloadHandler.text);
                foreach (var r in arr)
                {
                    if ((bool?)r["draft"] == true) continue;
                    LatestTag = (string)r["tag_name"];
                    Latest = Parse(LatestTag);
                    break;
                }
                CoopLog.Write("UPDATE", "running " + Running + ", newest on GitHub " + (LatestTag ?? "none") + (Available ? " - UPDATE AVAILABLE (shown on the main menu)" : " - up to date"));
            }
            catch (Exception ex) { CoopLog.Write("UPDATE", "update check: could not read GitHub's answer: " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(GameplayManager), "Initialize")]
    static class UC1_Start { static void Postfix() { try { UpdateCheck.Start(); } catch (Exception ex) { CoopLog.Error("UC1", ex); } } }

    [HarmonyPatch(typeof(UIElement), "DrawMainMenu")]
    static class UC2_Draw
    {
        static void Postfix(UIElement __instance)
        {
            try
            {
                if (!UpdateCheck.Available) return;
                // Right side, under olmod's own two lines (olmod uses y -125 / -105 and its button at y 279).
                __instance.DrawStringSmall("OLCOOP UPDATE AVAILABLE", new Vector2(UIManager.UI_RIGHT - 10f, -85f), 0.35f, StringOffset.RIGHT, UIManager.m_col_ui1, 0.5f, -1f);
                __instance.SelectAndDrawHalfItem("GET OLCOOP " + UpdateCheck.Latest, new Vector2(UIManager.UI_RIGHT - 140f, 225f), UpdateCheck.ButtonId, false);
            }
            catch (Exception ex) { CoopLog.Error("UC2", ex); }
        }
    }

    [HarmonyPatch(typeof(MenuManager), "MainMenuUpdate")]
    static class UC3_Select
    {
        static void Postfix()
        {
            if (MenuManager.m_menu_sub_state != MenuSubState.ACTIVE || !UpdateCheck.Available) return;
            if (UIManager.m_menu_selection == UpdateCheck.ButtonId && UIManager.PushedSelect(-1))
            {
                CoopLog.Write("UPDATE", "opening " + UpdateCheck.PageUrl);
                Application.OpenURL(UpdateCheck.PageUrl);
                MenuManager.PlayCycleSound(1f, 1f);
            }
        }
    }
}

namespace OlCoop.Session
{
    /// 0.10.22 (user: "olmod update notifications need to be hidden since obviously it would break my build"). olcoop ships its own
    /// olmod copy; a player updating it by hand would break olcoop. olmod (GameMod.VersionHandling.OlmodVersion) stores GitHub's
    /// newest olmod version through the LatestKnownVersion setter, and its main-menu notice + "GET OLMOD" button only draw when
    /// running < latest. We discard every value written there, so latest stays null and the notice never shows. olmod's own
    /// startup (Setup, running version) is untouched.
    [HarmonyPatch]
    static class UC4_HideOlmodUpdate
    {
        public const string OlmodTarget = "GameMod.VersionHandling.OlmodVersion:set_LatestKnownVersion";
        static int s_logged;
        static bool Prepare() { return TargetMethod() != null; }
        static System.Reflection.MethodBase TargetMethod()
        {
            var t = AccessTools.TypeByName("GameMod.VersionHandling.OlmodVersion");
            return t == null ? null : AccessTools.PropertySetter(t, "LatestKnownVersion");
        }
        static void Prefix(ref System.Version value)
        {
            if (value != null && s_logged++ < 3) CoopLog.Write("UPDATE", "olmod reports olmod " + value + " on GitHub; olmod's update notice hidden (olcoop ships its own olmod - don't update it by hand)");
            value = null;
        }
    }
}
