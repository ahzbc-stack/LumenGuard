// 显示调节设置持久化与 GammaPal 旧配置导入
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace PaviseApp
{
    internal static class ScreenStore
    {
        public static string LegacyPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GammaPal", "settings.json");
            }
        }

        public static ScreenSettings Load(string path)
        {
            try
            {
                if (!File.Exists(path)) return new ScreenSettings();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var serializer = new DataContractJsonSerializer(typeof(ScreenSettings));
                    var settings = serializer.ReadObject(fs) as ScreenSettings;
                    if (settings == null) return new ScreenSettings();
                    settings.Normalize();
                    return settings;
                }
            }
            catch (Exception ex)
            {
                Logger.LogFailure("显示调节设置读取失败，已回退默认值", ex);
                return new ScreenSettings();
            }
        }

        public static bool Save(string path, ScreenSettings settings)
        {
            if (settings == null || string.IsNullOrEmpty(path)) return false;
            string tmp = path + ".tmp";
            try
            {
                settings.Normalize();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                byte[] bytes;
                using (var ms = new MemoryStream())
                {
                    var serializer = new DataContractJsonSerializer(typeof(ScreenSettings));
                    serializer.WriteObject(ms, settings);
                    bytes = ms.ToArray();
                }
                File.WriteAllBytes(tmp, bytes);
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null); }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else File.Move(tmp, path);
                return true;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                Logger.LogFailure("显示调节设置写入失败", ex);
                return false;
            }
        }

        public static ScreenSettings LoadOrImport(string path, string legacyPath, bool allowImport, out bool imported)
        {
            imported = false;
            if (File.Exists(path)) return Load(path);
            if (allowImport && !string.IsNullOrEmpty(legacyPath) && File.Exists(legacyPath))
            {
                try
                {
                    ScreenSettings migrated = ScreenLegacyImport.Import(File.ReadAllText(legacyPath, Encoding.UTF8));
                    if (migrated != null)
                    {
                        migrated.Normalize();
                        imported = true;
                        Logger.Log("已从 GammaPal 旧配置导入显示调节设置，共 " + migrated.Presets.Count + " 个预设");
                        return migrated;
                    }
                }
                catch (Exception ex) { Logger.LogFailure("GammaPal 旧配置导入失败", ex); }
            }
            return new ScreenSettings();
        }
    }

    internal static class ScreenLegacyImport
    {
        public static ScreenSettings Import(string json)
        {
            if (string.IsNullOrEmpty(json)) return new ScreenSettings();
            var root = ScreenMiniJson.Parse(json) as Dictionary<string, object>;
            if (root == null) return new ScreenSettings();
            var settings = new ScreenSettings();
            settings.ApplyOnStartup = ReadBool(root, "ApplyOnStartup", true);
            settings.RestoreOnExit = ReadBool(root, "RestoreOnExit", true);
            settings.LastAll = ReadAdjustment(Member(root, "LastAll"));

            object displays = Member(root, "Displays");
            var map = displays as Dictionary<string, object>;
            if (map != null)
            {
                foreach (KeyValuePair<string, object> kv in map)
                    settings.SetMonitor(kv.Key, ReadAdjustment(kv.Value));
            }
            else
            {
                var list = displays as List<object>;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var item = list[i] as Dictionary<string, object>;
                        if (item == null) continue;
                        string key = ReadString(item, "Key", null);
                        if (!string.IsNullOrEmpty(key)) settings.SetMonitor(key, ReadAdjustment(Member(item, "Value")));
                    }
                }
            }

            var presets = Member(root, "Presets") as List<object>;
            if (presets != null)
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    var item = presets[i] as Dictionary<string, object>;
                    if (item == null) continue;
                    var p = new ScreenPreset();
                    p.Name = ReadString(item, "Name", "预设 " + (i + 1));
                    p.Adjust = ReadAdjustment(Member(item, "Adjust"));
                    p.HotkeyModifiers = ReadUInt(item, "HotkeyModifiers", 0) & ScreenHotkeyMasks.Mask;
                    p.HotkeyKey = ReadUInt(item, "HotkeyKey", 0);
                    if (!ScreenHotkeyText.IsValid(p.HotkeyModifiers, p.HotkeyKey))
                    { p.HotkeyModifiers = 0; p.HotkeyKey = 0; }
                    settings.Presets.Add(p);
                }
            }
            settings.Normalize();
            return settings;
        }

        private static object Member(Dictionary<string, object> obj, string name)
        {
            object value;
            return obj != null && obj.TryGetValue(name, out value) ? value : null;
        }

        private static ScreenAdjustment ReadAdjustment(object token)
        {
            var a = new ScreenAdjustment();
            var obj = token as Dictionary<string, object>;
            if (obj == null) return a;
            a.Brightness = ReadInt(obj, "Brightness", 100);
            a.Contrast = ReadInt(obj, "Contrast", 100);
            a.GammaPercent = ReadInt(obj, "GammaPercent", 100);
            a.Red = ReadInt(obj, "Red", 100);
            a.Green = ReadInt(obj, "Green", 100);
            a.Blue = ReadInt(obj, "Blue", 100);
            a.Normalize();
            return a;
        }

        private static bool ReadBool(Dictionary<string, object> obj, string name, bool def)
        {
            object v = Member(obj, name);
            if (v is bool) return (bool)v;
            return def;
        }

        private static string ReadString(Dictionary<string, object> obj, string name, string def)
        {
            object v = Member(obj, name);
            return v is string ? (string)v : def;
        }

        private static int ReadInt(Dictionary<string, object> obj, string name, int def)
        {
            object v = Member(obj, name);
            if (v is double) return (int)Math.Round((double)v);
            if (v is long) return (int)(long)v;
            if (v is string)
            {
                int n;
                if (int.TryParse((string)v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
            }
            return def;
        }

        private static uint ReadUInt(Dictionary<string, object> obj, string name, uint def)
        {
            object v = Member(obj, name);
            if (v is double)
            {
                double d = (double)v;
                if (d < 0) return def;
                return (uint)Math.Round(d);
            }
            if (v is long) return (long)v < 0 ? def : (uint)(long)v;
            return def;
        }
    }

    /// <summary>读取 GammaPal 旧版 System.Text.Json 配置所需的轻量 JSON 解析器。</summary>
    internal static class ScreenMiniJson
    {
        public static object Parse(string json)
        {
            if (json == null) throw new FormatException("JSON 为空");
            int index = 0;
            SkipWs(json, ref index);
            object value = ParseValue(json, ref index);
            SkipWs(json, ref index);
            if (index != json.Length) throw new FormatException("JSON 末尾有多余内容");
            return value;
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        }

        private static object ParseValue(string s, ref int i)
        {
            if (i >= s.Length) throw new FormatException("JSON 意外结束");
            char c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (Match(s, i, "true")) { i += 4; return true; }
            if (Match(s, i, "false")) { i += 5; return false; }
            if (Match(s, i, "null")) { i += 4; return null; }
            if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(s, ref i);
            throw new FormatException("无法识别的 JSON 字符 " + c);
        }

        private static bool Match(string s, int i, string text)
        {
            return i + text.Length <= s.Length && string.CompareOrdinal(s, i, text, 0, text.Length) == 0;
        }

        private static Dictionary<string, object> ParseObject(string s, ref int i)
        {
            var obj = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            i++;
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return obj; }
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new FormatException("JSON 对象需要字符串键");
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("JSON 对象缺少冒号");
                i++;
                SkipWs(s, ref i);
                obj[key] = ParseValue(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return obj; }
                throw new FormatException("JSON 对象未正确结束");
            }
        }

        private static List<object> ParseArray(string s, ref int i)
        {
            var list = new List<object>();
            i++;
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return list; }
            while (true)
            {
                SkipWs(s, ref i);
                list.Add(ParseValue(s, ref i));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return list; }
                throw new FormatException("JSON 数组未正确结束");
            }
        }

        private static string ParseString(string s, ref int i)
        {
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("JSON 转义不完整");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("JSON Unicode 转义不完整");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException("不支持的 JSON 转义 \\" + e);
                }
            }
            throw new FormatException("JSON 字符串未结束");
        }

        private static object ParseNumber(string s, ref int i)
        {
            int start = i;
            if (s[i] == '-') i++;
            while (i < s.Length && char.IsDigit(s[i])) i++;
            if (i < s.Length && s[i] == '.') { i++; while (i < s.Length && char.IsDigit(s[i])) i++; }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                while (i < s.Length && char.IsDigit(s[i])) i++;
            }
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
