using System;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static Photos.Locale;

namespace Photos
{
    internal sealed class Viewer : Form
    {
        readonly Canvas canvas = new Canvas { Dock=DockStyle.Fill };
        readonly MenuStrip menu = new MenuStrip { GripStyle=ToolStripGripStyle.Hidden };
        readonly StatusStrip bar = new StatusStrip { SizingGrip=false, Visible=false, BackColor=Color.FromArgb(27,39,53),
            ForeColor=Color.FromArgb(212,226,237), Padding=new Padding(10,5,10,5) };
        readonly ToolStripStatusLabel info = new ToolStripStatusLabel { Spring=true, TextAlign=ContentAlignment.MiddleLeft };
        readonly ToolStripStatusLabel coords = new ToolStripStatusLabel { ForeColor=Canvas.Accent };
        readonly ToolStripStatusLabel index = new ToolStripStatusLabel();
        readonly SemaphoreSlim reader = new SemaphoreSlim(1);
        readonly List<Tuple<ToolStripItem,Func<bool>>> predicates = new List<Tuple<ToolStripItem,Func<bool>>>();
        Photo current, undo;
        List<string> paths = new List<string>();
        string path;
        int position = -1, requested = -1, request;
        bool dirty, undoDirty, busy, full, opening;
        Rectangle oldBounds;
        FormWindowState oldState;
        bool Ready => !busy && current!=null;
        bool Selected => Ready && !canvas.Selection.IsEmpty;

        internal Viewer(FirstOpen initial)
        {
            Text="QikImage"; Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor=canvas.BackColor;
            Font = new Font("Segoe UI",10);
            StartPosition=FormStartPosition.CenterScreen;
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
            MinimumSize=new Size(480,350); ClientSize=new Size(1010,680);
            SuspendLayout();
            menu.SuspendLayout();
            bar.SuspendLayout();
            AllowDrop=true; KeyPreview=true; MainMenuStrip=menu;
            menu.Font=Font;
            menu.Padding=new Padding(8,4,8,4);
            menu.Renderer=new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges=false };
            menu.BackColor=Color.White;
            bar.Items.AddRange(new ToolStripItem[]{info,coords,index});
            Controls.AddRange(new Control[]{canvas,bar,menu});
            canvas.Open=Choose;
            canvas.Crop=Crop;
            canvas.Changed=Status;
            DragEnter+=(s,e)=>{ if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect=DragDropEffects.Copy; };
            DragDrop+=(s,e)=>{ var files=(string[])e.Data.GetData(DataFormats.FileDrop); if (files?.Length>0) Open(files[0]); };
            if (initial!=null)
            {
                canvas.Waiting=true;
                bar.Visible=true;
                Shown+=(s,e)=>LoadPath(null,true,initial);
                Disposed+=(s,e)=>initial.Dispose();
            }
            Shown+=(s,e)=>canvas.Focus();
            FormClosing+=(s,e)=>{ e.Cancel=!Discard(); if (!e.Cancel) request++; };
            // Detach the canvas first so a late paint never reaches freed pixels.
            FormClosed+=(s,e)=>{ canvas.ShowPhoto(null); current?.Dispose(); undo?.Dispose(); current=undo=null; };
            Menus();
            bar.ResumeLayout(false);
            menu.ResumeLayout(false);
            ResumeLayout(true);
        }
        sealed class MenuColors : ProfessionalColorTable
        {
            public override Color MenuStripGradientBegin => Color.White;
            public override Color MenuStripGradientEnd => Color.White;
            public override Color MenuItemSelected => Color.FromArgb(213,245,239);
            public override Color MenuItemBorder => Color.FromArgb(126,210,200);
            public override Color MenuItemSelectedGradientBegin => MenuItemSelected;
            public override Color MenuItemSelectedGradientEnd => MenuItemSelected;
        }
        void Menus()
        {
            while (menu.Items.Count>0) menu.Items[0].Dispose();
            predicates.Clear();
            void Root(string key,Action<ToolStripMenuItem> populate)
            {
                var m = new ToolStripMenuItem(T(key));
                // Keep mouse and mnemonic activation available from the first frame.
                var placeholder=new ToolStripMenuItem();
                m.DropDownItems.Add(placeholder);
                m.DropDownOpening+=(s,e)=>
                {
                    if (placeholder!=null)
                    {
                        placeholder.Dispose();
                        placeholder=null;
                        populate(m);
                    }
                    foreach (var p in predicates) p.Item1.Enabled=p.Item2();
                };
                menu.Items.Add(m);
            }
            void Add(ToolStripMenuItem root, string key, Action act, string hint="", Func<bool> enabled=null)
            {
                var item=new ToolStripMenuItem(T(key),null,(s,e)=>Try(act)) { ShortcutKeyDisplayString=hint };
                root.DropDownItems.Add(item);
                if (enabled!=null) predicates.Add(Tuple.Create((ToolStripItem)item,enabled));
            }
            Root("File",file=>
            {
                Add(file,"Open",Choose,"Ctrl+O");
                Add(file,"SaveAs",SaveAs,"Ctrl+S",()=>Ready);
                Add(file,"Batch",Batch,"B");
                Add(file,"Print",Print,"Ctrl+P",()=>Ready);
                file.DropDownItems.Add(new ToolStripSeparator());
                Add(file,"Recycle",Delete,"Del",()=>Ready);
                Add(file,"Quit",Close,"Alt+F4");
            });
            Root("Image",image=>
            {
                Add(image,"Undo",Undo,"Ctrl+Z",()=>Ready && undo!=null);
                Add(image,"Crop",Crop,"Ctrl+Y",()=>Selected);
                Add(image,"Clear",canvas.ClearSelection,"Esc",()=>Selected);
                Add(image,"Resize",ResizePhoto,"Ctrl+R",()=>Ready);
                var rotation = new ToolStripMenuItem(T("Rotate"));
                image.DropDownItems.Add(rotation);
                predicates.Add(Tuple.Create((ToolStripItem)rotation,(Func<bool>)(()=>Ready && !dirty && Files.RotationFormat(path)!=null)));
                foreach (int turn in new[]{1,2,3})
                    rotation.DropDownItems.Add("+"+(turn*90)+"° …",null,(a,b)=>Try(()=>Rotate(turn)));
            });
            Root("View",view=>
            {
                Add(view,"Next",()=>Step(1),"Space",()=>paths.Count>1);
                Add(view,"Prev",()=>Step(-1),"←",()=>paths.Count>1);
                view.DropDownItems.Add(new ToolStripSeparator());
                Add(view,"Fit",()=>canvas.Zoom(0),"F",()=>Ready);
                Add(view,"Actual",()=>canvas.Zoom(1),"1",()=>Ready);
                Add(view,"Full",Fullscreen,"Enter");
            });
            Root("Language",language=>
            {
                for (int i=0;i<Names.Length;i++)
                {
                    string code=Codes[i];
                    var l = new ToolStripMenuItem(Names[i]) { Checked=CultureInfo.CurrentUICulture.Name==code };
                    l.Click+=(a,b)=>BeginInvoke((Action)(()=>Try(()=>{ Set(code,true); Menus(); Status(); canvas.Invalidate(); })));
                    language.DropDownItems.Add(l);
                }
            });
            Root("Help",help=>
            {
                Add(help,"Keys",HelpBox,"F1");
                Add(help,"Defaults",()=>System.Diagnostics.Process.Start("ms-settings:defaultapps?registeredAppMachine=QikImage"));
            });
        }
        void HelpBox() => MessageBox.Show(this,T("Guide").Replace("|","\n")+"\n\nQikImage "+typeof(Viewer).Assembly.GetName().Version.ToString(3)+"    ·    MIT\n"+
            "Windows Imaging Component   +   libjpeg-turbo\nImageMagick 7    "+(Core.HasExtra()!=0 ? "✓" : "—"),"QikImage");
        void Try(Action action)
        {
            try { action(); }
            catch (Exception ex) { Error(ex); }
        }
        void Error(Exception ex) => MessageBox.Show(this,ex.Message,"QikImage",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        bool Discard() => !dirty || MessageBox.Show(this,T("Discard"),"QikImage",
            MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        void Status()
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            var r=canvas.Selection;
            var p=canvas.Pixel;
            string title=(dirty ? "* " : "")+(path==null ? "" : Path.GetFileName(path)+"  –  ")+"QikImage";
            if (Text!=title) Text=title;
            info.Text=busy ? T("Loading") : current==null ? "" :
                $"{current.Width} × {current.Height} px     {canvas.Ratio:P0}     "+
                (r.IsEmpty ? T("Drag") : T("Apply"));
            coords.Text=(p.HasValue ? $"X {p.Value.X}   Y {p.Value.Y}" : "")+
                (r.IsEmpty ? "" : $"     W {r.Width}   H {r.Height}");
            index.Text=position<0 ? "" : $"       {position+1} / {paths.Count}";
        }
        void Choose()
        {
            using (var d=new OpenFileDialog { Filter=Files.Filter,RestoreDirectory=true })
                if (d.ShowDialog(this)==DialogResult.OK) Open(d.FileName);
        }
        internal void Open(string file)
        {
            if (!Discard()) return;
            Try(()=>LoadPath(Path.GetFullPath(file),true));
        }
        void Step(int delta)
        {
            // While another file opens, the list still belongs to the previous folder.
            if (opening || paths.Count<2 || !Discard()) return;
            requested=(requested+delta+paths.Count)%paths.Count;
            LoadPath(paths[requested],false);
        }
        async void LoadPath(string file,bool refresh,FirstOpen initial=null)
        {
            int mine=++request;
            busy=true; bar.Visible=!full;
            if (refresh) opening=true;
            if (initial==null || !initial.Ready.IsCompleted) Status();
            Photo next=null;
            try
            {
                if (initial!=null)
                {
                    await initial.Ready;
                    if (mine!=request) return;
                    file=initial.File;
                    if (initial.Failure is InvalidDataException)
                        throw new InvalidDataException(T("Invalid")+"\n"+Path.GetFileName(file));
                    if (initial.Failure!=null) throw initial.Failure;
                    next=initial.Take();
                    if (next==null) return;
                }
                else
                {
                    await reader.WaitAsync();
                    try
                    {
                        if (mine!=request) return;
                        next=await Task.Run(()=>Photo.Load(file));
                    }
                    finally { reader.Release(); }
                }
                if (mine!=request) return;
                // A large folder should never delay the first paint.
                if (refresh) paths=new List<string>{file};
                position=paths.FindIndex(x=>StringComparer.OrdinalIgnoreCase.Equals(x,file));
                if (position<0) { paths.Add(file); position=paths.Count-1; }
                requested=position;
                current?.Dispose(); undo?.Dispose(); undo=null;
                current=next; next=null; path=file; dirty=false;
                canvas.Waiting=false;
                busy=opening=false;
                canvas.ShowPhoto(current);
                if (refresh)
                {
                    // Let Windows paint the parent and its children in normal order.
                    List<string> listing;
                    try { listing=await Task.Run(()=>Files.Folder(Path.GetDirectoryName(file))); }
                    catch (IOException) { return; }
                    catch (UnauthorizedAccessException) { return; }
                    if (mine!=request || path!=file) return;
                    int i=listing.FindIndex(x=>StringComparer.OrdinalIgnoreCase.Equals(x,file));
                    if (i>=0) { paths=listing; position=requested=i; }
                }
            }
            catch (Exception ex)
            {
                if (mine==request) { requested=refresh ? position : requested; Error(ex); }
            }
            finally
            {
                next?.Dispose();
                initial?.Dispose();
                if (mine==request && !Disposing && !IsDisposed)
                {
                    if (canvas.Waiting) { canvas.Waiting=false; canvas.Invalidate(); }
                    busy=opening=false; bar.Visible=!full && current!=null; Status();
                }
            }
        }
        void Edit(Photo result)
        {
            undo?.Dispose(); undo=current; undoDirty=dirty; current=result;
            dirty=true; canvas.ShowPhoto(current);
        }
        void Undo()
        {
            if (!Ready || undo==null) return;
            current.Dispose(); current=undo; undo=null; dirty=undoDirty;
            canvas.ShowPhoto(current);
        }
        void Crop() { if (Selected) Try(()=>Edit(current.Crop(canvas.Selection))); }
        void ResizePhoto()
        {
            if (!Ready) return;
            using (var size=new ResizeBox(current.Image.Size))
                if (size.ShowDialog(this)==DialogResult.OK)
                {
                    UseWaitCursor=true;
                    try { Edit(current.Resize(size.WidthPx,size.HeightPx)); }
                    finally { UseWaitCursor=false; }
                }
        }
        void SaveAs()
        {
            if (!Ready) return;
            var formats=Files.Encoders;
            int i=Array.IndexOf(formats,Files.EncoderName(path));
            using (var d=new SaveFileDialog {
                Filter=string.Join("|",formats.Select(x=>x.ToUpperInvariant()+"|*."+x)),
                FilterIndex=i<0 ? 2 : i+1, AddExtension=true, RestoreDirectory=true, OverwritePrompt=true,
                FileName=Path.GetFileNameWithoutExtension(path),InitialDirectory=Path.GetDirectoryName(path) })
            {
                if (d.ShowDialog(this)!=DialogResult.OK) return;
                string ext=Files.Ext(d.FileName);
                if (dirty && string.Equals(path,d.FileName,StringComparison.OrdinalIgnoreCase) &&
                    MessageBox.Show(this,T("Replace"),"QikImage",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
                                    MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
                Files.Commit(d.FileName,true,s=>current.Write(s,ext));
                dirty=false;
                LoadPath(d.FileName,true);
            }
        }
        void Rotate(int turns)
        {
            if (!Ready || dirty) return;
            string ext=Files.RotationFormat(path);
            if (ext==null) return;
            using (var d=new SaveFileDialog { Filter=ext.ToUpperInvariant()+"|*."+ext, DefaultExt=ext,RestoreDirectory=true,
                FileName=Path.GetFileNameWithoutExtension(path)+"-"+(turns*90)+"."+ext,
                InitialDirectory=Path.GetDirectoryName(path) })
            {
                if (d.ShowDialog(this)!=DialogResult.OK) return;
                UseWaitCursor=true;
                try { Files.Rotate(path,d.FileName,turns,current.Orientation); }
                finally { UseWaitCursor=false; }
                LoadPath(d.FileName,true);
            }
        }
        void Delete()
        {
            if (!Ready || !Discard()) return;
            if (Core.Recycle(Handle,path)==0 || File.Exists(path)) throw new IOException(T("BinFail"));
            ++request;
            // Look the file up again: a failed batch rollback can leave it out of the list.
            int at=paths.FindIndex(x=>StringComparer.OrdinalIgnoreCase.Equals(x,path));
            if (at>=0) paths.RemoveAt(at); else at=Math.Max(position,0);
            int next=Math.Min(at,paths.Count-1);
            current.Dispose(); undo?.Dispose(); current=undo=null;
            path=null; position=-1; dirty=false; canvas.ShowPhoto(null); Status();
            if (next>=0) { requested=next; LoadPath(paths[next],false); }
            else bar.Visible=false;
        }
        void Batch()
        {
            if (busy) return;
            using (var box = new BatchBox(path))
            {
                box.ShowDialog(this);
                if (path==null) return;
                if (box.Renames!=null)
                {
                    int i=box.Renames.Sources.FindIndex(x=>StringComparer.OrdinalIgnoreCase.Equals(x,path));
                    if (i>=0) path=box.Renames.Targets[i];
                }
                paths=Files.Folder(Path.GetDirectoryName(path));
                position=requested=paths.FindIndex(x=>StringComparer.OrdinalIgnoreCase.Equals(x,path));
                Status();
            }
        }
        void Print() { if (Ready) PrintPhoto.Show(this,current.Image,Path.GetFileName(path)); }
        void Fullscreen()
        {
            full=!full;
            if (full)
            {
                oldState=WindowState;
                oldBounds=oldState==FormWindowState.Normal ? Bounds : RestoreBounds;
                var area=Screen.FromControl(this).Bounds;
                WindowState=FormWindowState.Normal; FormBorderStyle=FormBorderStyle.None;
                bar.Visible=menu.Visible=false; Bounds=area;
            }
            else
            {
                FormBorderStyle=FormBorderStyle.Sizable; Bounds=oldBounds;
                menu.Visible=true; bar.Visible=busy || current!=null; WindowState=oldState;
            }
            Status(); canvas.Focus();
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (menu.Items.OfType<ToolStripMenuItem>().Any(m=>m.DropDown.Visible))
                return base.ProcessCmdKey(ref msg,key);
            Action action;
            switch (key)
            {
                case Keys.Control|Keys.O: action=Choose; break;
                case Keys.Control|Keys.S: case Keys.Control|Keys.Shift|Keys.S: action=SaveAs; break;
                case Keys.Control|Keys.P: action=Print; break;
                case Keys.Control|Keys.R: action=ResizePhoto; break;
                case Keys.Control|Keys.Z: action=Undo; break;
                case Keys.Control|Keys.Y: case Keys.C: action=Crop; break;
                case Keys.B: action=Batch; break;
                case Keys.Space: case Keys.Right: action=()=>Step(1); break;
                case Keys.Back: case Keys.Left: action=()=>Step(-1); break;
                case Keys.Delete: action=Delete; break;
                case Keys.Enter: case Keys.F11: action=Fullscreen; break;
                case Keys.D1: case Keys.NumPad1: action=()=>canvas.Zoom(1); break;
                case Keys.F: case Keys.D0: action=()=>canvas.Zoom(0); break;
                case Keys.Add: case Keys.Oemplus: action=()=>canvas.Zoom(canvas.Ratio*1.25f); break;
                case Keys.Subtract: case Keys.OemMinus: action=()=>canvas.Zoom(canvas.Ratio/1.25f); break;
                case Keys.F1: action=HelpBox; break;
                case Keys.Escape:
                    if (!canvas.Selection.IsEmpty) action=canvas.ClearSelection;
                    else if (full) action=Fullscreen;
                    else return base.ProcessCmdKey(ref msg,key);
                    break;
                default: return base.ProcessCmdKey(ref msg,key);
            }
            Try(action); return true;
        }
    }
}
