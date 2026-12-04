using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// The F20/F19 product relay commits complete Unicode through our TSF service.
public sealed class EmojiBrowser : Form {
  sealed class Entry {
    public int Id,SelectedVariant;
    public string Emoji,Words,Category,DisplayLabel;
    public List<Entry> Variants;
    public Entry Active {get{return Variants!=null&&SelectedVariant>=0&&SelectedVariant<Variants.Count?Variants[SelectedVariant]:this;}}
  }
  readonly List<Entry> all=new List<Entry>(),shown=new List<Entry>();
  readonly Dictionary<int,Entry> byId=new Dictionary<int,Entry>();
  readonly List<int> recentIds=new List<int>();
  readonly Dictionary<int,Image> pictures=new Dictionary<int,Image>();
  readonly Queue<int> pictureKeys=new Queue<int>();
  readonly string[] categories={"常用","全部","表情","人物","動物","飲食","旅遊","活動","物品","符號","旗幟"};
  Font titleFont,smallFont,tinyFont,emojiFont;
  int currentDpi=96,pictureCacheDpi=0;
  readonly ToolTip tips=new ToolTip();readonly TextBox search=new TextBox();
  readonly System.Windows.Forms.Timer focusTimer=new System.Windows.Forms.Timer {Interval=100},refreshTimer=new System.Windows.Forms.Timer {Interval=2000},holdTimer=new System.Windows.Forms.Timer {Interval=350},reloadTimer=new System.Windows.Forms.Timer {Interval=150};
  FileSystemWatcher watcher;
  IntPtr editor;int hover=-1,kbIndex=-1,page,pressIndex=-1,popupHover=-1,headerHover=0;bool hotkeyRegistered,holdTriggered,emojiEnabled=true;readonly bool preview=Array.IndexOf(Environment.GetCommandLineArgs(),"--preview")>=0;string category="全部";
  uint hkModifiers=3,hkKey=0x45;
  string emojiSet="noto",loadedSet="noto";
  Entry popupEntry;Rectangle popupRect;
  const int Hotkey=0x4D45,BaseCell=46,BaseLeftPad=12,BaseTopPad=146,PageSize=42,MaxCachedPictures=256,MaxRecent=42;
  [StructLayout(LayoutKind.Sequential)]struct KeyboardInput {public ushort key,scan;public uint flags,time;public UIntPtr extra;}
  [StructLayout(LayoutKind.Sequential)]struct MouseInput {public int x,y;public uint data,flags,time;public UIntPtr extra;}
  [StructLayout(LayoutKind.Explicit)]struct Union {[FieldOffset(0)]public KeyboardInput keyboard;[FieldOffset(0)]public MouseInput mouse;}
  [StructLayout(LayoutKind.Sequential)]struct Input {public uint type;public Union data;}
  [StructLayout(LayoutKind.Sequential)]struct POINT {public int X,Y;}
  [StructLayout(LayoutKind.Sequential)]struct RECT {public int Left,Top,Right,Bottom;}
  [DllImport("user32.dll")]static extern uint SendInput(uint count,Input[] inputs,int size);
  [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
  [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr window);
  [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
  [DllImport("user32.dll")]static extern bool ReleaseCapture();
  [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l);
  [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]static extern IntPtr SendCue(IntPtr hwnd,int message,IntPtr w,string text);
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
  [DllImport("user32.dll")]static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);
  [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(POINT pt,uint dwFlags);
  [DllImport("user32.dll")]static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint dwFlags);
  [DllImport("shcore.dll")]static extern int GetDpiForMonitor(IntPtr hmonitor,int dpiType,out uint dpiX,out uint dpiY);
  [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
  int S(int v){return (v*currentDpi+48)/96;}
  static string RecentPath {get{return Path.Combine(HelperConfig.ConfigDir,"recent-emojis.txt");}}
  static int QueryMonitorDpi(IntPtr mon){
    if(mon!=IntPtr.Zero){try{uint dx,dy;if(GetDpiForMonitor(mon,0,out dx,out dy)==0&&dy>0)return (int)dy;}catch{}}
    return 96;
  }
  int DetectDpi(bool useCursor){
    if(useCursor){var c=Cursor.Position;var pt=new POINT{X=c.X,Y=c.Y};int d=QueryMonitorDpi(MonitorFromPoint(pt,2));if(d>0)return d;}
    if(IsHandleCreated){int d=QueryMonitorDpi(MonitorFromWindow(Handle,2));if(d>0)return d;try{uint wd=GetDpiForWindow(Handle);if(wd>0)return (int)wd;}catch{}}
    var c2=Cursor.Position;var pt2=new POINT{X=c2.X,Y=c2.Y};return QueryMonitorDpi(MonitorFromPoint(pt2,2));
  }
  void ClearPictureCache(){foreach(var pic in pictures.Values)pic.Dispose();pictures.Clear();pictureKeys.Clear();}
  void ApplyDpi(int dpi,RECT? suggestedRect){
    if(dpi<=0)dpi=96;
    bool changed=dpi!=currentDpi||titleFont==null;
    currentDpi=dpi;
    if(changed){
      if(titleFont!=null)titleFont.Dispose();
      if(smallFont!=null)smallFont.Dispose();
      if(tinyFont!=null)tinyFont.Dispose();
      if(emojiFont!=null)emojiFont.Dispose();
      float scale=currentDpi/96f;
      titleFont=new Font("Microsoft JhengHei UI",10.5f*scale,FontStyle.Bold,GraphicsUnit.Point);
      smallFont=new Font("Microsoft JhengHei UI",9f*scale,FontStyle.Regular,GraphicsUnit.Point);
      tinyFont=new Font("Microsoft JhengHei UI",8.2f*scale,FontStyle.Regular,GraphicsUnit.Point);
      emojiFont=new Font("Segoe UI Emoji",20f*scale,FontStyle.Regular,GraphicsUnit.Point);
      if(pictureCacheDpi!=currentDpi){ClearPictureCache();pictureCacheDpi=currentDpi;}
    }
    ClosePopup();
    if(suggestedRect.HasValue){
      var r=suggestedRect.Value;
      SetBounds(r.Left,r.Top,S(346),S(472));
    }else{
      ClientSize=new Size(S(346),S(472));
    }
    search.Font=smallFont;
    search.SetBounds(S(26),S(50),S(294),S(22));
    Invalidate();
  }
  void PositionOnActiveMonitor(){
    var c=Cursor.Position;
    var screen=Screen.FromPoint(c)??Screen.PrimaryScreen;
    int dpi=DetectDpi(true);
    ApplyDpi(dpi,null);
    var area=screen.WorkingArea;
    Location=new Point(area.Right-Width-S(24),area.Bottom-Height-S(24));
  }
  void ReloadConfig(){
    var cfg=HelperConfig.Load();
    emojiEnabled=cfg.EmojiEnabled;
    hkModifiers=cfg.EmojiHotkeyModifiers;
    hkKey=cfg.EmojiHotkeyKey;
    emojiSet=cfg.EmojiSet;
    if(loadedSet!=emojiSet){ClearPictureCache();loadedSet=emojiSet;}
    if(IsHandleCreated&&!preview){
      if(hotkeyRegistered){UnregisterHotKey(Handle,Hotkey);hotkeyRegistered=false;}
      if(emojiEnabled)hotkeyRegistered=RegisterHotKey(Handle,Hotkey,0x4000|hkModifiers,hkKey);
      else{hotkeyRegistered=true;if(Visible)Hide();}
    }
    Invalidate();
  }
  void OpenSettings(){
    string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"BopoSettings.exe");
    if(File.Exists(exe))Process.Start(new ProcessStartInfo(exe){WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory});
  }
  static string MakeDisplayLabel(string words){
    if(string.IsNullOrEmpty(words))return "";
    var parts=words.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
    foreach(string p in parts){if(p.Length>0&&p[0]>127)return p;}
    return parts.Length>0?string.Join(" ",parts,0,Math.Min(3,parts.Length)):"";
  }
  static bool AnalyzeSkin(string emoji,out string baseKey,out int singleTone){
    var sb=new StringBuilder(emoji.Length);
    singleTone=0;bool multi=false;
    for(int i=0;i<emoji.Length;i++){
      char c=emoji[i];
      if(c=='\uFE0F')continue;
      if(c=='\uD83C'&&i+1<emoji.Length){
        char n=emoji[i+1];
        if(n>='\uDFFB'&&n<='\uDFFF'){
          int tone=n-'\uDFFB'+1;
          if(singleTone==0)singleTone=tone;
          else if(singleTone!=tone)multi=true;
          i++;
          continue;
        }
      }
      sb.Append(c);
    }
    baseKey=sb.ToString();
    return !multi;
  }
  void LoadRecent(){
    recentIds.Clear();
    try{
      if(File.Exists(RecentPath)){
        foreach(string line in File.ReadAllLines(RecentPath,Encoding.UTF8)){
          int id;if(int.TryParse(line.Trim(),out id)&&byId.ContainsKey(id)&&!recentIds.Contains(id))recentIds.Add(id);
        }
      }
    }catch{}
  }
  void RecordRecent(int id){
    recentIds.Remove(id);
    recentIds.Insert(0,id);
    if(recentIds.Count>MaxRecent)recentIds.RemoveRange(MaxRecent,recentIds.Count-MaxRecent);
    try{
      Directory.CreateDirectory(HelperConfig.ConfigDir);
      var lines=new string[recentIds.Count];
      for(int i=0;i<recentIds.Count;i++)lines[i]=recentIds[i].ToString();
      File.WriteAllLines(RecentPath,lines,new UTF8Encoding(false));
    }catch{}
    if(category=="常用"&&search.Text.Length==0)Filter();
  }
  void LoadCatalog(){
    var raw=new List<Entry>();
    foreach(string line in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"catalog.tsv"),Encoding.UTF8)){
      var fields=line.Split('\t');
      if(fields.Length>=3){
        var e=new Entry {Id=raw.Count,Emoji=fields[0],Words=fields[1],Category=fields[2],DisplayLabel=MakeDisplayLabel(fields[1])};
        raw.Add(e);
        byId[e.Id]=e;
      }
    }
    var byKey=new Dictionary<string,Entry>();
    var skinEntries=new List<Entry>();
    foreach(var e in raw){
      string key;int tone;
      if(!AnalyzeSkin(e.Emoji,out key,out tone))continue;
      if(tone==0){
        all.Add(e);
        if(!byKey.ContainsKey(key))byKey[key]=e;
      }else{
        skinEntries.Add(e);
      }
    }
    foreach(var s in skinEntries){
      string key;int tone;
      AnalyzeSkin(s.Emoji,out key,out tone);
      Entry parent;
      if(byKey.TryGetValue(key,out parent)){
        if(parent.Variants==null){parent.Variants=new List<Entry>();parent.Variants.Add(parent);}
        parent.Variants.Add(s);
      }
    }
    LoadRecent();
  }
  protected override bool ShowWithoutActivation {get{return true;}}
  protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000;return p;}}
  public EmojiBrowser(){
    Text="ㄅㄆMac ㄈ · 表情符號";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=true;TopMost=true;
    AutoScaleMode=AutoScaleMode.None;KeyPreview=true;
    BackColor=Color.FromArgb(30,30,34);DoubleBuffered=true;StartPosition=FormStartPosition.Manual;
    var initCfg=HelperConfig.Load();emojiEnabled=initCfg.EmojiEnabled;hkModifiers=initCfg.EmojiHotkeyModifiers;hkKey=initCfg.EmojiHotkeyKey;emojiSet=initCfg.EmojiSet;loadedSet=emojiSet;
    LoadCatalog();
    search.BorderStyle=BorderStyle.None;search.BackColor=Color.FromArgb(44,44,50);search.ForeColor=Color.White;search.AccessibleName="搜尋表情符號（中文或英文）";
    search.TextChanged+=delegate{Filter();};search.MouseDown+=delegate{ClosePopup();SetForegroundWindow(Handle);search.Focus();};
    search.KeyDown+=OnNavKeyDown;
    Controls.Add(search);
    PositionOnActiveMonitor();
    SendCue(search.Handle,0x1501,new IntPtr(1),"搜尋：貓、開心、愛心…");
    Shown+=delegate{if(Array.IndexOf(Environment.GetCommandLineArgs(),"--hidden")>=0)Hide();};
    focusTimer.Tick+=delegate{IntPtr current=GetForegroundWindow();if(current!=IntPtr.Zero&&current!=Handle)editor=current;if(Visible){int monDpi=DetectDpi(false);if(monDpi!=currentDpi)ApplyDpi(monDpi,null);}};focusTimer.Start();
    refreshTimer.Tick+=delegate{if(Visible)Invalidate();};refreshTimer.Start();
    holdTimer.Tick+=delegate{holdTimer.Stop();if(pressIndex>=0&&pressIndex<shown.Count&&shown[pressIndex].Variants!=null){holdTriggered=true;OpenPopup(pressIndex);}};
    reloadTimer.Tick+=delegate{reloadTimer.Stop();ReloadConfig();};
    try{
      Directory.CreateDirectory(HelperConfig.ConfigDir);
      watcher=new FileSystemWatcher(HelperConfig.ConfigDir,"helpers.json");
      watcher.NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.CreationTime|NotifyFilters.FileName;
      FileSystemEventHandler onChange=delegate{try{BeginInvoke((MethodInvoker)delegate{reloadTimer.Stop();reloadTimer.Start();});}catch{}};
      watcher.Changed+=onChange;watcher.Created+=onChange;watcher.Renamed+=delegate{try{BeginInvoke((MethodInvoker)delegate{reloadTimer.Stop();reloadTimer.Start();});}catch{}};
      watcher.EnableRaisingEvents=true;
    }catch{}
    KeyDown+=OnNavKeyDown;
    MouseMove+=delegate(object sender,MouseEventArgs e){
      int nextHdr=e.Y<S(38)?(e.X>Width-S(38)?1:(e.X>Width-S(66)?2:0)):0;
      if(nextHdr!=headerHover){headerHover=nextHdr;tips.SetToolTip(this,nextHdr==2?"輸入法設定":(nextHdr==1?"隱藏":""));Invalidate();}
      if(popupEntry!=null){
        int ph=HitPopup(e.Location);
        if(ph!=popupHover){popupHover=ph;Invalidate();}
        return;
      }
      int next=Hit(e.Location);
      if(pressIndex>=0&&next!=pressIndex)holdTimer.Stop();
      if(next!=hover){hover=next;Invalidate();}
    };
    MouseLeave+=delegate{hover=-1;popupHover=-1;headerHover=0;holdTimer.Stop();Invalidate();};
    MouseWheel+=delegate(object sender,MouseEventArgs e){ClosePopup();ChangePage(e.Delta<0?1:-1);};
    MouseDown+=delegate(object sender,MouseEventArgs e){
      if(popupEntry!=null){
        if(e.Button==MouseButtons.Left){
          int ph=HitPopup(e.Location);
          if(ph>=0){
            popupEntry.SelectedVariant=ph;
            var chosen=popupEntry.Variants[ph];
            ClosePopup();
            CommitEmoji(chosen.Id);
            return;
          }
        }
        ClosePopup();
        if(e.Button==MouseButtons.Right)return;
      }
      if(e.Button==MouseButtons.Right){
        int rItem=Hit(e.Location);
        if(rItem>=0&&shown[rItem].Variants!=null&&shown[rItem].Variants.Count>1)OpenPopup(rItem);
        return;
      }
      if(e.Button!=MouseButtons.Left)return;
      if(e.Y<S(38)){
        if(e.X>Width-S(38)){ClosePopup();Hide();}
        else if(e.X>Width-S(66)){ClosePopup();OpenSettings();}
        else{ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}
        return;
      }
      if(e.Y>=S(82)&&e.Y<S(138)){int col=(e.X-S(10))/S(54),row=(e.Y-S(82))/S(27),index=row*6+col;if(e.X>=S(10)&&col<6&&index<categories.Length){category=categories[index];Filter();}return;}
      if(e.Y>=Height-S(40)){if(e.X>Width-S(44))ChangePage(1);else if(e.X>Width-S(84))ChangePage(-1);return;}
      int item=Hit(e.Location);
      if(item>=0){
        pressIndex=item;holdTriggered=false;kbIndex=item;
        if(shown[item].Variants!=null&&shown[item].Variants.Count>1)holdTimer.Start();
      }
    };
    MouseUp+=delegate(object sender,MouseEventArgs e){
      if(e.Button!=MouseButtons.Left)return;
      holdTimer.Stop();
      if(pressIndex>=0&&!holdTriggered){
        int upItem=Hit(e.Location);
        if(upItem==pressIndex&&upItem<shown.Count)CommitEmoji(shown[upItem].Active.Id);
      }
      pressIndex=-1;holdTriggered=false;
    };
    Filter();
  }
  void OnNavKeyDown(object sender,KeyEventArgs e){
    if(e.KeyCode==Keys.Escape){
      e.Handled=true;e.SuppressKeyPress=true;
      if(popupEntry!=null)ClosePopup();
      else Hide();
      return;
    }
    if(shown.Count==0)return;
    if(e.KeyCode==Keys.PageDown){e.Handled=true;ChangePage(1);kbIndex=page*PageSize;Invalidate();return;}
    if(e.KeyCode==Keys.PageUp){e.Handled=true;ChangePage(-1);kbIndex=page*PageSize;Invalidate();return;}
    if(e.KeyCode==Keys.Enter&&kbIndex>=0&&kbIndex<shown.Count){
      e.Handled=true;e.SuppressKeyPress=true;
      CommitEmoji(shown[kbIndex].Active.Id);
      return;
    }
    int delta=0;
    if(e.KeyCode==Keys.Right&&(!search.Focused||kbIndex>=0))delta=1;
    else if(e.KeyCode==Keys.Left&&(!search.Focused||kbIndex>=0))delta=-1;
    else if(e.KeyCode==Keys.Down)delta=kbIndex<0?0:7;
    else if(e.KeyCode==Keys.Up&&kbIndex>=0)delta=-7;
    else return;
    e.Handled=true;e.SuppressKeyPress=true;
    if(kbIndex<0)kbIndex=page*PageSize;
    else{
      int next=kbIndex+delta;
      if(next>=0&&next<shown.Count){
        kbIndex=next;
        page=kbIndex/PageSize;
      }
    }
    Invalidate();
  }
  void CommitEmoji(int id){RecordRecent(id);Insert(id);}
  void OpenPopup(int index){
    var entry=shown[index];
    if(entry.Variants==null||entry.Variants.Count<=1)return;
    popupEntry=entry;popupHover=-1;
    int n=index-page*PageSize,col=n%7,row=n/7;
    int cellX=S(BaseLeftPad)+col*S(BaseCell),cellY=S(BaseTopPad)+row*S(BaseCell);
    int itemSz=S(38),pad=S(6),w=entry.Variants.Count*itemSz+pad*2,h=itemSz+pad*2;
    int px=cellX+S(43)/2-w/2;
    if(px<S(8))px=S(8);
    if(px+w>Width-S(8))px=Width-S(8)-w;
    int py=cellY-h-S(6);
    if(py<S(40))py=cellY+S(43)+S(6);
    popupRect=new Rectangle(px,py,w,h);
    Invalidate();
  }
  void ClosePopup(){if(popupEntry!=null){popupEntry=null;popupHover=-1;Invalidate();}}
  int HitPopup(Point p){
    if(popupEntry==null||!popupRect.Contains(p))return -1;
    int pad=S(6),itemSz=S(38);
    int idx=(p.X-popupRect.X-pad)/itemSz;
    if(p.X<popupRect.X+pad||p.Y<popupRect.Y+pad||p.Y>=popupRect.Bottom-pad||idx<0||idx>=popupEntry.Variants.Count)return -1;
    return idx;
  }
  void Filter(){
    ClosePopup();shown.Clear();
    if(category=="常用"&&search.Text.Length==0){
      var added=new HashSet<int>();
      foreach(int rid in recentIds){
        Entry re;
        if(byId.TryGetValue(rid,out re)&&added.Add(re.Id))shown.Add(re);
      }
      foreach(var entry in all){
        if(entry.Id<27&&added.Add(entry.Id))shown.Add(entry);
      }
    }else{
      foreach(var entry in all){
        bool matches=category=="全部"||(category=="常用"?entry.Id<27:entry.Category==category);
        if(matches&&(search.Text.Length==0||entry.Words.IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0||entry.Emoji.Contains(search.Text)))shown.Add(entry);
      }
    }
    page=0;hover=-1;kbIndex=-1;Invalidate();
  }
  void ChangePage(int amount){int next=Math.Max(0,Math.Min(Math.Max(0,(shown.Count-1)/PageSize),page+amount));if(page!=next){page=next;hover=-1;Invalidate();}}
  protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);hotkeyRegistered=preview||!emojiEnabled||RegisterHotKey(Handle,Hotkey,0x4000|hkModifiers,hkKey);int corner=2;DwmSetWindowAttribute(Handle,33,ref corner,4);}
  protected override void WndProc(ref Message m){
    if(m.Msg==0x02E0){int newDpi=(short)(m.WParam.ToInt64()&0xFFFF);RECT suggested=(RECT)Marshal.PtrToStructure(m.LParam,typeof(RECT));ApplyDpi(newDpi,suggested);m.Result=IntPtr.Zero;return;}
    if(m.Msg==0x21){var point=PointToClient(Cursor.Position);m.Result=new IntPtr(point.Y>=S(42)&&point.Y<=S(76)?1:3);return;}
    if(m.Msg==0x312&&m.WParam.ToInt32()==Hotkey){if(Visible){ClosePopup();Hide();}else{PositionOnActiveMonitor();Show();}return;}
    base.WndProc(ref m);
  }
  int Hit(Point p){int leftPad=S(BaseLeftPad),topPad=S(BaseTopPad),cell=S(BaseCell);int col=(p.X-leftPad)/cell,row=(p.Y-topPad)/cell;if(p.X<leftPad||p.Y<topPad||col>=7||row>=6)return -1;int index=page*PageSize+row*7+col;return index<shown.Count?index:-1;}
  static GraphicsPath Round(Rectangle r,int radius){var p=new GraphicsPath();int d=Math.Max(2,radius*2);p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
  string ResolveImagePath(int id){
    if(emojiSet=="system")return null;
    if(emojiSet!="noto"){
      string p1=Path.Combine(HelperConfig.PacksRoot,emojiSet,id+".png");
      if(File.Exists(p1))return p1;
      string p2=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"EmojiPacks",emojiSet,id+".png");
      if(File.Exists(p2))return p2;
    }
    string p3=Path.Combine(HelperConfig.PacksRoot,"noto",id+".png");
    if(File.Exists(p3))return p3;
    string p4=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Emoji",id+".png");
    return File.Exists(p4)?p4:null;
  }
  Image Picture(int id){
    Image image;
    if(pictures.TryGetValue(id,out image))return image;
    string path=ResolveImagePath(id);
    if(path==null)return null;
    int sz=Math.Max(40,S(40));
    try{
      using(var source=Image.FromFile(path)){
        var small=new Bitmap(sz,sz);
        using(var g=Graphics.FromImage(small)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(source,0,0,sz,sz);}
        if(pictures.Count>=MaxCachedPictures){
          int oldest=pictureKeys.Dequeue();
          Image oldImg;
          if(pictures.TryGetValue(oldest,out oldImg)){pictures.Remove(oldest);oldImg.Dispose();}
        }
        pictureKeys.Enqueue(id);
        pictures[id]=small;
        return small;
      }
    }catch{return null;}
  }
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    using(var outline=Round(new Rectangle(0,0,Width-1,Height-1),S(13)))using(var pen=new Pen(Color.FromArgb(68,68,76)))g.DrawPath(pen,outline);
    using(var white=new SolidBrush(Color.FromArgb(242,242,246)))g.DrawString("表情符號",titleFont,white,S(15),S(12));
    if(headerHover==2)using(var hp=Round(new Rectangle(Width-S(64),S(7),S(26),S(26)),S(7)))using(var hb=new SolidBrush(Color.FromArgb(54,54,62)))g.FillPath(hb,hp);
    if(headerHover==1)using(var hp=Round(new Rectangle(Width-S(34),S(7),S(26),S(26)),S(7)))using(var hb=new SolidBrush(Color.FromArgb(54,54,62)))g.FillPath(hb,hp);
    using(var gray=new SolidBrush(Color.FromArgb(165,165,176))){g.DrawString("⚙",smallFont,gray,Width-S(57),S(12));g.DrawString("×",titleFont,gray,Width-S(28),S(9));}
    using(var path=Round(new Rectangle(S(14),S(43),S(318),S(34)),S(9)))using(var brush=new SolidBrush(Color.FromArgb(44,44,50)))using(var sPen=new Pen(Color.FromArgb(search.Focused?95:58,search.Focused?145:58,search.Focused?230:66))){g.FillPath(brush,path);g.DrawPath(sPen,path);}
    if(search.Text.Length==0&&!search.Focused)using(var gray=new SolidBrush(Color.FromArgb(150,150,162)))g.DrawString("搜尋：貓、開心、愛心…",smallFont,gray,S(26),S(50));
    for(int i=0;i<categories.Length;i++){
      var r=new Rectangle(S(11)+i%6*S(54),S(84)+i/6*S(27),S(50),S(23));
      bool active=categories[i]==category;
      if(active)using(var path=Round(r,S(7)))using(var brush=new SolidBrush(Color.FromArgb(64,64,74)))g.FillPath(brush,path);
      using(var text=new SolidBrush(active?Color.White:Color.FromArgb(168,168,180)))g.DrawString(categories[i],smallFont,text,r.X+S(10),r.Y+S(3));
    }
    using(var div=new Pen(Color.FromArgb(46,46,52)))g.DrawLine(div,S(14),S(141),Width-S(14),S(141));
    int leftPad=S(BaseLeftPad),topPad=S(BaseTopPad),cell=S(BaseCell);
    for(int n=0;n<PageSize&&page*PageSize+n<shown.Count;n++){
      int index=page*PageSize+n;Entry entry=shown[index],active=entry.Active;
      var r=new Rectangle(leftPad+n%7*cell,topPad+n/7*cell,S(43),S(43));
      bool isHover=(index==hover&&popupEntry==null),isKb=(index==kbIndex&&popupEntry==null);
      if(isHover||isKb){
        using(var path=Round(r,S(9)))using(var brush=new SolidBrush(Color.FromArgb(isHover?56:48,56,66)))g.FillPath(brush,path);
        if(isKb)using(var path=Round(r,S(9)))using(var kpen=new Pen(Color.FromArgb(88,150,255),1.2f))g.DrawPath(kpen,path);
      }
      Image picture=Picture(active.Id);
      if(picture!=null)g.DrawImage(picture,r.X+S(5),r.Y+S(5),S(33),S(33));
      else g.DrawString(active.Emoji,emojiFont,Brushes.White,r.X+S(1),r.Y+S(1));
      if(entry.Variants!=null&&entry.Variants.Count>1){
        int tri=Math.Max(4,S(5));
        var pts=new Point[]{new Point(r.Right-S(3),r.Bottom-S(3)),new Point(r.Right-S(3)-tri,r.Bottom-S(3)),new Point(r.Right-S(3),r.Bottom-S(3)-tri)};
        using(var mark=new SolidBrush(Color.FromArgb(135,135,148)))g.FillPolygon(mark,pts);
      }
    }
    if(shown.Count==0)g.DrawString("找不到符合的表情符號",smallFont,Brushes.LightGray,S(92),S(240));
    if(!hotkeyRegistered&&emojiEnabled)g.DrawString(HelperConfig.FormatHotkey(hkModifiers,hkKey)+" 已被其他程式占用",tinyFont,Brushes.Orange,S(14),Height-S(50));
    using(var div=new Pen(Color.FromArgb(46,46,52)))g.DrawLine(div,S(14),Height-S(36),Width-S(14),Height-S(36));
    int previewIdx=popupEntry!=null&&popupHover>=0?-1:(hover>=0?hover:kbIndex);
    string statusText=previewIdx>=0&&previewIdx<shown.Count?(shown[previewIdx].Active.Emoji+"  "+shown[previewIdx].Active.DisplayLabel):(shown.Count+" 個  ·  "+(page+1)+" / "+Math.Max(1,(shown.Count+PageSize-1)/PageSize));
    using(var sBrush=new SolidBrush(previewIdx>=0?Color.FromArgb(228,228,236):Color.FromArgb(148,148,160)))g.DrawString(statusText,tinyFont,sBrush,S(14),Height-S(26));
    using(var pBrush=new SolidBrush(Color.FromArgb(180,180,192))){
      using(var pBg=Round(new Rectangle(Width-S(74),Height-S(30),S(26),S(22)),S(6)))using(var pb=new SolidBrush(Color.FromArgb(44,44,52)))g.FillPath(pb,pBg);
      using(var nBg=Round(new Rectangle(Width-S(42),Height-S(30),S(26),S(22)),S(6)))using(var nb=new SolidBrush(Color.FromArgb(44,44,52)))g.FillPath(nb,nBg);
      g.DrawString("‹",smallFont,pBrush,Width-S(65),Height-S(28));
      g.DrawString("›",smallFont,pBrush,Width-S(33),Height-S(28));
    }
    if(popupEntry!=null){
      using(var bg=Round(popupRect,S(10)))using(var brush=new SolidBrush(Color.FromArgb(42,42,50)))using(var pen=new Pen(Color.FromArgb(98,98,112),1.2f)){
        g.FillPath(brush,bg);g.DrawPath(pen,bg);
      }
      int pad=S(6),itemSz=S(38);
      for(int i=0;i<popupEntry.Variants.Count;i++){
        var v=popupEntry.Variants[i];
        var vr=new Rectangle(popupRect.X+pad+i*itemSz,popupRect.Y+pad,itemSz,itemSz);
        if(i==popupHover||i==popupEntry.SelectedVariant)using(var hp=Round(vr,S(7)))using(var hb=new SolidBrush(Color.FromArgb(i==popupHover?78:60,80,94)))g.FillPath(hb,hp);
        Image pic=Picture(v.Id);
        if(pic!=null)g.DrawImage(pic,vr.X+S(4),vr.Y+S(4),S(30),S(30));
        else g.DrawString(v.Emoji,emojiFont,Brushes.White,vr.X,vr.Y);
      }
    }
  }
  void Insert(int index){if(GetForegroundWindow()==Handle){if(editor==IntPtr.Zero||!IsWindow(editor)||!SetForegroundWindow(editor))return;}var input=new Input[4];for(int i=0;i<4;i++){input[i].type=1;input[i].data.keyboard.key=(ushort)(i<2?131:130);input[i].data.keyboard.scan=(ushort)(i<2?index/128:index%128+1);input[i].data.keyboard.flags=(uint)(i%2==0?0:2);input[i].data.keyboard.extra=new UIntPtr(0x4D434250);}if(SendInput(4,input,Marshal.SizeOf(typeof(Input)))!=4)tips.Show("無法插入：目標程式可能以系統管理員執行。",this,S(12),Height-S(48),3500);}
  protected override void Dispose(bool disposing){if(disposing){if(watcher!=null)watcher.Dispose();focusTimer.Dispose();refreshTimer.Dispose();holdTimer.Dispose();reloadTimer.Dispose();if(hotkeyRegistered&&!preview&&emojiEnabled)UnregisterHotKey(Handle,Hotkey);ClearPictureCache();if(titleFont!=null)titleFont.Dispose();if(smallFont!=null)smallFont.Dispose();if(tinyFont!=null)tinyFont.Dispose();if(emojiFont!=null)emojiFont.Dispose();tips.Dispose();}base.Dispose(disposing);}
  [STAThread]public static void Main(){bool created;using(var mutex=new Mutex(true,Array.IndexOf(Environment.GetCommandLineArgs(),"--preview")>=0?"Local\\BopoMacFoPalettePreview":"Local\\McBopomofoEmojiPalette",out created)){if(!created)return;try{SetThreadDpiAwarenessContext(new IntPtr(-4));}catch{try{SetProcessDPIAware();}catch{}}Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(var form=new EmojiBrowser())Application.Run(form);}}
}
