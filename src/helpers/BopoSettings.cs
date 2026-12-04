using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

public sealed class BopoSettings : Form {
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

  sealed class CardPanel : Panel {
    public CardPanel() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e) {
      base.OnPaint(e);
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      using (var p = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 10))
      using (var bg = new SolidBrush(Color.FromArgb(40, 40, 47)))
      using (var pen = new Pen(Color.FromArgb(58, 58, 68))) {
        g.FillPath(bg, p);
        g.DrawPath(pen, p);
      }
    }
  }

  readonly CheckBox chkCaps = new CheckBox();
  readonly TrackBar trkHold = new TrackBar();
  readonly Label lblHoldVal = new Label();
  readonly CheckBox chkShift = new CheckBox();
  readonly CheckBox chkEmoji = new CheckBox();
  readonly TextBox txtHotkey = new TextBox();
  readonly ComboBox cmbEmojiSet = new ComboBox();
  readonly ComboBox cmbLayout = new ComboBox();
  readonly ComboBox cmbSelectPhrase = new ComboBox();
  readonly NumericUpDown numFontSize = new NumericUpDown();
  readonly CheckBox chkHalfPunct = new CheckBox();
  readonly CheckBox chkEscClear = new CheckBox();
  readonly CheckBox chkBeep = new CheckBox();
  readonly ProgressBar progress = new ProgressBar();
  readonly Label lblStatus = new Label();
  readonly Button btnSave = new Button(), btnCancel = new Button(), btnReset = new Button();

  uint hkMods = 3, hkKey = 0x45;
  bool capturingHotkey, busy;

  static readonly string[] SetKeys = { "noto", "fluent3d", "twemoji", "system" };
  static readonly string[] SetLabels = { "Google Noto Color Emoji（預設）", "Microsoft Fluent 3D（立體）", "Twitter Twemoji（扁平）", "系統原生字型（Segoe UI）" };
  static readonly string[] LayoutKeys = { "standard", "eten", "eten26", "hsu", "ibm", "ginyieh" };
  static readonly string[] LayoutLabels = { "標準（大千）", "倚天 41 鍵", "倚天 26 鍵", "許氏鍵盤", "IBM 鍵盤", "精業鍵盤" };
  static readonly string[] PhraseKeys = { "before_cursor", "after_cursor" };
  static readonly string[] PhraseLabels = { "在字後選字（Mac 習慣）", "在字前選字" };

  static string PimeConfigPath { get { return Path.Combine(HelperConfig.ConfigDir, "config.json"); } }

  static GraphicsPath RoundRect(Rectangle r, int radius) {
    var p = new GraphicsPath();
    int d = Math.Max(2, radius * 2);
    p.AddArc(r.X, r.Y, d, d, 180, 90);
    p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
    p.CloseFigure();
    return p;
  }

  public BopoSettings() {
    Text = "ㄅㄆMac ㄈ · 輸入法設定";
    ClientSize = new Size(500, 628);
    StartPosition = FormStartPosition.CenterScreen;
    FormBorderStyle = FormBorderStyle.FixedDialog;
    MaximizeBox = false;
    BackColor = Color.FromArgb(28, 28, 32);
    ForeColor = Color.FromArgb(238, 238, 244);
    Font = new Font("Microsoft JhengHei UI", 9.5f);

    Controls.Add(new Label {
      Text = "ㄅㄆMac ㄈ 設定",
      Font = new Font("Microsoft JhengHei UI", 15f, FontStyle.Bold),
      Location = new Point(22, 16), AutoSize = true
    });
    Controls.Add(new Label {
      Text = "調整按鍵手感、Emoji 圖集與選字習慣（保留個人詞庫）",
      Font = new Font("Microsoft JhengHei UI", 8.8f),
      ForeColor = Color.FromArgb(156, 156, 168),
      Location = new Point(24, 46), AutoSize = true
    });

    // Card 1: 按鍵與快捷鍵
    var c1 = CreateCard(20, 76, 460, 150);
    AddSectionTitle(c1, "按鍵與快捷鍵", 14, 10);
    chkCaps.Text = "CapsLock 短按切中英 / 長按切換大寫";
    chkCaps.SetBounds(14, 34, 420, 22);
    chkCaps.CheckedChanged += delegate { trkHold.Enabled = chkCaps.Checked; };
    c1.Controls.Add(chkCaps);

    c1.Controls.Add(new Label { Text = "長按門檻", Location = new Point(32, 64), AutoSize = true, ForeColor = Color.FromArgb(182, 182, 194) });
    trkHold.SetBounds(112, 58, 250, 28);
    trkHold.Minimum = 250; trkHold.Maximum = 800; trkHold.TickFrequency = 50; trkHold.SmallChange = 25; trkHold.LargeChange = 50;
    trkHold.BackColor = Color.FromArgb(40, 40, 47);
    trkHold.ValueChanged += delegate { lblHoldVal.Text = trkHold.Value + " ms"; };
    c1.Controls.Add(trkHold);
    lblHoldVal.SetBounds(370, 64, 72, 20);
    lblHoldVal.ForeColor = Color.FromArgb(120, 180, 255);
    c1.Controls.Add(lblHoldVal);

    chkShift.Text = "允許單按 Shift 鍵切換中英文";
    chkShift.SetBounds(14, 92, 420, 22);
    c1.Controls.Add(chkShift);

    chkEmoji.Text = "Emoji 面板快捷鍵：";
    chkEmoji.SetBounds(14, 118, 156, 22);
    chkEmoji.CheckedChanged += delegate { txtHotkey.Enabled = chkEmoji.Checked; };
    c1.Controls.Add(chkEmoji);

    txtHotkey.SetBounds(176, 116, 266, 24);
    txtHotkey.ReadOnly = true;
    txtHotkey.BackColor = Color.FromArgb(54, 54, 62);
    txtHotkey.ForeColor = Color.White;
    txtHotkey.BorderStyle = BorderStyle.FixedSingle;
    txtHotkey.TextAlign = HorizontalAlignment.Center;
    txtHotkey.Cursor = Cursors.Hand;
    txtHotkey.Enter += delegate { capturingHotkey = true; txtHotkey.Text = "請按下組合鍵（例如 Ctrl+Alt+E）"; };
    txtHotkey.Leave += delegate { capturingHotkey = false; txtHotkey.Text = HelperConfig.FormatHotkey(hkMods, hkKey); };
    txtHotkey.KeyDown += OnHotkeyKeyDown;
    c1.Controls.Add(txtHotkey);

    // Card 2: 外觀與注音配置
    var c2 = CreateCard(20, 238, 460, 174);
    AddSectionTitle(c2, "外觀與注音配置", 14, 10);

    AddFieldLabel(c2, "Emoji 圖集風格：", 14, 38);
    StyleCombo(cmbEmojiSet, 154, 35, 288, SetLabels);
    c2.Controls.Add(cmbEmojiSet);

    AddFieldLabel(c2, "鍵盤排列：", 14, 72);
    StyleCombo(cmbLayout, 154, 69, 288, LayoutLabels);
    c2.Controls.Add(cmbLayout);

    AddFieldLabel(c2, "選字游標位置：", 14, 106);
    StyleCombo(cmbSelectPhrase, 154, 103, 288, PhraseLabels);
    c2.Controls.Add(cmbSelectPhrase);

    AddFieldLabel(c2, "候選字體大小：", 14, 140);
    numFontSize.SetBounds(154, 137, 88, 24);
    numFontSize.Minimum = 9; numFontSize.Maximum = 24;
    numFontSize.BackColor = Color.FromArgb(54, 54, 62);
    numFontSize.ForeColor = Color.White;
    c2.Controls.Add(numFontSize);

    // Card 3: 輸入輔助
    var c3 = CreateCard(20, 424, 460, 108);
    AddSectionTitle(c3, "輸入輔助", 14, 10);
    chkHalfPunct.Text = "預設使用半形標點符號";
    chkHalfPunct.SetBounds(14, 34, 420, 22);
    c3.Controls.Add(chkHalfPunct);

    chkEscClear.Text = "按 Esc 一次清空整個組字區";
    chkEscClear.SetBounds(14, 58, 420, 22);
    c3.Controls.Add(chkEscClear);

    chkBeep.Text = "輸入錯誤時發出系統提示音";
    chkBeep.SetBounds(14, 82, 420, 22);
    c3.Controls.Add(chkBeep);

    progress.SetBounds(20, 540, 460, 8);
    progress.Visible = false;
    Controls.Add(progress);

    lblStatus.SetBounds(22, 552, 456, 20);
    lblStatus.Font = new Font("Microsoft JhengHei UI", 8.8f);
    lblStatus.ForeColor = Color.FromArgb(140, 210, 160);
    Controls.Add(lblStatus);

    int btnY = 578;
    SetupButton(btnReset, "恢復預設", 20, btnY, 96, Color.FromArgb(52, 52, 60));
    btnReset.Click += delegate { ResetDefaults(); };
    Controls.Add(btnReset);

    SetupButton(btnCancel, "取消", 272, btnY, 92, Color.FromArgb(52, 52, 60));
    btnCancel.Click += delegate { Close(); };
    Controls.Add(btnCancel);

    SetupButton(btnSave, "儲存並套用", 374, btnY, 106, Color.FromArgb(10, 132, 255));
    btnSave.Click += async delegate { await SaveAllAsync(); };
    Controls.Add(btnSave);

    FormClosing += delegate(object s, FormClosingEventArgs e) { if (busy) e.Cancel = true; };
    LoadAll();
  }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    int dark = 1;
    try { DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { }
  }

  CardPanel CreateCard(int x, int y, int w, int h) {
    var p = new CardPanel { Bounds = new Rectangle(x, y, w, h), BackColor = BackColor };
    Controls.Add(p);
    return p;
  }

  static void AddSectionTitle(Control parent, string text, int x, int y) {
    parent.Controls.Add(new Label {
      Text = text,
      Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
      ForeColor = Color.FromArgb(115, 175, 255),
      Location = new Point(x, y), AutoSize = true
    });
  }

  static void AddFieldLabel(Control parent, string text, int x, int y) {
    parent.Controls.Add(new Label { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = Color.FromArgb(208, 208, 218) });
  }

  static void StyleCombo(ComboBox cmb, int x, int y, int w, string[] items) {
    cmb.SetBounds(x, y, w, 24);
    cmb.DropDownStyle = ComboBoxStyle.DropDownList;
    cmb.FlatStyle = FlatStyle.Flat;
    cmb.BackColor = Color.FromArgb(54, 54, 62);
    cmb.ForeColor = Color.White;
    cmb.Items.AddRange(items);
  }

  static void SetupButton(Button b, string text, int x, int y, int w, Color bg) {
    b.Text = text;
    b.Bounds = new Rectangle(x, y, w, 34);
    b.FlatStyle = FlatStyle.Flat;
    b.BackColor = bg;
    b.ForeColor = Color.White;
    b.FlatAppearance.BorderSize = 0;
    b.Cursor = Cursors.Hand;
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
    hkMods = mods; hkKey = (uint)e.KeyCode; capturingHotkey = false;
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
    hkMods = h.EmojiHotkeyModifiers; hkKey = h.EmojiHotkeyKey;
    txtHotkey.Text = HelperConfig.FormatHotkey(hkMods, hkKey);
    txtHotkey.Enabled = chkEmoji.Checked;

    int sIdx = Array.IndexOf(SetKeys, h.EmojiSet);
    cmbEmojiSet.SelectedIndex = sIdx >= 0 ? sIdx : 0;

    string json = File.Exists(PimeConfigPath) ? File.ReadAllText(PimeConfigPath, Encoding.UTF8) : "{}";
    int lIdx = Array.IndexOf(LayoutKeys, ReadJsonStr(json, "layout", "standard"));
    cmbLayout.SelectedIndex = lIdx >= 0 ? lIdx : 0;
    int pIdx = Array.IndexOf(PhraseKeys, ReadJsonStr(json, "select_phrase", "before_cursor"));
    cmbSelectPhrase.SelectedIndex = pIdx >= 0 ? pIdx : 0;
    numFontSize.Value = Math.Max(9, Math.Min(24, ReadJsonInt(json, "candidate_font_size", 11)));

    chkShift.Checked = ReadJsonBool(json, "shift_key_toggle_alphabet_mode", false);
    chkHalfPunct.Checked = ReadJsonBool(json, "half_width_punctuation", false);
    chkEscClear.Checked = ReadJsonBool(json, "esc_key_clear_entire_buffer", false);
    chkBeep.Checked = ReadJsonBool(json, "beep_on_error", false);
  }

  void ResetDefaults() {
    chkCaps.Checked = true; trkHold.Value = 500; chkShift.Checked = false;
    chkEmoji.Checked = true; hkMods = 3; hkKey = 0x45;
    txtHotkey.Text = HelperConfig.FormatHotkey(hkMods, hkKey);
    cmbEmojiSet.SelectedIndex = 0; cmbLayout.SelectedIndex = 0; cmbSelectPhrase.SelectedIndex = 0;
    numFontSize.Value = 11; chkHalfPunct.Checked = false; chkEscClear.Checked = false; chkBeep.Checked = false;
    lblStatus.ForeColor = Color.FromArgb(180, 180, 195);
    lblStatus.Text = "已填入預設值，請按「儲存並套用」生效。";
  }

  static bool IsPackReady(string set) {
    if (set == "system") return true;
    string p1 = Path.Combine(HelperConfig.PacksRoot, set, "0.png");
    string p2 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "EmojiPacks", set, "0.png");
    string p3 = set == "noto" ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Emoji", "0.png") : "";
    return File.Exists(p1) || File.Exists(p2) || (p3 != "" && File.Exists(p3));
  }

  static string ResolvePackFolder(string set) {
    string p1 = Path.Combine(HelperConfig.PacksRoot, set);
    if (File.Exists(Path.Combine(p1, "0.png"))) return p1;
    string p2 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "EmojiPacks", set);
    if (File.Exists(Path.Combine(p2, "0.png"))) return p2;
    return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Emoji");
  }

  static string ToTwemojiName(string emoji) {
    var parts = new List<string>();
    for (int i = 0; i < emoji.Length; i++) {
      int cp = char.ConvertToUtf32(emoji, i);
      if (char.IsSurrogatePair(emoji, i)) i++;
      if (cp == 0xFE0F && !emoji.Contains("\u200D")) continue;
      parts.Add(cp.ToString("x"));
    }
    return string.Join("-", parts);
  }

  async Task EnsurePackAsync(string set) {
    if (IsPackReady(set)) return;
    string dest = Path.Combine(HelperConfig.PacksRoot, set);
    Directory.CreateDirectory(dest);
    string catalog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "catalog.tsv");
    if (!File.Exists(catalog)) throw new Exception("找不到 catalog.tsv");
    string[] lines = File.ReadAllLines(catalog, Encoding.UTF8);

    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
    progress.Visible = true;
    progress.Minimum = 0;
    progress.Maximum = lines.Length;
    progress.Value = 0;

    int done = 0;
    var sem = new SemaphoreSlim(12);
    var tasks = new List<Task>();
    for (int i = 0; i < lines.Length; i++) {
      int idx = i;
      string[] fields = lines[i].Split('\t');
      if (fields.Length < 4) { Interlocked.Increment(ref done); continue; }
      string url = null;
      if (set == "twemoji") {
        url = "https://cdn.jsdelivr.net/gh/jdecked/twemoji@15.1.0/assets/72x72/" + ToTwemojiName(fields[0]) + ".png";
      } else if (set == "fluent3d" && fields[3] != "") {
        url = "https://raw.githubusercontent.com/microsoft/fluentui-emoji/1ffb34c752ecf5d402f04cfb4b392c77f57c54bc/" + Uri.EscapeUriString(fields[3]);
      }
      if (url == null) { Interlocked.Increment(ref done); continue; }
      string outFile = Path.Combine(dest, idx + ".png");
      if (File.Exists(outFile)) { Interlocked.Increment(ref done); continue; }

      tasks.Add(Task.Run(async delegate {
        await sem.WaitAsync();
        try {
          using (var wc = new WebClient()) {
            byte[] data = await wc.DownloadDataTaskAsync(url);
            if (data != null && data.Length > 8 && data[0] == 0x89 && data[1] == 0x50) {
              File.WriteAllBytes(outFile, data);
            }
          }
        } catch { }
        finally {
          sem.Release();
          int cur = Interlocked.Increment(ref done);
          if (cur % 25 == 0 || cur == lines.Length) {
            try { BeginInvoke((MethodInvoker)delegate {
              progress.Value = Math.Min(progress.Maximum, cur);
              lblStatus.Text = string.Format("正在下載圖集 ({0}/{1})…", cur, lines.Length);
            }); } catch { }
          }
        }
      }));
    }
    await Task.WhenAll(tasks);
    progress.Visible = false;
  }

  static void SyncCandidateEmojiCache(string set) {
    if (set == "system") return;
    string srcDir = ResolvePackFolder(set);
    string dstDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "McBopomofoCustom", "Emoji");
    Directory.CreateDirectory(dstDir);
    for (int i = 0; i < 27; i++) {
      string s = Path.Combine(srcDir, i + ".png");
      if (File.Exists(s)) File.Copy(s, Path.Combine(dstDir, i + ".png"), true);
    }
  }

  async Task SaveAllAsync() {
    if (busy) return;
    busy = true;
    btnSave.Enabled = false; btnCancel.Enabled = false; btnReset.Enabled = false;
    try {
      string selectedSet = SetKeys[Math.Max(0, cmbEmojiSet.SelectedIndex)];
      if (!IsPackReady(selectedSet)) {
        lblStatus.ForeColor = Color.FromArgb(130, 185, 255);
        lblStatus.Text = "正在下載所選圖集，請稍候…";
        await EnsurePackAsync(selectedSet);
      }
      SyncCandidateEmojiCache(selectedSet);

      var h = new HelperConfig {
        CapsSwitchEnabled = chkCaps.Checked,
        CapsHoldMs = trkHold.Value,
        EmojiEnabled = chkEmoji.Checked,
        EmojiHotkeyModifiers = hkMods,
        EmojiHotkeyKey = hkKey,
        EmojiSet = selectedSet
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
      lblStatus.Text = "已儲存！圖集與按鍵設定已即時熱套用。";
    } catch (Exception ex) {
      progress.Visible = false;
      lblStatus.ForeColor = Color.Orange;
      lblStatus.Text = "儲存失敗：" + ex.Message;
    } finally {
      busy = false;
      btnSave.Enabled = true; btnCancel.Enabled = true; btnReset.Enabled = true;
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
