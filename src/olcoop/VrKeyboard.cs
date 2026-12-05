// 0.10.12-0.10.13 (user: "in VR there is no keyboard - you have to type on the physical keyboard. Add a virtual keyboard like the RoR2 mod:
// clicking into a text box (pilot name, IP address...) shows a keyboard in VR usable with a gamepad or keyboard").
// Every text field in the game reads typed characters from UnityEngine.Input.inputString: MenuManager.PilotNewUpdate (pilot name),
// MenuManager.ProcessInputField (password / code fields), and olcoop's JOIN BY IP and JOIN WITH PIN fields. Those reads now go through
// VrKeyboard.InputString(), which (1) notes that a field is listening this frame and (2) appends the keys pressed on the virtual keyboard.
// While a field listens in VR, the keyboard is drawn as a menu element (the headset shows menu elements) and menu up/down/left/right/
// select move over its keys instead of the menu. Physical typing keeps working. B / menu back is left to the menu (leave the screen).
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Overload;
using UnityEngine;

namespace OlCoop.UI
{
    public static class VrKeyboard
    {
        public static readonly UIElementType uiKeyboard = (UIElementType)127;
        static readonly string[][] Rows =
        {
            new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" },
            new[] { "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P" },
            new[] { "A", "S", "D", "F", "G", "H", "J", "K", "L", "-" },
            new[] { "Z", "X", "C", "V", "B", "N", "M", ".", ":", "_" },
            new[] { "SPACE", "BACKSPACE", "DONE" },
        };

        static int s_polled_frame = -100;
        static string s_pending = "";
        static int s_row = 1, s_col;
        static bool s_open;
        static bool s_closed_by_done;
        [ThreadStatic] public static bool Bypass;

        /// Replacement for Input.inputString in every text field.
        public static string InputString()
        {
            if (s_polled_frame != Time.frameCount - 1 && s_polled_frame != Time.frameCount && !s_open) { s_row = 1; s_col = 0; }
            s_polled_frame = Time.frameCount;
            string s = Input.inputString;
            if (s_pending.Length > 0) { s += s_pending; s_pending = ""; }
            return s;
        }

        public static bool Open { get { return s_open; } }
        static bool Listening { get { return Time.frameCount - s_polled_frame <= 2; } }

        public static void Tick()
        {
            bool vr = false;
            try { vr = GameplayManager.VRActive; } catch { }
            if (!Listening) s_closed_by_done = false;
            bool want = vr && Listening && !s_closed_by_done && GameManager.m_game_state == GameManager.GameState.MENU;
            if (want != s_open)
            {
                s_open = want;
                if (want) { CoopLog.Write("UI", "VR keyboard opened (menu " + MenuManager.m_menu_state + ")"); }
                else CoopLog.Write("UI", "VR keyboard closed" + (s_closed_by_done ? " (DONE)" : ""));
            }
            bool have = UIManager.TypeExists(uiKeyboard);
            if (s_open && !have) UIManager.CreateUIElement(UIManager.SCREEN_CENTER, 7002, uiKeyboard);
            else if (!s_open && have) UIManager.DestroyType(uiKeyboard, true);
            if (!s_open) return;

            Bypass = true;
            try
            {
                if (Controls.JustPressed(CCInput.MENU_UP)) Move(-1, 0);
                if (Controls.JustPressed(CCInput.MENU_DOWN)) Move(1, 0);
                if (Controls.JustPressed(CCInput.MENU_LEFT)) Move(0, -1);
                if (Controls.JustPressed(CCInput.MENU_RIGHT)) Move(0, 1);
                // physical Enter/Space already type through Input.inputString; don't also press the highlighted key
                bool physical = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space);
                if (Controls.JustPressed(CCInput.MENU_SELECT) && !physical) Press();
            }
            finally { Bypass = false; }
        }

        static void Move(int dr, int dc)
        {
            int oldLen = Rows[s_row].Length;
            s_row = (s_row + dr + Rows.Length) % Rows.Length;
            int len = Rows[s_row].Length;
            if (dr != 0) s_col = Mathf.Clamp(Mathf.RoundToInt((s_col + 0.5f) * len / oldLen - 0.5f), 0, len - 1);
            s_col = (s_col + dc + len) % len;
            SFXCueManager.PlayRawSoundEffect2D(SoundEffect.hud_notify_bot_died, 0.35f, 0.3f, 0f, false);
        }

        static void Press()
        {
            string k = Rows[s_row][s_col];
            if (k == "SPACE") s_pending += " ";
            else if (k == "BACKSPACE") s_pending += "\b";
            else if (k == "DONE")
            {
                s_pending += "\r";
                s_closed_by_done = true;
                MenuManager.PlaySelectSound();
                return;
            }
            else s_pending += k;
        }

        // 0.10.14 (user screenshots of 0.10.13: menu items drawn through the keyboard, the black panel only covered the middle).
        // The game draws all menu TEXT in a layer above its quads, so no panel can hide another element's text. While the keyboard
        // is open it is a full dialog instead: every other UI element is skipped (VK8), and the keyboard shows the field's name and the
        // text being typed. Frame sizes are full widths/heights (0.10.13 passed half sizes).
        static string s_preview_title = "", s_preview_text = "";
        static int s_preview_frame = -100;
        public static void SetPreview(string title, string text)
        {
            s_preview_title = title ?? ""; s_preview_text = text ?? ""; s_preview_frame = Time.frameCount;
        }

        public static void Draw(UIElement uie)
        {
            if (!s_open) return;
            const float keyW = 64f, keyH = 52f, keysTop = -20f;
            var centre = new Vector2(0f, 40f);
            Color fill = UIManager.m_col_black; fill.a = 1f;
            UIManager.DrawFrameFullCenter(centre, 5f, 5f, 760f, 470f, fill, 12);
            Color edge = UIManager.m_col_ub2; edge.a = 1f;
            UIManager.DrawFrameEmptyCenter(centre, 14f, 14f, 760f, 470f, edge, 8);

            bool havePreview = Time.frameCount - s_preview_frame <= 3;
            string title = havePreview && s_preview_title != "" ? s_preview_title.ToUpperInvariant() : "TYPE";
            UIManager.DrawStringAlignCenter(title, new Vector2(0f, -165f), 20f * 0.45f, WithA(UIManager.m_col_ui2, 1f), -1f);
            Color box = UIManager.m_col_ui2; box.a = 1f;
            UIManager.DrawFrameEmptyCenter(new Vector2(0f, -112f), 8f, 8f, 600f, 52f, box, 8);
            string text = havePreview ? s_preview_text : "";
            bool blink = ((int)(Time.realtimeSinceStartup * 2f) & 1) == 0;
            UIManager.DrawStringAlignCenter(text + (blink ? "_" : " "), new Vector2(0f, -112f), 20f * 0.7f, WithA(UIManager.m_col_hi5, 1f), -1f);

            for (int r = 0; r < Rows.Length; r++)
            {
                var row = Rows[r];
                bool wide = r == Rows.Length - 1;
                float w = wide ? keyW * 3.2f : keyW;
                float x0 = -(row.Length - 1) * w * 0.5f;
                for (int c = 0; c < row.Length; c++)
                {
                    bool sel = r == s_row && c == s_col;
                    var pos = new Vector2(x0 + c * w, keysTop + r * keyH);
                    Color kc = sel ? UIManager.m_col_hi5 : UIManager.m_col_ui1; kc.a = 1f;
                    UIManager.DrawFrameEmptyCenter(pos, 6f, 6f, w - 10f, keyH - 10f, WithA(sel ? UIManager.m_col_hi5 : UIManager.m_col_ub2, sel ? 1f : 0.6f), 8);
                    UIManager.DrawStringAlignCenter(row[c], pos, 20f * (wide ? 0.5f : 0.6f), kc, -1f);
                }
            }
            UIManager.DrawStringAlignCenter("D-PAD / STICK TO MOVE  -  SELECT TO TYPE  -  DONE TO FINISH  -  BACK TO LEAVE THE SCREEN", new Vector2(0f, keysTop + Rows.Length * keyH + 10f), 20f * 0.32f, WithA(UIManager.m_col_ui2, 1f), -1f);
        }
        static Color WithA(Color c, float a) { c.a = a; return c; }

        static readonly HashSet<CCInput> Captured = new HashSet<CCInput> { CCInput.MENU_UP, CCInput.MENU_DOWN, CCInput.MENU_LEFT, CCInput.MENU_RIGHT, CCInput.MENU_SELECT };
        /// While the keyboard is open, menu navigation keys drive the keyboard, not the menu behind it.
        public static bool Blocks(CCInput cc) { return s_open && !Bypass && Captured.Contains(cc); }
    }

    [HarmonyPatch(typeof(Controls), "JustPressed")]
    static class VK1_BlockMenuNavJust
    {
        static bool Prefix(CCInput cc_type, ref bool __result) { if (!VrKeyboard.Blocks(cc_type)) return true; __result = false; return false; }
    }

    /// 0.10.13 (user: the stick and D-pad still moved the menu): menus move with Controls.JustPressedMenuDirection/MenuDirection
    /// (UIManager.ControllerMenu), which read the input counters directly, not through JustPressed.
    [HarmonyPatch(typeof(Controls), "JustPressedMenuDirection")]
    static class VK6_BlockMenuDirectionJust
    {
        static bool Prefix(ref bool __result) { if (!VrKeyboard.Blocks(CCInput.MENU_UP)) return true; __result = false; return false; }
    }

    [HarmonyPatch(typeof(Controls), "MenuDirection")]
    static class VK7_BlockMenuDirection
    {
        static bool Prefix(ref Vector2 __result) { if (!VrKeyboard.Blocks(CCInput.MENU_UP)) return true; __result = Vector2.zero; return false; }
    }

    [HarmonyPatch(typeof(Controls), "IsPressed")]
    static class VK2_BlockMenuNavHeld
    {
        static bool Prefix(CCInput cc_type, ref bool __result) { if (!VrKeyboard.Blocks(cc_type)) return true; __result = false; return false; }
    }

    /// Stock text fields: Input.inputString -> VrKeyboard.InputString().
    [HarmonyPatch]
    static class VK3_StockFields
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(MenuManager), "PilotNewUpdate");
            yield return AccessTools.Method(typeof(MenuManager), "ProcessInputField");
        }
        static readonly MethodInfo m_orig = AccessTools.PropertyGetter(typeof(Input), "inputString");
        static readonly MethodInfo m_ours = AccessTools.Method(typeof(VrKeyboard), "InputString");
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code, MethodBase __originalMethod)
        {
            int n = 0;
            foreach (var ins in code)
            {
                if (ins.opcode == OpCodes.Call && Equals(ins.operand, m_orig)) { ins.operand = m_ours; n++; }
                yield return ins;
            }
            CoopLog.Write("INIT", "VR keyboard: " + __originalMethod.Name + " " + n + " text read(s) routed");
        }
    }

    [HarmonyPatch(typeof(GameManager), "Update")]
    static class VK4_Tick
    {
        static void Postfix() { try { VrKeyboard.Tick(); } catch (Exception ex) { CoopLog.Error("VK4", ex); } }
    }

    /// VK8: while the keyboard is open, no other UI element is drawn (their text would show through the keyboard).
    [HarmonyPatch(typeof(UIElement), "Draw")]
    static class VK8_KeyboardOnly
    {
        [HarmonyPriority(Priority.First)]
        static bool Prefix(UIElement __instance) { return !VrKeyboard.Open || __instance.m_type == VrKeyboard.uiKeyboard; }
    }

    /// Previews: what the field holds right now.
    [HarmonyPatch(typeof(MenuManager), "PilotNewUpdate")]
    static class VK9_PilotPreview
    {
        static readonly FieldInfo f_name = AccessTools.Field(typeof(MenuManager), "m_new_pilot_name");
        static void Postfix() { try { VrKeyboard.SetPreview("NEW PILOT NAME", f_name != null ? f_name.GetValue(null) as string : ""); } catch { } }
    }

    [HarmonyPatch(typeof(MenuManager), "ProcessInputField")]
    static class VK10_FieldPreview
    {
        static void Postfix(ref string s, string title, bool hide) { VrKeyboard.SetPreview(title, hide ? new string('*', (s ?? "").Length) : s); }
    }

    [HarmonyPatch(typeof(UIElement), "Draw")]
    static class VK5_Draw
    {
        static void Postfix(UIElement __instance)
        {
            if (__instance.m_type != VrKeyboard.uiKeyboard) return;
            try { VrKeyboard.Draw(__instance); } catch (Exception ex) { CoopLog.Error("VK5", ex); }
        }
    }
}
