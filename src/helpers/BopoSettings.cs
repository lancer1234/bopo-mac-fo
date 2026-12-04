using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

public sealed class BopoSettings : Form {
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

  readonly CheckBox chkCaps = new CheckBox();
  readonly TrackBar trkHold = new TrackBar();
  readonly Label lblHoldVal = new Label();
  readonly CheckBox chkShift = new CheckBox();
  readonly CheckBox chkEmoji = new CheckBox();
  readonly TextBox txtHotkey = new TextBox();
  readonly ComboBox cmbLayout = new ComboBox();
  readonly ComboBox cmbSelectPhrase = new ComboBox();
  readonly NumericUpDown numFontSize = new NumericUpDown();
  readonly CheckBox chkHalfPunct = new CheckBox();
  readonly CheckBox chkEscClear = new CheckBox();
  readonly CheckBox chkBeep = new CheckBox();
  readonly Label lblStatus = new Label();

  uint hkMods = 3, hkKey = 0x45;
  bool capturingHotkey;

  static readonly string[] LayoutKeys = { "standard", "eten", "eten26", "hsu", "ibm", "ginyieh" };
  static readonly string[] LayoutLabels = { "標準（大千）", "倚天 41 鍵", "倚天 26 鍵", "許氏鍵盤", "IBM 鍵盤", "精業鍵盤" };
  static readonly string[] PhraseKeys = { "before_cursor", "after_cursor" };
  static readonly string[] PhraseLabels = { "在字後選字（Mac 習慣）", "在字前選字" };

  static string PimeConfigPath {
    get { return Path.Combine(HelperConfig.ConfigDir, "config.json"); }
  }

  public BopoSettings() {
    Text = "ㄅㄆMac ㄈ · 輸入法設定";
    ClientSize = new Size(480, 560);
    StartPosition = FormStartPosition.CenterScreen;
    FormBorderStyle = FormBorderStyle.FixedDialog;
    MaximizeBox = false;
    BackColor = Color.FromArgb(36, 36, 40);
    ForeColor = Color.FromArgb(238, 238, 242);
    Font = new Font("Microsoft JhengHei UI", 9.5f);

    var title = new Label { Text = "ㄅㄆMac ㄈ 設定", Font = new Font("Microsoft JhengHei UI", 16f, FontStyle.Bold), Location = new Point(24, 18), AutoSize = true };
    Controls.Add(title);

    int y = 62;
    AddSection("按鍵與快捷鍵", 24, ref y);

    chkCaps.Text = "啟用 CapsLock 短按切中英 / 長按切大寫";
    chkCaps.SetBounds(28, y, 420, 24);
    chkCaps.CheckedChanged += delegate { trkHold.Enabled = chkCaps.Checked; };
    Controls.Add(chkCaps); y += 30;

    var lblHold = new Label { Text = "CapsLock 長按門檻：", Location = new Point(46, y + 4), AutoSize = true, ForeColor = Color.FromArgb(190, 190, 200) };
    Controls.Add(lblHold);
    trkHold.SetBounds(190, y, 180, 28);
    trkHold.Minimum = 250; trkHold.Maximum = 800; trkHold.TickFrequency = 50; trkHold.SmallChange = 25; trkHold.LargeChange = 50;
    trkHold.BackColor = BackColor;
    trkHold.ValueChanged += delegate { lblHoldVal.Text = trkHold.Value + " ms"; };
    Controls.Add(trkHold);
    lblHoldVal.SetBounds(380, y + 4, 70, 22);
    Controls.Add(lblHoldVal); y += 36;

    chkShift.Text = "允許單按 Shift 鍵切換中英文（小麥內建）";
    chkShift.SetBounds(28, y, 420, 24);
    Controls.Add(chkShift); y += 30;

    chkEmoji.Text = "啟用 Emoji 浮動面板快捷鍵：";
    chkEmoji.SetBounds(28, y, 220, 24);
    chkEmoji.CheckedChanged += delegate { txtHotkey.Enabled = chkEmoji.Checked; };
    Controls.Add(chkEmoji);

    txtHotkey.SetBounds(254, y, 196, 24);
    txtHotkey.ReadOnly = true;
    txtHotkey.BackColor = Color.FromArgb(53, 53, 60);
    txtHotkey.ForeColor = Color.White;
    txtHotkey.BorderStyle = BorderStyle.FixedSingle;
    txtHotkey.TextAlign = HorizontalAlignment.Center;
    txtHotkey.Cursor = Cursors.Hand;
    txtHotkey.Enter += delegate { capturingHotkey = true; txtHotkey.Text = "請按下組合鍵（例如 Ctrl+Alt+E）"; };
    txtHotkey.Leave += delegate { capturingHotkey = false; txtHotkey.Text = HelperConfig.FormatHotkey(hkMods, hkKey); };
    txtHotkey.KeyDown += OnHotkeyKeyDown;
    Controls.Add(txtHotkey); y += 40;

    AddSection("注音與選字", 24, ref y);

    AddLabel("鍵盤排列：", 28, y + 3);
    cmbLayout.SetBounds(170, y, 280, 26);
    cmbLayout.DropDownStyle = ComboBoxStyle.DropDownList;
    cmbLayout.BackColor = Color.FromArgb(53, 53, 60); cmbLayout.ForeColor = Color.White;
    cmbLayout.Items.AddRange(LayoutLabels);
    Controls.Add(cmbLayout); y += 34;

    AddLabel("選字游標位置：", 28, y + 3);
    cmbSelectPhrase.SetBounds(170, y, 280, 26);
    cmbSelectPhrase.DropDownStyle = ComboBoxStyle.DropDownList;
    cmbSelectPhrase.BackColor = Color.FromArgb(53, 53, 60); cmbSelectPhrase.ForeColor = Color.White;
    cmbSelectPhrase.Items.AddRange(PhraseLabels);
    Controls.Add(cmbSelectPhrase); y += 34;

    AddLabel("候選字體大小：", 28, y + 3);
    numFontSize.SetBounds(170, y, 90, 26);
    numFontSize.Minimum = 9; numFontSize.Maximum = 24;
    numFontSize.BackColor = Color.FromArgb(53, 53, 60); numFontSize.ForeColor = Color.White;
    Controls.Add(numFontSize); y += 40;

    AddSection("輸入輔助", 24, ref y);

    chkHalfPunct.Text = "預設使用半形標點符號";
    chkHalfPunct.SetBounds(28, y, 420, 24);
    Controls.Add(chkHalfPunct); y += 28;

    chkEscClear.Text = "按 Esc 一次清空整個組字區";
    chkEscClear.SetBounds(28, y, 420, 24);
    Controls.Add(chkEscClear); y += 28;

    chkBeep.Text = "輸入錯誤時發出系統提示音";
    chkBeep.SetBounds(28, y, 420, 24);
    Controls.Add(chkBeep); y += 36;

    lblStatus.SetBounds(24, y, 430, 22);
    lblStatus.ForeColor = Color.FromArgb(140, 210, 160);
    Controls.Add(lblStatus);

    int btnY = 508;
    var btnReset = MakeButton("恢復預設", 24, btnY, 100, Color.FromArgb(58, 58, 66));
    btnReset.Click += delegate { ResetDefaults(); };
    Controls.Add(btnReset);

    var btnCancel = MakeButton("取消", 248, btnY, 92, Color.FromArgb(58, 58, 66));
    btnCancel.Click += delegate { Close(); };
    Controls.Add(btnCancel);

    var btnSave = MakeButton("儲存並套用", 350, btnY, 106, Color.FromArgb(0, 102, 226));
    btnSave.Click += delegate { SaveAll(); };
    Controls.Add(btnSave);

    LoadAll();
  }

  void AddSection(string text, int x, ref int y) {
    var lbl = new Label { Text = text, Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold), ForeColor = Color.FromArgb(130, 175, 255), Location = new Point(x, y), AutoSize = true };
    Controls.Add(lbl);
    y += 26;
  }

  void AddLabel(string text, int x, int y) {
    Controls.Add(new Label { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = Color.FromArgb(205, 205, 214) });
  }

  static Button MakeButton(string text, int x, int y, int w, Color bg) {
    var b = new Button { Text = text, Bounds = new Rectangle(x, y, w, 34), FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White };
    b.FlatAppearance.BorderSize = 0;
    return b;
  }

  void OnHotkeyKeyDown(object sender, KeyEventArgs e) {
    if (!capturingHotkey) return;
    e.SuppressKeyPress = true;
    e.Handled = true;
    if (e.KeyCode == Keys.Escape) {
      capturingHotkey = false;
      txtHotkey.Text = HelperConfig.FormatHotkey(hkMods, hkKey);
      lblStatus.Focus();
      return;
    }
    if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu ||
        e.KeyCode == Keys.LControlKey || e.KeyCode == Keys.RControlKey ||
        e.KeyCode == Keys.LShiftKey || e.KeyCode == Keys.RShiftKey ||
        e.KeyCode == Keys.LMenu || e.KeyCode == Keys.RMenu ||
        e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin) return;
    uint mods = 0;
    if (e.Alt) mods |= 1;
    if (e.Control) mods |= 2;
    if (e.Shift) mods |= 4;
    if (mods == 0) {
      lblStatus.ForeColor = Color.Orange;
      lblStatus.Text = "請至少搭配 Ctrl、Alt 或 Shift 使用。";
      return;
    }
    hkMods = mods;
    hkKey = (uint)e.KeyCode;
    capturingHotkey = false;
    txtHotkey.Text = HelperConfig.FormatHotkey(hkMods, hkKey);
    lblStatus.ForeColor = Color.FromArgb(140, 210, 160);
    lblStatus.Text = "已錄製快捷鍵：" + txtHotkey.Text;
    lblStatus.Focus();
  }

  void LoadAll() {
    var h = HelperConfig.Load();
    chkCaps.Checked = h.CapsSwitchEnabled;
    trkHold.Value = Math.Max(trkHold.Minimum, Math.Min(trkHold.Maximum, h.CapsHoldMs));
    lblHoldVal.Text = trkHold.Value + " ms";
    trkHold.Enabled = chkCaps.Checked;
    chkEmoji.Checked = h.EmojiEnabled;
    hkMods = h.EmojiHotkeyModifiers;
    hkKey = h.EmojiHotkeyKey;
    txtHotkey.Text = HelperConfig.FormatHotkey(hkMods, hkKey);
    txtHotkey.Enabled = chkEmoji.Checked;

    string json = File.Exists(PimeConfigPath) ? File.ReadAllText(PimeConfigPath, Encoding.UTF8) : "{}";
    string layout = ReadJsonStr(json, "layout", "standard");
    int lIdx = Array.IndexOf(LayoutKeys, layout);
    cmbLayout.SelectedIndex = lIdx >= 0 ? lIdx : 0;

    string phrase = ReadJsonStr(json, "select_phrase", "before_cursor");
    int pIdx = Array.IndexOf(PhraseKeys, phrase);
    cmbSelectPhrase.SelectedIndex = pIdx >= 0 ? pIdx : 0;

    int fontSize = ReadJsonInt(json, "candidate_font_size", 11);
    numFontSize.Value = Math.Max(9, Math.Min(24, fontSize));

    chkShift.Checked = ReadJsonBool(json, "shift_key_toggle_alphabet_mode", false);
    chkHalfPunct.Checked = ReadJsonBool(json, "half_width_punctuation", false);
    chkEscClear.Checked = ReadJsonBool(json, "esc_key_clear_entire_buffer", false);
    chkBeep.Checked = ReadJsonBool(json, "beep_on_error", false);
  }

  void ResetDefaults() {
    chkCaps.Checked = true;
    trkHold.Value = 500;
    chkShift.Checked = false;
    chkEmoji.Checked = true;
    hkMods = 3; hkKey = 0x45;
    txtHotkey.Text = HelperConfig.FormatHotkey(hkMods, hkKey);
    cmbLayout.SelectedIndex = 0;
    cmbSelectPhrase.SelectedIndex = 0;
    numFontSize.Value = 11;
    chkHalfPunct.Checked = false;
    chkEscClear.Checked = false;
    chkBeep.Checked = false;
    lblStatus.ForeColor = Color.FromArgb(180, 180, 195);
    lblStatus.Text = "已填入預設值，請按「儲存並套用」生效。";
  }

  void SaveAll() {
    try {
      var h = new HelperConfig {
        CapsSwitchEnabled = chkCaps.Checked,
        CapsHoldMs = trkHold.Value,
        EmojiEnabled = chkEmoji.Checked,
        EmojiHotkeyModifiers = hkMods,
        EmojiHotkeyKey = hkKey
      };
      h.Save();

      Directory.CreateDirectory(HelperConfig.ConfigDir);
      string json = File.Exists(PimeConfigPath) ? File.ReadAllText(PimeConfigPath, Encoding.UTF8) : "{\n}";
      json = SetJsonStr(json, "layout", LayoutKeys[Math.Max(0, cmbLayout.SelectedIndex)]);
      json = SetJsonStr(json, "select_phrase", PhraseKeys[Math.Max(0, cmbSelectPhrase.SelectedIndex)]);
      json = SetJsonInt(json, "candidate_font_size", (int)numFontSize.Value);
      json = SetJsonBool(json, "shift_key_toggle_alphabet_mode", chkShift.Checked);
      json = SetJsonBool(json, "half_width_punctuation", chkHalfPunct.Checked);
      json = SetJsonBool(json, "esc_key_clear_entire_buffer", chkEscClear.Checked);
      json = SetJsonBool(json, "beep_on_error", chkBeep.Checked);
      File.WriteAllText(PimeConfigPath, json, new UTF8Encoding(false));

      lblStatus.ForeColor = Color.FromArgb(140, 210, 160);
      lblStatus.Text = "已儲存！按鍵與面板設定已即時生效（注音設定於下個視窗生效）。";
    } catch (Exception ex) {
      lblStatus.ForeColor = Color.Orange;
      lblStatus.Text = "儲存失敗：" + ex.Message;
    }
  }

  static string ReadJsonStr(string json, string key, string def) {
    var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
    return m.Success ? m.Groups[1].Value : def;
  }
  static bool ReadJsonBool(string json, string key, bool def) {
    var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
    return m.Success ? m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase) : def;
  }
  static int ReadJsonInt(string json, string key, int def) {
    var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?\\d+)");
    int v; return m.Success && int.TryParse(m.Groups[1].Value, out v) ? v : def;
  }

  static string SetJsonRaw(string json, string key, string rawValue) {
    var re = new Regex("(\"" + key + "\"\\s*:\\s*)(?:\"[^\"]*\"|true|false|-?\\d+)", RegexOptions.IgnoreCase);
    if (re.IsMatch(json)) return re.Replace(json, "${1}" + rawValue, 1);
    int idx = json.LastIndexOf('}');
    if (idx < 0) return "{\n  \"" + key + "\": " + rawValue + "\n}";
    string before = json.Substring(0, idx).TrimEnd();
    string sep = before.EndsWith("{") ? "\n" : ",\n";
    return before + sep + "  \"" + key + "\": " + rawValue + "\n}";
  }
  static string SetJsonStr(string json, string key, string val) { return SetJsonRaw(json, key, "\"" + val + "\""); }
  static string SetJsonBool(string json, string key, bool val) { return SetJsonRaw(json, key, val ? "true" : "false"); }
  static string SetJsonInt(string json, string key, int val) { return SetJsonRaw(json, key, val.ToString()); }

  [STAThread]
  public static void Main() {
    bool created;
    using (var mutex = new Mutex(true, "Local\\BopoMacFoSettings", out created)) {
      if (!created) return;
      try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { try { SetProcessDPIAware(); } catch { } }
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      Application.Run(new BopoSettings());
    }
  }
}
