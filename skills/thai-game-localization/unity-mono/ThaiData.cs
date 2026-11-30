using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace XInvaderThai
{
    // th.json as written by tools/build.py. Every Thai string in it is already shaped (Private Use Area
    // glyphs from XInvaderThai-<build>.ttf) and has U+200B between words, so the plugin only copies text.
    internal static class ThaiData
    {
        private const string FileName = "th.json";

        private sealed class ThaiFile
        {
            public string build { get; set; }
            public Dictionary<string, JToken> bg { get; set; }
            public Dictionary<string, string> dlg { get; set; }
            public Dictionary<string, string> ui { get; set; }
            public Dictionary<string, string> unbake { get; set; }
            public string spike { get; set; }
        }

        private static ThaiFile _file;
        private static readonly Dictionary<char, string> Unbake = new Dictionary<char, string>();

        internal static string BuildId => _file?.build;

        // Set only for the rendering spike: every line without Thai shows this text instead of English.
        internal static string Spike => _file?.spike;

        internal static void Init()
        {
            string path = Path.Combine(Plugin.Dir, FileName);
            try
            {
                ThaiFile file = JsonConvert.DeserializeObject<ThaiFile>(TextFile.Read(path));
                if (file == null || string.IsNullOrEmpty(file.build))
                {
                    throw new FormatException("no build id");
                }
                file.bg = file.bg ?? new Dictionary<string, JToken>();
                file.dlg = file.dlg ?? new Dictionary<string, string>();
                file.ui = file.ui ?? new Dictionary<string, string>();
                foreach (KeyValuePair<string, string> entry in file.unbake ?? new Dictionary<string, string>())
                {
                    Unbake[(char)Convert.ToInt32(entry.Key, 16)] = entry.Value;
                }
                _file = file;
                Plugin.Info($"Thai: {file.bg.Count} database lines, {file.dlg.Count} dialogue lines, build {file.build}" +
                                   (file.spike != null ? " (spike)" : ""));
            }
            catch (Exception e)
            {
                _file = null;
                Plugin.Error($"Could not read {path}, Thai will show English: {e.Message}");
            }
        }

        internal static bool Loaded => _file != null;

        // Plain Thai for text drawn by legacy UnityEngine.UI.Text: PUA glyphs back to their characters, no U+200B.
        internal static string Plain(string text)
        {
            var sb = new StringBuilder(text.Length + 8);
            foreach (char c in text)
            {
                if (c == (char)0x200B)
                {
                    continue;
                }
                if (Unbake.TryGetValue(c, out string chars))
                {
                    sb.Append(chars);
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        internal static JToken Bg(string key)
        {
            if (_file != null && _file.bg.TryGetValue(key, out JToken value))
            {
                return value;
            }
            return null;
        }

        internal static string Dlg(string key)
        {
            if (_file != null && _file.dlg.TryGetValue(key, out string value))
            {
                return value;
            }
            return null;
        }

        internal static string Ui(string key)
        {
            if (_file != null && _file.ui.TryGetValue(key, out string value))
            {
                return value;
            }
            return null;
        }
    }
}
