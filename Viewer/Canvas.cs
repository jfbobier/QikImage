using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;
using static Photos.Locale;

namespace Photos
{
    internal sealed class Canvas : Control
    {
        public static readonly Color Accent = Color.FromArgb(114,235,209);
        readonly Image logo;
        readonly Timer settle = new Timer { Interval = 125 };
        Photo source;
        Bitmap image => source?.Image;
        float scale;
        PointF pan;
        Point start, old;
        bool marking, dragging, moving;
        Rectangle open;
        public Rectangle Selection { get; private set; }
        public Point? Pixel { get; private set; }
        public Action Changed, Open, Crop;
        public float Ratio => image == null ? 1 : scale>0 ? scale :
            Math.Min(1f,Math.Min(Math.Max(1,Width)/(float)image.Width,Math.Max(1,Height)/(float)image.Height));
        RectangleF Area
        {
            get
            {
                float w = image.Width*Ratio, h = image.Height*Ratio;
                return new RectangleF((Width-w)/2+pan.X,(Height-h)/2+pan.Y,w,h);
            }
        }
        public Canvas()
        {
            DoubleBuffered = ResizeRedraw = true;
            BackColor = Color.FromArgb(14,21,30);
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("photo.png"))
            using (var im = Image.FromStream(s)) logo = new Bitmap(im);
            settle.Tick += (a,b)=>{ settle.Stop(); moving=false; Invalidate(); };
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { settle.Dispose(); logo.Dispose(); }
            base.Dispose(disposing);
        }
        public void ShowPhoto(Photo photo)
        {
            source = photo;
            Pixel=null;
            ClearSelection();
            Cursor = image==null ? Cursors.Default : Cursors.Cross;
            Zoom(0);
        }
        public void ClearSelection()
        {
            Selection = Rectangle.Empty;
            dragging = marking = Capture = false;
            Invalidate();
            Changed?.Invoke();
        }
        public void Zoom(float factor, Point? anchor=null)
        {
            if (image==null) return;
            var before = Area;
            var oldRatio = Ratio;
            scale = factor<=0 ? 0 : Math.Max(0.001f,Math.Min(32,factor));
            if (anchor.HasValue)
            {
                Point p = anchor.Value;
                pan = new PointF(p.X-(p.X-before.Left)*Ratio/oldRatio-(Width-image.Width*Ratio)/2,
                    p.Y-(p.Y-before.Top)*Ratio/oldRatio-(Height-image.Height*Ratio)/2);
            }
            else pan = PointF.Empty;
            UpdateLayout();
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (image!=null) UpdateLayout();
        }
        void UpdateLayout()
        {
            float dx = Math.Max(0,(image.Width*Ratio-Width)/2);
            float dy = Math.Max(0,(image.Height*Ratio-Height)/2);
            pan.X = Math.Min(dx,Math.Max(-dx,pan.X));
            pan.Y = Math.Min(dy,Math.Max(-dy,pan.Y));
            moving = true;
            settle.Stop(); settle.Start();
            Changed?.Invoke(); Invalidate();
        }
        Point ToPixel(Point p)
        {
            var a = Area;
            return new Point(Math.Max(0,Math.Min(image.Width-1,(int)((p.X-a.Left)/Ratio))),
                Math.Max(0,Math.Min(image.Height-1,(int)((p.Y-a.Top)/Ratio))));
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (image!=null) Zoom(Ratio*(float)Math.Pow(1.2,e.Delta/120.0),e.Location);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (image==null) { if (open.Contains(e.Location)) Open?.Invoke(); return; }
            if (e.Button==MouseButtons.Middle || e.Button==MouseButtons.Right)
            {
                dragging=Capture=true; old=e.Location; Cursor=Cursors.SizeAll; return;
            }
            if (e.Button!=MouseButtons.Left || e.Clicks>1) return;
            if (!Area.Contains(e.Location)) { ClearSelection(); return; }
            if (Selection.Contains(ToPixel(e.Location))) { Crop?.Invoke(); return; }
            ClearSelection();
            start = ToPixel(e.Location);
            marking=Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (image==null) { Cursor=open.Contains(e.Location) ? Cursors.Hand : Cursors.Default; return; }
            var p = ToPixel(e.Location);
            Pixel = Area.Contains(e.Location) ? p : (Point?)null;
            if (dragging)
            {
                pan.X += e.X-old.X; pan.Y += e.Y-old.Y; old=e.Location; UpdateLayout();
            }
            else if (marking)
            {
                Selection=Rectangle.FromLTRB(Math.Min(start.X,p.X),Math.Min(start.Y,p.Y),
                    Math.Max(start.X,p.X)+1,Math.Max(start.Y,p.Y)+1);
                Invalidate();
            }
            else Cursor = Pixel.HasValue && Selection.Contains(p) ? Cursors.Hand : Cursors.Cross;
            Changed?.Invoke();
        }
        protected override void OnMouseLeave(EventArgs e) { Pixel=null; Changed?.Invoke(); }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) marking=dragging=false;
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            marking=dragging=Capture=false;
            Cursor=image==null ? Cursors.Default : Cursors.Cross;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (image==null) { Welcome(g); return; }
            var a = Area;
            g.InterpolationMode = Ratio>=2 ? InterpolationMode.NearestNeighbor :
                (moving ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic);
            g.PixelOffsetMode=PixelOffsetMode.Half;
            if (Ratio==1) g.DrawImageUnscaled(image,(int)a.X,(int)a.Y);
            else if (scale==0 && Ratio<1 && source.PaintFit(g,Rectangle.Round(a)))
            {
                // The native downscale is already filtered, so no delayed repaint.
                settle.Stop(); moving=false;
            }
            else
            {
                using (var wrap = new ImageAttributes())
                {
                    wrap.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(image,Rectangle.Round(a),0,0,image.Width,image.Height,GraphicsUnit.Pixel,wrap);
                }
            }
            if (Selection.IsEmpty) return;
            var r = new RectangleF(a.X+Selection.X*Ratio,a.Y+Selection.Y*Ratio,Selection.Width*Ratio,Selection.Height*Ratio);
            var state=g.Save();
            g.ExcludeClip(Rectangle.Round(r));
            using (var veil = new SolidBrush(Color.FromArgb(135,0,0,0))) g.FillRectangle(veil,a);
            g.Restore(state);
            using (var pen = new Pen(Accent,2)) g.DrawRectangle(pen,Rectangle.Round(r));
            foreach (float x in new[]{r.Left,r.Right})
                foreach (float y in new[]{r.Top,r.Bottom}) g.FillRectangle(Brushes.White,x-3,y-3,6,6);
        }
        void Welcome(Graphics g)
        {
            float d = Math.Min(DeviceDpi/96f,Math.Min(Width/400f,Height/315f));
            if (d<=0) return;
            int cx = Width/2, cy = Height/2;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(logo,cx-42*d,cy-141*d,84*d,84*d);
            void Line(string text, float y, float px, Color color, bool strong=false)
            {
                using (var f=new Font(strong ? "Segoe UI Semibold" : "Segoe UI",px*d,FontStyle.Regular,GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g,text,f,new Rectangle(0,cy+(int)(y*d),Width,(int)(px*1.65*d)),color,
                        TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
            }
            Line("QikImage",-53,33,Color.White,true);
            Line(T("Tagline"),2,16,Color.FromArgb(181,199,214));
            open = new Rectangle(cx-(int)(126*d),cy+(int)(51*d),(int)(252*d),(int)(44*d));
            using (var brush=new SolidBrush(Accent))
            using (var path=new GraphicsPath())
            {
                int r=Math.Max(1,(int)(15*d));
                path.AddArc(open.Left,open.Top,r,r,180,90);
                path.AddArc(open.Right-r,open.Top,r,r,270,90);
                path.AddArc(open.Right-r,open.Bottom-r,r,r,0,90);
                path.AddArc(open.Left,open.Bottom-r,r,r,90,90);
                path.CloseFigure(); g.FillPath(brush,path);
            }
            Line(T("OpenImage")+"     Ctrl+O",60,15,BackColor,true);
            Line(T("Drop"),111,14,Color.FromArgb(161,180,200));
        }
    }
}
