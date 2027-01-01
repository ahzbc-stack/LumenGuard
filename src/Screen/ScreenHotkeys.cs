// 全局热键的合法性判断、文本格式和注册管理（集成自 GammaPal）
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PaviseApp
{
    internal static class ScreenHotkeyMasks
    {
        public const uint Alt = 0x0001;
        public const uint Control = 0x0002;
        public const uint Shift = 0x0004;
        public const uint Win = 0x0008;
        public const uint Mask = 0x000F;
    }

    internal static class ScreenHotkeyText
    {
        public static bool IsModifierKey(Keys key)
        {
            return key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey
                || key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu
                || key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey
                || key == Keys.LWin || key == Keys.RWin;
        }

        public static bool IsValid(uint modifiers, uint virtualKey)
        {
            if (virtualKey == 0 || virtualKey > 0xFE) return false;
            if (virtualKey <= 0x06) return false;
            if (virtualKey == 0x10 || virtualKey == 0x11 || virtualKey == 0x12
                || virtualKey == 0x5B || virtualKey == 0x5C || virtualKey == 0x5D) return false;
            return true;
        }

        public static string Format(uint modifiers, uint virtualKey)
        {
            if (virtualKey == 0) return "";
            var parts = new List<string>();
            if ((modifiers & ScreenHotkeyMasks.Control) != 0) parts.Add("Ctrl");
            if ((modifiers & ScreenHotkeyMasks.Alt) != 0) parts.Add("Alt");
            if ((modifiers & ScreenHotkeyMasks.Shift) != 0) parts.Add("Shift");
            if ((modifiers & ScreenHotkeyMasks.Win) != 0) parts.Add("Win");
            parts.Add(KeyName(virtualKey));
            return string.Join("+", parts.ToArray());
        }

        public static string KeyName(uint vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x70 + 1);
            if (vk >= 0x60 && vk <= 0x69) return "Num" + (vk - 0x60);
            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x14: return "CapsLock";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2C: return "PrintScreen";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x6A: return "Num*";
                case 0x6B: return "Num+";
                case 0x6D: return "Num-";
                case 0x6E: return "Num.";
                case 0x6F: return "Num/";
                case 0x90: return "NumLock";
                case 0x91: return "ScrollLock";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
                case 0xE2: return "Oem102";
                default: return "Key 0x" + vk.ToString("X2");
            }
        }
    }

    internal sealed class ScreenHotkeys : IDisposable
    {
        public const int PresetHotkeyBase = 0x2300;
        public const int HotkeyBrightUp = 0x2400;
        public const int HotkeyBrightDown = 0x2401;
        private const int HotkeyProbeId = 0x7FF0;

        private sealed class MessageWindow : NativeWindow
        {
            private readonly ScreenHotkeys owner;
            public MessageWindow(ScreenHotkeys owner)
            {
                this.owner = owner;
                var cp = new CreateParams();
                cp.Caption = "LumenGuardScreenHotkeys";
                CreateHandle(cp);
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == ScreenNative.WM_HOTKEY)
                {
                    owner.Dispatch(m.WParam.ToInt32());
                    return;
                }
                base.WndProc(ref m);
            }
        }

        private readonly MessageWindow window;
        private readonly List<int> registered = new List<int>();
        private Action<int> handler;
        private bool disposed;

        public ScreenHotkeys()
        {
            window = new MessageWindow(this);
        }

        public IntPtr Handle { get { return window.Handle; } }

        public bool IsRegistered(int id) { return registered.Contains(id); }

        public void RegisterAll(IList<ScreenPreset> presets, Action<int> onHotkey)
        {
            handler = onHotkey;
            UnregisterAll();
            if (disposed || window.Handle == IntPtr.Zero || presets == null) return;
            var used = new HashSet<long>();
            for (int i = 0; i < presets.Count; i++)
            {
                ScreenPreset p = presets[i];
                if (p == null || p.HotkeyKey == 0) continue;
                if (!ScreenHotkeyText.IsValid(p.HotkeyModifiers, p.HotkeyKey)) continue;
                uint mods = p.HotkeyModifiers & ScreenHotkeyMasks.Mask;
                long key = ((long)mods << 32) | p.HotkeyKey;
                if (!used.Add(key)) continue;
                int id = PresetHotkeyBase + i;
                if (ScreenNative.RegisterHotKey(window.Handle, id, mods | ScreenNative.MOD_NOREPEAT, p.HotkeyKey))
                    registered.Add(id);
            }
            RegisterBuiltin(HotkeyBrightUp, 0x26, used);
            RegisterBuiltin(HotkeyBrightDown, 0x28, used);
        }

        private void RegisterBuiltin(int id, uint vk, HashSet<long> used)
        {
            uint mods = ScreenNative.MOD_CONTROL | ScreenNative.MOD_ALT;
            long key = ((long)mods << 32) | vk;
            if (used.Contains(key)) return;
            if (ScreenNative.RegisterHotKey(window.Handle, id, mods | ScreenNative.MOD_NOREPEAT, vk))
                registered.Add(id);
        }

        public void UnregisterAll()
        {
            if (window.Handle != IntPtr.Zero)
            {
                for (int i = 0; i < registered.Count; i++)
                    ScreenNative.UnregisterHotKey(window.Handle, registered[i]);
            }
            registered.Clear();
        }

        public bool Probe(uint modifiers, uint virtualKey, out int error)
        {
            error = 0;
            if (disposed || window.Handle == IntPtr.Zero) { error = 6; return false; }
            uint mods = modifiers & ScreenHotkeyMasks.Mask;
            if (ScreenNative.RegisterHotKey(window.Handle, HotkeyProbeId, mods | ScreenNative.MOD_NOREPEAT, virtualKey))
            {
                ScreenNative.UnregisterHotKey(window.Handle, HotkeyProbeId);
                return true;
            }
            error = Marshal.GetLastWin32Error();
            return false;
        }

        private void Dispatch(int id)
        {
            Action<int> h = handler;
            if (h != null) h(id);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            UnregisterAll();
            handler = null;
            try { window.DestroyHandle(); } catch { }
        }
    }
}
