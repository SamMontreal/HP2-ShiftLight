using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("HP2 ShiftLight")]
[assembly: System.Reflection.AssemblyVersion("1.8.8.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.8.8.0")]

namespace HP2ShiftLight
{
    // A layered window with WS_EX_TRANSPARENT passes mouse input through to
    // the game, including when the two windows live on different UI threads.
    internal class RaceOverlay : Form
    {
        private const int WS_EX_TRANSPARENT=0x20, WS_EX_TOOLWINDOW=0x80,
            WS_EX_LAYERED=0x80000, WS_EX_NOACTIVATE=0x08000000;

        protected RaceOverlay()
        {
            FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None; ShowInTaskbar=false; DoubleBuffered=true;
        }

        [DllImport("user32")]
        private static extern bool SetWindowPos(IntPtr window,IntPtr order,int x,int y,int cx,int cy,uint flags);
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // Form.SetVisibleCore explicitly requests keyboard focus when TopMost
            // is true. Set the native z-order without activating the form instead.
            const uint SWP_NOSIZE=1, SWP_NOMOVE=2, SWP_NOACTIVATE=0x10;
            SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,SWP_NOSIZE|SWP_NOMOVE|SWP_NOACTIVATE);
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get {
                var p=base.CreateParams;
                p.ExStyle|=WS_EX_NOACTIVATE|WS_EX_TRANSPARENT|WS_EX_LAYERED|WS_EX_TOOLWINDOW;
                return p;
            }
        }
        protected override void WndProc(ref Message m)
        {
            const int WM_MOUSEACTIVATE=0x21, MA_NOACTIVATE=3;
            if (m.Msg==WM_MOUSEACTIVATE) { m.Result=(IntPtr)MA_NOACTIVATE; return; }
            base.WndProc(ref m);
        }
    }

    internal sealed class BannerMotion
    {
        private PointF previous, older, display;
        private float bannerY;
        private int verticalDirection;
        private long verticalSince;
        private PointF lastLamp;
        private Rectangle view;
        private int car, gear;
        private double sampleTime;
        private long lastMove, lastGood, adviceSince;
        private ShiftAdvice pending, shown;
        private static float Middle(float a,float b,float c) {
            return Math.Max(Math.Min(a,b), Math.Min(Math.Max(a,b),c));
        }
        public bool Update(Rectangle area,float scale,long now,ref Reading row,out PointF position)
        {
            position=display;
            if (!row.Driving || (!row.LeftVisible && !(row.LampTransient && car==row.Car && now-lastGood<80))) {
                car=0; return false;
            }
            bool reset=car!=row.Car || view!=area || row.RaceTime<sampleTime-.01 || now-lastGood>180;
            if (!row.LeftVisible && reset) { car=0;return false; }
            PointF raw=new PointF(row.LeftLamp.X*area.Width,row.LeftLamp.Y*area.Height);
            bool changed=row.LeftVisible && (row.RaceTime!=sampleTime || row.LeftLamp!=lastLamp);
            if (reset) {
                car=row.Car; view=area; older=previous=display=raw;
                bannerY=raw.Y; verticalDirection=0; verticalSince=now;
                pending=shown=ShiftAdvice.None; gear=row.Gear; adviceSince=now;
            } else if(row.LeftVisible) {
                if(changed) {
                    PointF target=new PointF(Middle(raw.X,previous.X,older.X),Middle(raw.Y,previous.Y,older.Y));
                    older=previous;previous=raw;
                    float dx=target.X-display.X, dy=target.Y-display.Y;
                    double length=Math.Sqrt(dx*dx+dy*dy)/scale;
                    if (length>1.5) {
                        // Remove high-frequency camera/physics phase noise while following a real turn promptly.
                        double tau=length<8?60:length<27?34:15;
                        float step=(float)((1-Math.Exp(-Math.Min(90,now-lastMove)/tau))*(1-1.2/length));
                        display.X+=dx*step;display.Y+=dy*step;
                    }
                    // Filter brief bumps before moving the label vertically.
                    float error=target.Y-bannerY, deadband=3.5f*scale;
                    int direction=Math.Abs(error)>deadband ? Math.Sign(error) : 0;
                    if(direction!=verticalDirection) {verticalDirection=direction;verticalSince=now;}
                    if(direction!=0 && now-verticalSince>=160) {
                        double dt=Math.Min(90,now-lastMove)*.001;
                        double step=Math.Min(30*scale*dt,(Math.Abs(error)-deadband)*(1-Math.Exp(-dt/.24)));
                        bannerY+=(float)(direction*step);
                    }
                    // Bound the lag through a turn or camera change.
                    float slack=9*scale;
                    bannerY=Math.Max(target.Y-slack,Math.Min(target.Y+slack,bannerY));
                    display.X=Math.Max(target.X-slack,Math.Min(target.X+slack,display.X));
                }
            }
            if (row.LeftVisible) {
                lastLamp=row.LeftLamp;
                if(reset || changed) lastMove=now;
                lastGood=now;sampleTime=row.RaceTime;
            }
            if (gear!=row.Gear) { gear=row.Gear;shown=pending=ShiftAdvice.None;adviceSince=now; }
            if(row.Advice!=pending) { pending=row.Advice;adviceSince=now; }
            if (now-adviceSince >= (pending==ShiftAdvice.None?85:45)) shown=pending;
            row.Advice=shown;
            position=new PointF(display.X/area.Width,bannerY/area.Height);
            return true;
        }
    }

    internal sealed class WorldMark : RaceOverlay
    {
        internal enum Kind { Gear, Aircraft }
        private readonly Kind kind;
        private readonly Font numeral=new Font("Bahnschrift",19,FontStyle.Bold|FontStyle.Italic,GraphicsUnit.Pixel);
        private readonly LayeredSurface surface=new LayeredSurface();
        private Rectangle presented;
        internal static readonly Color Up=Color.FromArgb(255,75,66), Down=Color.FromArgb(62,236,132);
        private PointF anchor;
        private Point labelOffset;
        private float scale=1;
        private Reading current;
        internal WorldMark(Kind kind) {
            this.kind=kind;
            Text=kind==Kind.Aircraft?"HP2 空中预警":"HP2 尾灯";
        }
        internal void Track(Form owner,Rectangle area,PointF uv,bool visible,float zoom,Reading row)
        {
            if(!visible || area.Width<2 || area.Height<2) { if(Visible) Hide(); return; }
            bool gear=kind==Kind.Gear;
            int w=(int)Math.Ceiling((gear?112:104)*zoom),h=(int)Math.Ceiling((gear?70:68)*zoom);
            int x=area.Left+(int)Math.Round(uv.X*area.Width),y=area.Top+(int)Math.Round(uv.Y*area.Height);
            int dx=(int)Math.Round((gear?107:52)*zoom),dy=(int)Math.Round((gear?64:61)*zoom);
            int left=Math.Max(area.Left,Math.Min(area.Right-w,x-dx));
            int top=Math.Max(area.Top,Math.Min(area.Bottom-h,y-dy));
            Rectangle label=new Rectangle(left,top,w,h);
            Rectangle content=label;
            PointF next=PointF.Empty;
            if(!gear) {
                int pad=(int)Math.Ceiling(3*zoom);
                content=Rectangle.Union(label,new Rectangle(x-pad,y-pad,2*pad+1,2*pad+1));
                next=new PointF((x-left)/zoom,(y-top)/zoom);
            }
            Rectangle rect=Rectangle.Intersect(area,content);
            Point offset=new Point(left-rect.Left,top-rect.Top);
            bool repaint=!Visible || current.Gear!=row.Gear || current.Advice!=row.Advice ||
                current.Air.Preset!=row.Air.Preset || current.Air.Status!=row.Air.Status || anchor!=next || scale!=zoom || offset!=labelOffset;
            scale=zoom; anchor=next; current=row;labelOffset=offset;
            if(!repaint && presented==rect) return;
            if(repaint || presented.Size!=rect.Size) {
                surface.Ensure(rect.Size);
                using(Graphics g=Graphics.FromImage(surface.Pixels)) {
                    g.Clear(Color.Transparent);
                    g.TranslateTransform(labelOffset.X,labelOffset.Y);
                    g.ScaleTransform(scale,scale);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    DrawMark(g,kind,anchor,current,numeral);
                }
            }
            if(surface.Present(Handle,rect)) {
                presented=rect;
                if(!Visible) Show(owner);
            } else {
                presented=Rectangle.Empty;
                if(Visible) Hide();
            }
        }
        internal static PointF[] Triangle(float x,float y,float side,bool down)
        {
            float h=side*.866025404f;
            return new[]{new PointF(x,y+(down?2:-2)*h/3),new PointF(x-side/2,y+(down?-1:1)*h/3),
                         new PointF(x+side/2,y+(down?-1:1)*h/3)};
        }
        internal static void Number(Graphics g,string text,Font font,Color c,float x,float y)
        {
            using(var b=new SolidBrush(c))
            using(var sf=new StringFormat(StringFormat.GenericTypographic){Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                g.DrawString(text,font,b,x,y,sf);
        }
        internal static void DrawMark(Graphics g,Kind kind,PointF anchor,Reading row,Font numeral)
        {
            if(kind==Kind.Gear) {
                DrawGear(g,row,numeral);
                return;
            }
            AirIcons.Draw(g,anchor,row.Air);
        }
        private static void DrawGear(Graphics g,Reading row,Font numeral)
        {
            const float gearX=27, cueX=55, midY=30.5f;
            using(var shadow=new Pen(HudTheme.Base,3))
            using(var silver=new Pen(HudTheme.Silver,1.25f))
            using(var outline=HudTheme.Outline(3,19,75,23,5))
            using(var fill=new LinearGradientBrush(new PointF(0,19),new PointF(0,42),
                                                   Color.FromArgb(71,76,79),Color.FromArgb(24,28,30))) {
                g.FillPath(fill,outline); g.DrawPath(shadow,outline); g.DrawPath(silver,outline);
            }
            string gear=row.Gear<0?"R":row.Gear==0?"N":row.Gear.ToString(CultureInfo.InvariantCulture);
            Number(g,gear,numeral,HudTheme.White,gearX,midY);
            if(row.Advice==ShiftAdvice.Up || row.Advice==ShiftAdvice.Down) {
                bool down=row.Advice==ShiftAdvice.Down;
                const float side=15;
                float offset=side*.866025404f/6;
                PointF[] cue=Triangle(cueX,midY+(down?-offset:offset),side,down);
                using(var signal=new SolidBrush(down?Down:Up))
                using(var edge=new Pen(HudTheme.Base,1.5f)) {
                    g.FillPolygon(signal,cue); g.DrawPolygon(edge,cue);
                }
            }
        }
        protected override void Dispose(bool disposing){if(disposing){surface.Dispose();numeral.Dispose();}base.Dispose(disposing);}
    }

    internal sealed class Gauge : RaceOverlay
    {
        [StructLayout(LayoutKind.Sequential)] private struct Rect {public int L,T,R,B;}
        [DllImport("user32")] private static extern bool GetClientRect(IntPtr w,out Rect r);
        [DllImport("user32")] private static extern bool ClientToScreen(IntPtr w,ref Point p);
        [DllImport("user32")] private static extern bool IsIconic(IntPtr w);
        [DllImport("user32")] private static extern bool SetProcessDPIAware();
        [DllImport("user32")] private static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        private readonly BannerMotion bannerMotion=new BannerMotion();
        private readonly Telemetry telemetry;
        private readonly WorldMark gearMark=new WorldMark(WorldMark.Kind.Gear), air=new WorldMark(WorldMark.Kind.Aircraft);
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        private readonly Font label=new Font("Bahnschrift",12,FontStyle.Bold,GraphicsUnit.Pixel);
        private readonly Font values=new Font("Bahnschrift",15,FontStyle.Bold,GraphicsUnit.Pixel);
        private const int W=236,H=51;
        private Rectangle area;
        private IntPtr gameWindow;
        private long nextCheck,nextConfig;
        private bool wide=true;
        private string lastConfigPath;
        private DateTime lastConfigWrite;
        private float zoom=1;
        private Reading current;
        internal Gauge(string dir) {
            telemetry=new Telemetry(dir);
            Text="HP2 驾驶仪表"; BackColor=HudTheme.Base; Opacity=0; ClientSize=new Size(W,H);
            timer.Interval=15;timer.Tick+=UpdateGauge;timer.Start();
        }
        internal static Rectangle Picture(Rectangle client,bool wide) {
            if(client.Width<=0 || client.Height<=0)return Rectangle.Empty;
            double ratio=(double)client.Width/client.Height;
            double aspect=wide && ratio>=1.58?Math.Min(4,ratio):4.0/3;
            int w=Math.Min(client.Width,(int)Math.Round(client.Height*aspect));
            int h=Math.Min(client.Height,(int)Math.Round(client.Width/aspect));
            return new Rectangle(client.Left+(client.Width-w)/2,client.Top+(client.Height-h)/2,w,h);
        }
        private void UpdateGameBounds() {
            gameWindow=telemetry.GameWindow; area=Rectangle.Empty;
            Rect r;Point origin=Point.Empty;
            if(gameWindow==IntPtr.Zero || IsIconic(gameWindow) || !GetClientRect(gameWindow,out r) || !ClientToScreen(gameWindow,ref origin)) return;
            if(clock.ElapsedMilliseconds>=nextConfig) {
                nextConfig=clock.ElapsedMilliseconds+1500;
                string cfg=telemetry.ConfigPath;
                if(!String.IsNullOrEmpty(cfg)) try {
                    DateTime changed=System.IO.File.GetLastWriteTimeUtc(cfg);
                    if(cfg!=lastConfigPath || changed!=lastConfigWrite) {
                        lastConfigPath=cfg;lastConfigWrite=changed;
                        foreach(string l in System.IO.File.ReadLines(cfg)) {
                            string[] kv=l.Split(';')[0].Split('=');
                            if(kv.Length==2 && kv[0].Trim()=="aspect") {wide=kv[1].Trim()!="0";break;}
                        }
                    }
                } catch(System.IO.IOException) {} catch(UnauthorizedAccessException) {}
            }
            area=Picture(new Rectangle(origin.X,origin.Y,r.R-r.L,r.B-r.T),wide);
            zoom=Math.Max(.62f,Math.Min(2.8f,area.Height/900f));
            int w=(int)Math.Ceiling(W*zoom),h=(int)Math.Ceiling(H*zoom);
            Rectangle bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Bottom-h-(int)Math.Round(14*zoom),w,h);
            if(Bounds!=bounds) {
                Bounds=bounds; Region old=Region;
                using(var outline=HudTheme.Outline(0,0,w,h,9*zoom)) Region=new Region(outline);
                if(old!=null)old.Dispose();
                Invalidate();
            }
        }
        internal void DisplayReading(Reading row) {
            bool redraw=row.Driving!=current.Driving || row.HasG!=current.HasG ||
                Math.Round(row.LateralG,2)!=Math.Round(current.LateralG,2);
            current=row; if(redraw)Invalidate();
        }
        private void UpdateGauge(object sender,EventArgs e) {
            Reading row=telemetry.Poll(); if(telemetry.GameEnded){Close();return;}
            if(clock.ElapsedMilliseconds>=nextCheck){nextCheck=clock.ElapsedMilliseconds+120;UpdateGameBounds();}
            DisplayReading(row);
            bool live=row.Driving && !area.IsEmpty;
            if(live) {
                IntPtr fg=GetForegroundWindow(); uint fp,gp;
                if(fg!=IntPtr.Zero && GetWindowThreadProcessId(fg,out fp)!=0 && GetWindowThreadProcessId(gameWindow,out gp)!=0 && fp!=gp)live=false;
            }
            double opacity=live?.96:0;if(Opacity!=opacity)Opacity=opacity;
            PointF lamp=PointF.Empty;
            Reading banner=live?row:new Reading();
            bool visible=bannerMotion.Update(area,zoom,clock.ElapsedMilliseconds,ref banner,out lamp);
            gearMark.Track(this,area,lamp,visible,zoom,banner);
            air.Track(this,area,row.Air.Screen,live && row.Air.OnScreen && row.Air.Committed,zoom,row);
        }
        internal static string G(double magnitude){return magnitude.ToString("0.00",CultureInfo.InvariantCulture)+"G";}
        private static void TextAt(Graphics g,string text,Font font,Color color,float x,float y) {
            using(var brush=new SolidBrush(color))g.DrawString(text,font,brush,x,y,StringFormat.GenericTypographic);
        }
        protected override void OnPaint(PaintEventArgs e) {
            Graphics g=e.Graphics;g.ScaleTransform(zoom,zoom);g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            HudTheme.Frame(g,W,H,HudTheme.Base,HudTheme.Orange);
            TextAt(g,"L",label,HudTheme.Silver,15,7);
            TextAt(g,"R",label,HudTheme.Silver,212,7);
            string currentG=current.HasG?G(Math.Abs(current.LateralG)):"—";
            WorldMark.Number(g,currentG,values,HudTheme.Orange,118,14);
            const float cx=118,span=102,y=29;
            const double range=2.0;
            float fill=(float)(Math.Max(-1,Math.Min(1,current.LateralG/range))*span);
            using(var baseBar=new SolidBrush(Color.FromArgb(74,77,77)))
            using(var load=new SolidBrush(HudTheme.Orange))
            using(var tick=new Pen(HudTheme.Silver,1)) {
                g.FillRectangle(baseBar,cx-span,y,span*2,7);
                if(current.HasG && Math.Abs(fill)>.01)g.FillRectangle(load,cx+Math.Min(0,fill),y,Math.Abs(fill),7);
                for(int i=-4;i<=4;i++)g.DrawLine(tick,cx+i*span/4,y+8,cx+i*span/4,y+(i==0?13:10));
                g.DrawLine(tick,cx,y-3,cx,y+8);
            }
        }
        protected override void Dispose(bool disposing) {
            if(disposing && !IsDisposed) {timer.Stop();timer.Dispose();telemetry.Dispose();gearMark.Dispose();air.Dispose();label.Dispose();values.Dispose();}
            base.Dispose(disposing);
        }
        internal static void EnableMonitorDpi()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; }
            catch (EntryPointNotFoundException) { }
            SetProcessDPIAware();
        }
        [STAThread]
        public static void Main()
        {
            bool first;
            using (Mutex one=new Mutex(true,@"Local\HP2RecompShiftLight",out first))
            {
                if (!first) return;
                EnableMonitorDpi();
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                using (var gauge=new Gauge(AppDomain.CurrentDomain.BaseDirectory)) Application.Run(gauge);
            }
        }
    }
}

