using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

public sealed class HelperConfig {
  public bool CapsSwitchEnabled = true;
  public int CapsHoldMs = 500;
  public bool EmojiEnabled = true;
  public uint EmojiHotkeyModifiers = 3; // 1=Alt, 2=Ctrl, 4=Shift
  public uint EmojiHotkeyKey = 0x45;    // 'E'
  public string EmojiSet = "noto";      // noto | fluent3d | twemoji | system

  public static string ConfigDir {
    get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PIME", "mcbopomofo"); }
  }
  public static string FilePath {
    get { return Path.Combine(ConfigDir, "helpers.json"); }
  }
  public static string PacksRoot {
    get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bopo-mac-fo", "EmojiPacks"); }
  }

  public static HelperConfig Load() {
    var cfg = new HelperConfig();
    try {
      string path = FilePath;
      if (!File.Exists(path)) return cfg;
      string json = File.ReadAllText(path, Encoding.UTF8);
      cfg.CapsSwitchEnabled = ReadBool(json, "capsSwitchEnabled", cfg.CapsSwitchEnabled);
      cfg.CapsHoldMs = Clamp(ReadInt(json, "capsHoldMs", cfg.CapsHoldMs), 200, 1200);
      cfg.EmojiEnabled = ReadBool(json, "emojiEnabled", cfg.EmojiEnabled);
      cfg.EmojiHotkeyModifiers = (uint)Clamp(ReadInt(json, "emojiHotkeyModifiers", (int)cfg.EmojiHotkeyModifiers), 1, 7);
      cfg.EmojiHotkeyKey = (uint)Clamp(ReadInt(json, "emojiHotkeyKey", (int)cfg.EmojiHotkeyKey), 0x08, 0xFF);
      string set = ReadStr(json, "emojiSet", cfg.EmojiSet);
      if (set == "noto" || set == "fluent3d" || set == "twemoji" || set == "system") cfg.EmojiSet = set;
    } catch { }
    return cfg;
  }

  public void Save() {
    Directory.CreateDirectory(ConfigDir);
    var sb = new StringBuilder();
    sb.AppendLine("{");
    sb.AppendLine("  \"capsSwitchEnabled\": " + (CapsSwitchEnabled ? "true" : "false") + ",");
    sb.AppendLine("  \"capsHoldMs\": " + Clamp(CapsHoldMs, 200, 1200) + ",");
    sb.AppendLine("  \"emojiEnabled\": " + (EmojiEnabled ? "true" : "false") + ",");
    sb.AppendLine("  \"emojiHotkeyModifiers\": " + EmojiHotkeyModifiers + ",");
    sb.AppendLine("  \"emojiHotkeyKey\": " + EmojiHotkeyKey + ",");
    sb.AppendLine("  \"emojiSet\": \"" + EmojiSet + "\"");
    sb.AppendLine("}");
    File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
  }

  public static string FormatHotkey(uint modifiers, uint key) {
    var sb = new StringBuilder();
    if ((modifiers & 2) != 0) sb.Append("Ctrl + ");
    if ((modifiers & 1) != 0) sb.Append("Alt + ");
    if ((modifiers & 4) != 0) sb.Append("Shift + ");
    sb.Append(((System.Windows.Forms.Keys)key).ToString());
    return sb.ToString();
  }

  static int Clamp(int val, int min, int max) { return val < min ? min : (val > max ? max : val); }
  static bool ReadBool(string json, string key, bool def) {
    var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
    return m.Success ? m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase) : def;
  }
  static int ReadInt(string json, string key, int def) {
    var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?\\d+)");
    int v; return m.Success && int.TryParse(m.Groups[1].Value, out v) ? v : def;
  }
  static string ReadStr(string json, string key, string def) {
    var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
    return m.Success ? m.Groups[1].Value : def;
  }
}
