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
  delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
  [StructLayout(LayoutKind.Sequential)] struct KeyData { public uint key, scan, flags, time; public UIntPtr extra; }
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
  [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint thread);
  [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
  [DllImport("kernel32.dll", CharSet = CharSet.Auto)] static extern IntPtr GetModuleHandle(string name);
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

  static readonly Color BgColor = Color.FromArgb(26, 26, 30);
  static readonly Color CardColor = Color.FromArgb(37, 37, 44);
  static readonly Color BorderColor = Color.FromArgb(56, 56, 66);
  static readonly Color InputColor = Color.FromArgb(50, 50, 58);
  static readonly Color AccentColor = Color.FromArgb(10, 132, 255);
  static readonly Color TextPrimary = Color.FromArgb(240, 240, 246);
  static readonly Color TextMuted = Color.FromArgb(164, 164, 178);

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

  sealed class CardPanel : Panel {
    public CardPanel() { DoubleBuffered = true; BackColor = CardColor; }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.Clear(BgColor);
      using (var p = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 10))
      using (var bg = new SolidBrush(CardColor))
      using (var pen = new Pen(BorderColor)) {
        g.FillPath(bg, p);
        g.DrawPath(pen, p);
      }
    }
  }

  sealed class DarkToggle : Control {
    bool isChecked;
    public bool Checked { get { return isChecked; } set { if (isChecked != value) { isChecked = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } } }
    public event EventHandler CheckedChanged;
    public DarkToggle() { DoubleBuffered = true; Size = new Size(40, 22); BackColor = CardColor; Cursor = Cursors.Hand; }
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.Clear(CardColor);
      var track = new Rectangle(1, 1, Width - 3, Height - 3);
      using (var p = RoundRect(track, (Height - 3) / 2))
      using (var b = new SolidBrush(isChecked ? AccentColor : Color.FromArgb(68, 68, 78))) {
        g.FillPath(b, p);
      }
      int knob = Height - 7;
      int kx = isChecked ? Width - knob - 4 : 4;
      using (var kb = new SolidBrush(Color.White)) {
        g.FillEllipse(kb, kx, 3, knob, knob);
      }
    }
  }

  sealed class DarkSlider : Control {
    int min = 250, max = 800, val = 500;
    bool dragging;
    public int Value { get { return val; } set { int nv = Math.Max(min, Math.Min(max, value)); if (nv != val) { val = nv; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); } } }
    public event EventHandler ValueChanged;
    public DarkSlider() { DoubleBuffered = true; Size = new Size(210, 24); BackColor = CardColor; Cursor = Cursors.Hand; }
    void UpdateFromX(int x) {
      int pad = 9;
      double ratio = Math.Max(0.0, Math.Min(1.0, (double)(x - pad) / Math.Max(1, Width - pad * 2)));
      int stepped = min + (int)(Math.Round(ratio * (max - min) / 25.0) * 25);
      Value = stepped;
    }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Enabled) { dragging = true; UpdateFromX(e.X); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging && Enabled) UpdateFromX(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.Clear(CardColor);
      int pad = 9, cy = Height / 2;
      double ratio = (double)(val - min) / (max - min);
      int kx = pad + (int)((Width - pad * 2) * ratio);
      using (var bg = RoundRect(new Rectangle(pad, cy - 2, Width - pad * 2, 4), 2))
      using (var bb = new SolidBrush(Color.FromArgb(64, 64, 74))) g.FillPath(bb, bg);
      if (kx > pad) {
        using (var fg = RoundRect(new Rectangle(pad, cy - 2, Math.Max(4, kx - pad), 4), 2))
        using (var fb = new SolidBrush(Enabled ? AccentColor : Color.FromArgb(95, 95, 105))) g.FillPath(fb, fg);
      }
      using (var kb = new SolidBrush(Enabled ? Color.White : Color.FromArgb(160, 160, 170))) {
        g.FillEllipse(kb, kx - 7, cy - 7, 14, 14);
      }
    }
  }

  sealed class DarkDropdown : Control {
    readonly string[] items;
    int selectedIndex;
    bool hover;
    public int SelectedIndex { get { return selectedIndex; } set { if (value >= 0 && value < items.Length && value != selectedIndex) { selectedIndex = value; Invalidate(); } } }
    public DarkDropdown(string[] options) { items = options; DoubleBuffered = true; BackColor = CardColor; Cursor = Cursors.Hand; Font = new Font("Microsoft JhengHei UI", 9.2f); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnClick(EventArgs e) {
      var menu = new ContextMenuStrip();
      menu.BackColor = Color.FromArgb(44, 44, 52);
      menu.ForeColor = TextPrimary;
      menu.ShowImageMargin = false;
      menu.Renderer = new DarkMenuRenderer();
      for (int i = 0; i < items.Length; i++) {
        int idx = i;
        var item = new ToolStripMenuItem((i == selectedIndex ? "✓  " : "    ") + items[i]);
        item.ForeColor = i == selectedIndex ? Color.FromArgb(115, 180, 255) : TextPrimary;
        item.Click += delegate { SelectedIndex = idx; };
        menu.Items.Add(item);
      }
      menu.Show(this, new Point(0, Height + 2));
      base.OnClick(e);
    }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.Clear(CardColor);
      using (var p = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 6))
      using (var bg = new SolidBrush(hover ? Color.FromArgb(58, 58, 68) : InputColor))
      using (var pen = new Pen(Color.FromArgb(72, 72, 84))) {
        g.FillPath(bg, p);
        g.DrawPath(pen, p);
      }
      string text = selectedIndex >= 0 && selectedIndex < items.Length ? items[selectedIndex] : "";
      TextRenderer.DrawText(g, text, Font, new Rectangle(10, 0, Width - 30, Height), TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
      TextRenderer.DrawText(g, "▾", Font, new Rectangle(Width - 24, 0, 18, Height), TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
  }

  sealed class DarkMenuRenderer : ToolStripProfessionalRenderer {
    public DarkMenuRenderer() : base(new DarkColors()) { }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
      e.TextColor = e.Item.Selected ? Color.White : e.Item.ForeColor;
      base.OnRenderItemText(e);
    }
  }
  sealed class DarkColors : ProfessionalColorTable {
    public override Color MenuItemSelected { get { return Color.FromArgb(10, 132, 255); } }
    public override Color MenuItemBorder { get { return Color.FromArgb(10, 132, 255); } }
    public override Color MenuBorder { get { return Color.FromArgb(72, 72, 84); } }
    public override Color ToolStripDropDownBackground { get { return Color.FromArgb(44, 44, 52); } }
  }

  sealed class DarkStepper : Control {
    int val = 11, min = 9, max = 24;
    public int Value { get { return val; } set { int nv = Math.Max(min, Math.Min(max, value)); if (nv != val) { val = nv; Invalidate(); } } }
    public DarkStepper() { DoubleBuffered = true; Size = new Size(106, 28); BackColor = CardColor; Cursor = Cursors.Hand; Font = new Font("Microsoft JhengHei UI", 9.5f); }
    protected override void OnMouseDown(MouseEventArgs e) {
      if (e.Button == MouseButtons.Left) {
        if (e.X < 30) Value = val - 1;
        else if (e.X > Width - 30) Value = val + 1;
      }
      base.OnMouseDown(e);
    }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.Clear(CardColor);
      using (var p = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 6))
      using (var bg = new SolidBrush(InputColor))
      using (var pen = new Pen(Color.FromArgb(72, 72, 84))) {
        g.FillPath(bg, p);
        g.DrawPath(pen, p);
      }
      using (var sep = new Pen(Color.FromArgb(66, 66, 76))) {
        g.DrawLine(sep, 30, 4, 30, Height - 5);
        g.DrawLine(sep, Width - 30, 4, Width - 30, Height - 5);
      }
      TextRenderer.DrawText(g, "−", Font, new Rectangle(0, 0, 30, Height), TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
      TextRenderer.DrawText(g, val.ToString(), Font, new Rectangle(30, 0, Width - 60, Height), TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
      TextRenderer.DrawText(g, "+", Font, new Rectangle(Width - 30, 0, 30, Height), TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
  }

  sealed class DarkButton : Control {
    readonly Color normalColor, hoverColor;
    bool hover;
    public DarkButton(string text, Color normal, Color hoverBg) {
      Text = text; normalColor = normal; hoverColor = hoverBg;
      DoubleBuffered = true; BackColor = BgColor; Cursor = Cursors.Hand;
      Font = new Font("Microsoft JhengHei UI", 9.2f, FontStyle.Bold);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.Clear(BgColor);
      using (var p = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 7))
      using (var bg = new SolidBrush(Enabled ? (hover ? hoverColor : normalColor) : Color.FromArgb(48, 48, 56))) {
        g.FillPath(bg, p);
      }
      TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), Enabled ? Color.White : TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
  }

  sealed class HotkeyBox : Control {
    public bool Capturing { get; set; }
    public string DisplayText { get; set; }
    bool hover;
    public HotkeyBox() { DoubleBuffered = true; BackColor = CardColor; Cursor = Cursors.Hand; Font = new Font("Microsoft JhengHei UI", 9.2f); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e) {
      var g = e.Graphics;
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.Clear(CardColor);
      using (var p = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 6))
      using (var bg = new SolidBrush(Capturing ? Color.FromArgb(35, 58, 92) : (hover ? Color.FromArgb(58, 58, 68) : InputColor)))
      using (var pen = new Pen(Capturing ? AccentColor : Color.FromArgb(72, 72, 84), Capturing ? 1.5f : 1f)) {
        g.FillPath(bg, p);
        g.DrawPath(pen, p);
      }
      TextRenderer.DrawText(g, DisplayText ?? "", Font, new Rectangle(8, 0, Width - 16, Height), Capturing ? Color.FromArgb(150, 205, 255) : (Enabled ? TextPrimary : TextMuted), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
  }

  readonly DarkToggle tglCaps = new DarkToggle();
  readonly DarkSlider sldHold = new DarkSlider();
  readonly Label lblHoldVal = new Label();
  readonly DarkToggle tglShift = new DarkToggle();
  readonly DarkToggle tglEmoji = new DarkToggle();
  readonly HotkeyBox hkBox = new HotkeyBox();
  readonly DarkDropdown ddEmojiSet, ddLayout, ddPhrase;
  readonly DarkStepper stpFont = new DarkStepper();
  readonly DarkToggle tglHalfPunct = new DarkToggle();
  readonly DarkToggle tglEscClear = new DarkToggle();
  readonly DarkToggle tglBeep = new DarkToggle();
  readonly ProgressBar progress = new ProgressBar();
  readonly Label lblStatus = new Label();
  readonly DarkButton btnReset, btnCancel, btnSave;

  uint hkMods = 3, hkKey = 0x45;
  bool busy;
  IntPtr captureHook;
  HookProc hookCallback;

  static readonly string[] SetKeys = { "noto", "fluent3d", "twemoji", "system" };
  static readonly string[] SetLabels = { "Google Noto Color Emoji（預設）", "Microsoft Fluent 3D（立體）", "Twitter Twemoji（扁平）", "系統原生字型（Segoe UI）" };
  static readonly string[] LayoutKeys = { "standard", "eten", "eten26", "hsu", "ibm", "ginyieh" };
  static readonly string[] LayoutLabels = { "標準（大千）", "倚天 41 鍵", "倚天 26 鍵", "許氏鍵盤", "IBM 鍵盤", "精業鍵盤" };
  static readonly string[] PhraseKeys = { "before_cursor", "after_cursor" };
  static readonly string[] PhraseLabels = { "在字後選字（Mac 習慣）", "在字前選字" };

  static string PimeConfigPath { get { return Path.Combine(HelperConfig.ConfigDir, "config.json"); } }

  public BopoSettings() {
    Text = "ㄅㄆMac ㄈ · 輸入法設定";
    ClientSize = new Size(492, 636);
    StartPosition = FormStartPosition.CenterScreen;
    FormBorderStyle = FormBorderStyle.FixedDialog;
    MaximizeBox = false;
    BackColor = BgColor;
    ForeColor = TextPrimary;
    Font = new Font("Microsoft JhengHei UI", 9.5f);

    Controls.Add(new Label {
      Text = "ㄅㄆMac ㄈ 設定",
      Font = new Font("Microsoft JhengHei UI", 15f, FontStyle.Bold),
      ForeColor = TextPrimary, BackColor = BgColor,
      Location = new Point(22, 16), AutoSize = true
    });
    Controls.Add(new Label {
      Text = "調整按鍵手感、Emoji 圖集與選字習慣（保留個人詞庫）",
      Font = new Font("Microsoft JhengHei UI", 8.8f),
      ForeColor = TextMuted, BackColor = BgColor,
      Location = new Point(24, 46), AutoSize = true
    });

    // Card 1: 按鍵與快捷鍵
    var c1 = new CardPanel { Bounds = new Rectangle(20, 76, 452, 164) };
    Controls.Add(c1);
    AddCardTitle(c1, "按鍵與快捷鍵", 16, 12);

    AddRowLabel(c1, "CapsLock 短按切中英 / 長按大寫", 16, 40);
    tglCaps.Location = new Point(394, 38);
    tglCaps.CheckedChanged += delegate { sldHold.Enabled = tglCaps.Checked; };
    c1.Controls.Add(tglCaps);

    AddRowLabel(c1, "CapsLock 長按門檻", 16, 72, TextMuted);
    sldHold.Location = new Point(168, 69);
    sldHold.ValueChanged += delegate { lblHoldVal.Text = sldHold.Value + " ms"; };
    c1.Controls.Add(sldHold);
    lblHoldVal.SetBounds(384, 72, 54, 20);
    lblHoldVal.BackColor = CardColor;
    lblHoldVal.ForeColor = Color.FromArgb(120, 185, 255);
    lblHoldVal.TextAlign = ContentAlignment.MiddleRight;
    c1.Controls.Add(lblHoldVal);

    AddRowLabel(c1, "允許單按 Shift 鍵切換中英文", 16, 102);
    tglShift.Location = new Point(394, 100);
    c1.Controls.Add(tglShift);

    AddRowLabel(c1, "Emoji 面板快捷鍵", 16, 132);
    hkBox.SetBounds(168, 128, 214, 26);
    hkBox.Click += delegate { if (tglEmoji.Checked) StartCapture(); };
    c1.Controls.Add(hkBox);
    tglEmoji.Location = new Point(394, 130);
    tglEmoji.CheckedChanged += delegate { hkBox.Enabled = tglEmoji.Checked; if (!tglEmoji.Checked) StopCapture(); hkBox.Invalidate(); };
    c1.Controls.Add(tglEmoji);

    // Card 2: 外觀與注音配置
    var c2 = new CardPanel { Bounds = new Rectangle(20, 252, 452, 174) };
    Controls.Add(c2);
    AddCardTitle(c2, "外觀與注音配置", 16, 12);

    AddRowLabel(c2, "Emoji 圖集風格", 16, 42);
    ddEmojiSet = new DarkDropdown(SetLabels) { Bounds = new Rectangle(168, 37, 266, 28) };
    c2.Controls.Add(ddEmojiSet);

    AddRowLabel(c2, "鍵盤排列", 16, 76);
    ddLayout = new DarkDropdown(LayoutLabels) { Bounds = new Rectangle(168, 71, 266, 28) };
    c2.Controls.Add(ddLayout);

    AddRowLabel(c2, "選字游標位置", 16, 110);
    ddPhrase = new DarkDropdown(PhraseLabels) { Bounds = new Rectangle(168, 105, 266, 28) };
    c2.Controls.Add(ddPhrase);

    AddRowLabel(c2, "候選字體大小", 16, 142);
    stpFont.Location = new Point(168, 138);
    c2.Controls.Add(stpFont);

    // Card 3: 輸入輔助
    var c3 = new CardPanel { Bounds = new Rectangle(20, 438, 452, 112) };
    Controls.Add(c3);
    AddCardTitle(c3, "輸入輔助", 16, 12);

    AddRowLabel(c3, "預設使用半形標點符號", 16, 40);
    tglHalfPunct.Location = new Point(394, 38);
    c3.Controls.Add(tglHalfPunct);

    AddRowLabel(c3, "按 Esc 一次清空整個組字區", 16, 66);
    tglEscClear.Location = new Point(394, 64);
    c3.Controls.Add(tglEscClear);

    AddRowLabel(c3, "輸入錯誤時發出系統提示音", 16, 90);
    tglBeep.Location = new Point(394, 88);
    c3.Controls.Add(tglBeep);

    progress.SetBounds(20, 558, 452, 6);
    progress.Visible = false;
    Controls.Add(progress);

    lblStatus.SetBounds(22, 568, 448, 20);
    lblStatus.Font = new Font("Microsoft JhengHei UI", 8.8f);
    lblStatus.BackColor = BgColor;
    lblStatus.ForeColor = Color.FromArgb(140, 210, 160);
    Controls.Add(lblStatus);

    int btnY = 592;
    btnReset = new DarkButton("恢復預設", Color.FromArgb(52, 52, 60), Color.FromArgb(66, 66, 76)) { Bounds = new Rectangle(20, btnY, 94, 34) };
    btnReset.Click += delegate { ResetDefaults(); };
    Controls.Add(btnReset);

    btnCancel = new DarkButton("取消", Color.FromArgb(52, 52, 60), Color.FromArgb(66, 66, 76)) { Bounds = new Rectangle(266, btnY, 90, 34) };
    btnCancel.Click += delegate { Close(); };
    Controls.Add(btnCancel);

    btnSave = new DarkButton("儲存並套用", AccentColor, Color.FromArgb(30, 146, 255)) { Bounds = new Rectangle(366, btnY, 106, 34) };
    btnSave.Click += async delegate { await SaveAllAsync(); };
    Controls.Add(btnSave);

    hookCallback = CaptureHookProc;
    MouseDown += delegate { StopCapture(); };
    Deactivate += delegate { StopCapture(); };
    FormClosing += delegate(object s, FormClosingEventArgs e) { if (busy) e.Cancel = true; else StopCapture(); };
    LoadAll();
  }

  void StartCapture() {
    if (hkBox.Capturing) return;
    hkBox.Capturing = true;
    hkBox.DisplayText = "請直接按下新組合鍵…（Esc 取消）";
    hkBox.Invalidate();
    if (captureHook == IntPtr.Zero) {
      captureHook = SetWindowsHookEx(13, hookCallback, GetModuleHandle(null), 0);
    }
  }

  void StopCapture() {
    if (captureHook != IntPtr.Zero) {
      UnhookWindowsHookEx(captureHook);
      captureHook = IntPtr.Zero;
    }
    if (hkBox.Capturing) {
      hkBox.Capturing = false;
      hkBox.DisplayText = HelperConfig.FormatHotkey(hkMods, hkKey);
      hkBox.Invalidate();
    }
  }

  IntPtr CaptureHookProc(int code, IntPtr w, IntPtr l) {
    if (code >= 0 && hkBox.Capturing) {
      var data = (KeyData)Marshal.PtrToStructure(l, typeof(KeyData));
      bool down = w.ToInt64() == 0x100 || w.ToInt64() == 0x104;
      bool up = w.ToInt64() == 0x101 || w.ToInt64() == 0x105;
      uint vk = data.key;
      if (vk == 27 && down) { // Esc
        BeginInvoke((MethodInvoker)delegate { StopCapture(); });
        return new IntPtr(1);
      }
      // Ignore pure modifier keys themselves
      if (vk == 16 || vk == 17 || vk == 18 || vk == 160 || vk == 161 || vk == 162 || vk == 163 || vk == 164 || vk == 165 || vk == 91 || vk == 92) {
        return CallNextHookEx(captureHook, code, w, l);
      }
      if (down) {
        uint mods = 0;
        if ((GetAsyncKeyState(0x12) & 0x8000) != 0) mods |= 1; // Alt
        if ((GetAsyncKeyState(0x11) & 0x8000) != 0) mods |= 2; // Ctrl
        if ((GetAsyncKeyState(0x10) & 0x8000) != 0) mods |= 4; // Shift
        if (mods == 0) {
          BeginInvoke((MethodInvoker)delegate {
            lblStatus.ForeColor = Color.Orange;
            lblStatus.Text = "請至少搭配 Ctrl、Alt 或 Shift 使用。";
          });
          return new IntPtr(1);
        }
        uint capturedMods = mods, capturedVk = vk;
        BeginInvoke((MethodInvoker)delegate {
          hkMods = capturedMods; hkKey = capturedVk;
          StopCapture();
          lblStatus.ForeColor = Color.FromArgb(140, 210, 160);
          lblStatus.Text = "已錄製快捷鍵：" + HelperConfig.FormatHotkey(hkMods, hkKey) + "（按「儲存並套用」生效）";
        });
        return new IntPtr(1); // Swallow key so background EmojiPalette doesn't trigger!
      }
      if (up) return new IntPtr(1);
    }
    return CallNextHookEx(captureHook, code, w, l);
  }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    int dark = 1;
    try { DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { }
  }

  static void AddCardTitle(Control parent, string text, int x, int y) {
    parent.Controls.Add(new Label {
      Text = text, Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
      ForeColor = Color.FromArgb(115, 180, 255), BackColor = CardColor,
      Location = new Point(x, y), AutoSize = true
    });
  }

  static void AddRowLabel(Control parent, string text, int x, int y, Color? color = null) {
    parent.Controls.Add(new Label {
      Text = text, Location = new Point(x, y), AutoSize = true,
      ForeColor = color ?? TextPrimary, BackColor = CardColor
    });
  }

  void LoadAll() {
    var h = HelperConfig.Load();
    tglCaps.Checked = h.CapsSwitchEnabled;
    sldHold.Value = h.CapsHoldMs;
    lblHoldVal.Text = sldHold.Value + " ms";
    sldHold.Enabled = tglCaps.Checked;
    tglEmoji.Checked = h.EmojiEnabled;
    hkMods = h.EmojiHotkeyModifiers; hkKey = h.EmojiHotkeyKey;
    hkBox.DisplayText = HelperConfig.FormatHotkey(hkMods, hkKey);
    hkBox.Enabled = tglEmoji.Checked;

    int sIdx = Array.IndexOf(SetKeys, h.EmojiSet);
    ddEmojiSet.SelectedIndex = sIdx >= 0 ? sIdx : 0;

    string json = File.Exists(PimeConfigPath) ? File.ReadAllText(PimeConfigPath, Encoding.UTF8) : "{}";
    int lIdx = Array.IndexOf(LayoutKeys, ReadJsonStr(json, "layout", "standard"));
    ddLayout.SelectedIndex = lIdx >= 0 ? lIdx : 0;
    int pIdx = Array.IndexOf(PhraseKeys, ReadJsonStr(json, "select_phrase", "before_cursor"));
    ddPhrase.SelectedIndex = pIdx >= 0 ? pIdx : 0;
    stpFont.Value = ReadJsonInt(json, "candidate_font_size", 11);

    tglShift.Checked = ReadJsonBool(json, "shift_key_toggle_alphabet_mode", false);
    tglHalfPunct.Checked = ReadJsonBool(json, "half_width_punctuation", false);
    tglEscClear.Checked = ReadJsonBool(json, "esc_key_clear_entire_buffer", false);
    tglBeep.Checked = ReadJsonBool(json, "beep_on_error", false);
  }

  void ResetDefaults() {
    tglCaps.Checked = true; sldHold.Value = 500; tglShift.Checked = false;
    tglEmoji.Checked = true; hkMods = 3; hkKey = 0x45;
    hkBox.DisplayText = HelperConfig.FormatHotkey(hkMods, hkKey); hkBox.Invalidate();
    ddEmojiSet.SelectedIndex = 0; ddLayout.SelectedIndex = 0; ddPhrase.SelectedIndex = 0;
    stpFont.Value = 11; tglHalfPunct.Checked = false; tglEscClear.Checked = false; tglBeep.Checked = false;
    lblStatus.ForeColor = TextMuted;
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
    progress.Visible = true; progress.Minimum = 0; progress.Maximum = lines.Length; progress.Value = 0;

    int done = 0;
    var sem = new SemaphoreSlim(12);
    var tasks = new List<Task>();
    for (int i = 0; i < lines.Length; i++) {
      int idx = i;
      string[] fields = lines[i].Split('\t');
      if (fields.Length < 4) { Interlocked.Increment(ref done); continue; }
      string url = null;
      if (set == "twemoji") url = "https://cdn.jsdelivr.net/gh/jdecked/twemoji@15.1.0/assets/72x72/" + ToTwemojiName(fields[0]) + ".png";
      else if (set == "fluent3d" && fields[3] != "") url = "https://raw.githubusercontent.com/microsoft/fluentui-emoji/1ffb34c752ecf5d402f04cfb4b392c77f57c54bc/" + Uri.EscapeUriString(fields[3]);
      if (url == null) { Interlocked.Increment(ref done); continue; }
      string outFile = Path.Combine(dest, idx + ".png");
      if (File.Exists(outFile)) { Interlocked.Increment(ref done); continue; }

      tasks.Add(Task.Run(async delegate {
        await sem.WaitAsync();
        try {
          using (var wc = new WebClient()) {
            byte[] data = await wc.DownloadDataTaskAsync(url);
            if (data != null && data.Length > 8 && data[0] == 0x89 && data[1] == 0x50) File.WriteAllBytes(outFile, data);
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
    StopCapture();
    busy = true;
    btnSave.Enabled = false; btnCancel.Enabled = false; btnReset.Enabled = false;
    try {
      string selectedSet = SetKeys[ddEmojiSet.SelectedIndex];
      if (!IsPackReady(selectedSet)) {
        lblStatus.ForeColor = Color.FromArgb(130, 185, 255);
        lblStatus.Text = "正在下載所選圖集，請稍候…";
        await EnsurePackAsync(selectedSet);
      }
      SyncCandidateEmojiCache(selectedSet);

      var h = new HelperConfig {
        CapsSwitchEnabled = tglCaps.Checked,
        CapsHoldMs = sldHold.Value,
        EmojiEnabled = tglEmoji.Checked,
        EmojiHotkeyModifiers = hkMods,
        EmojiHotkeyKey = hkKey,
        EmojiSet = selectedSet
      };
      h.Save();

      Directory.CreateDirectory(HelperConfig.ConfigDir);
      string json = File.Exists(PimeConfigPath) ? File.ReadAllText(PimeConfigPath, Encoding.UTF8) : "{\n}";
      json = SetJsonStr(json, "layout", LayoutKeys[ddLayout.SelectedIndex]);
      json = SetJsonStr(json, "select_phrase", PhraseKeys[ddPhrase.SelectedIndex]);
      json = SetJsonInt(json, "candidate_font_size", stpFont.Value);
      json = SetJsonBool(json, "shift_key_toggle_alphabet_mode", tglShift.Checked);
      json = SetJsonBool(json, "half_width_punctuation", tglHalfPunct.Checked);
      json = SetJsonBool(json, "esc_key_clear_entire_buffer", tglEscClear.Checked);
      json = SetJsonBool(json, "beep_on_error", tglBeep.Checked);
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
