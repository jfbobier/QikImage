using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using static Photos.Locale;

namespace Photos
{
    internal class Dialog : Form
    {
        readonly TableLayoutPanel table = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=2, AutoSize=true,
            Padding=new Padding(18), BackColor=Color.White };
        protected Button ok, cancel;
        public Dialog(string title)
        {
            Text=T(title).TrimEnd('…')+"  –  QikImage";
            Font=new Font("Segoe UI",10); StartPosition=FormStartPosition.CenterParent;
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            ShowInTaskbar=MaximizeBox=MinimizeBox=false;
            AutoSize=true; AutoSizeMode=AutoSizeMode.GrowAndShrink;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,335));
            Controls.Add(table);
        }
        protected void Row(string key, Control control)
        {
            int y=table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (key!=null) table.Controls.Add(new Label { Text=T(key),AutoSize=true,Anchor=AnchorStyles.Left,
                Margin=new Padding(3,8,18,8) },0,y);
            control.Margin=new Padding(4,6,4,6);
            control.Anchor=AnchorStyles.Left|AnchorStyles.Right;
            table.Controls.Add(control,key==null ? 0 : 1,y);
            if (key==null) table.SetColumnSpan(control,2);
        }
        protected static Button Btn(string key) => new Button { Text=T(key),AutoSize=true,FlatStyle=FlatStyle.Flat,
            Padding=new Padding(8,3,8,3),BackColor=Color.White,ForeColor=Color.FromArgb(28,59,82) };
        protected static ComboBox Pick(params string[] labels)
        {
            var box=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList };
            box.Items.AddRange(labels); box.SelectedIndex=0; return box;
        }
        protected static NumericUpDown Number(int value,int min=1,int max=65535)
            => new NumericUpDown { Minimum=min, Maximum=max, Value=value };
        protected void Actions(string label, bool close=true)
        {
            ok=Btn(label); cancel=Btn("Cancel");
            ok.BackColor=Color.FromArgb(10,97,100); ok.ForeColor=Color.White;
            ok.FlatAppearance.BorderSize=0;
            if (close) ok.DialogResult=DialogResult.OK;
            cancel.DialogResult=DialogResult.Cancel;
            AcceptButton=ok; CancelButton=cancel;
            var row=new FlowLayoutPanel { AutoSize=true,FlowDirection=FlowDirection.RightToLeft };
            row.Controls.AddRange(new Control[]{cancel,ok}); Row(null,row);
        }
    }

    internal sealed class ResizeBox : Dialog
    {
        readonly NumericUpDown w,h;
        public int WidthPx => (int)w.Value;
        public int HeightPx => (int)h.Value;
        public ResizeBox(Size size) : base("Resize")
        {
            w=Number(size.Width); h=Number(size.Height);
            var ratio=new CheckBox { Text=T("Proportion"),Checked=true,AutoSize=true };
            Row("Width",w); Row("Height",h); Row(null,ratio);
            Row("Filter",new Label { Text="Lanczos 3", AutoSize=true });
            bool changing=false;
            void Sync(bool width)
            {
                if (changing || !ratio.Checked) return;
                changing=true;
                if (width) h.Value=Math.Min(h.Maximum,Math.Max(1,Math.Round(w.Value*size.Height/size.Width)));
                else w.Value=Math.Min(w.Maximum,Math.Max(1,Math.Round(h.Value*size.Width/size.Height)));
                changing=false;
            }
            w.ValueChanged+=(s,e)=>Sync(true); h.ValueChanged+=(s,e)=>Sync(false);
            ratio.CheckedChanged+=(s,e)=>Sync(true);
            Actions("ApplySize");
        }
    }

    internal static class PrintPhoto
    {
        sealed class Options : Dialog
        {
            public readonly ComboBox mode=Pick(T("FitPage"),T("Fill"),T("ActualDpi"),T("Custom"));
            public readonly NumericUpDown dpi=Number(300,10,2400), percent=Number(100,1,1000);
            public readonly CheckBox landscape=new CheckBox { Text=T("Landscape"),AutoSize=true };
            public Options(Size image) : base("Print")
            {
                landscape.Checked=image.Width>image.Height;
                Row("Scale",mode); Row("Dpi",dpi); Row("Percent",percent); Row(null,landscape);
                mode.SelectedIndexChanged+=(s,e)=>{ dpi.Enabled=mode.SelectedIndex>=2; percent.Enabled=mode.SelectedIndex==3; };
                dpi.Enabled=percent.Enabled=false; Actions("Print");
            }
        }
        public static RectangleF Layout(Size image, RectangleF box, int mode, float dpi, float percent)
        {
            float x=box.Width/image.Width, y=box.Height/image.Height;
            float k=mode==0 ? Math.Min(x,y) : mode==1 ? Math.Max(x,y) : (mode==2 ? 100 : percent)/dpi;
            float w=image.Width*k,h=image.Height*k;
            return new RectangleF(box.X+(box.Width-w)/2,box.Y+(box.Height-h)/2,w,h);
        }
        public static void Show(Form owner, Bitmap image, string name)
        {
            using (var opts=new Options(image.Size))
            using (var doc=new PrintDocument { DocumentName=name })
            using (var print=new PrintDialog { Document=doc,UseEXDialog=true })
            {
                if (opts.ShowDialog(owner)!=DialogResult.OK) return;
                doc.DefaultPageSettings.Landscape=opts.landscape.Checked;
                doc.DefaultPageSettings.Margins=new Margins(25,25,25,25);
                doc.PrintPage+=(s,e)=>
                {
                    var g=e.Graphics;
                    g.TranslateTransform(-e.PageSettings.HardMarginX,-e.PageSettings.HardMarginY);
                    var box=RectangleF.Intersect(e.MarginBounds,e.PageSettings.PrintableArea);
                    g.SetClip(box); g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.DrawImage(image,Layout(image.Size,box,opts.mode.SelectedIndex,(float)opts.dpi.Value,(float)opts.percent.Value));
                };
                if (print.ShowDialog(owner)==DialogResult.OK) doc.Print();
            }
        }
    }

    internal sealed class BatchBox : Dialog
    {
        readonly TextBox input=new TextBox(), output=new TextBox(), pattern=new TextBox { Text="$N-###" };
        readonly ComboBox format;
        readonly NumericUpDown quality=Number(92,1,100), edge=Number(0,0,65535);
        readonly NumericUpDown first=Number(1,0,(int)BatchPlan.Limit), step=Number(1,1,1000000);
        readonly CheckBox remember=new CheckBox { Text=T("Remember"),AutoSize=true };
        readonly Label sample=new Label { AutoSize=true, AutoEllipsis=true, MaximumSize=new Size(505,60),
                                         ForeColor=Color.Teal, UseMnemonic=false };
        readonly ProgressBar progress=new ProgressBar { Height=6 };
        readonly List<Control> settings=new List<Control>();
        readonly Button test=Btn("Check"), select=Btn("PickFiles"), clear=Btn("AllFiles");
        readonly Control destination;
        readonly string counterPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                "QikImage","counter.txt");
        List<string> selected;
        CancellationTokenSource cancelJob;
        bool closeRequested;
        public BatchPlan Renames { get; private set; }
        bool InPlace => format.SelectedIndex==1;
        string Extension => format.SelectedIndex<2 ? null : "."+format.Text.ToLowerInvariant();

        public BatchBox(string file) : base("Batch")
        {
            string directory=file==null ? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) : Path.GetDirectoryName(file);
            input.Text=directory; output.Text=Path.Combine(directory,"QikImage");
            format=Pick(new[]{T("Keep"),T("InPlace")}.Concat(Files.Encoders.Select(x=>x.ToUpperInvariant())).ToArray());
            try
            {
                if (File.Exists(counterPath) && long.TryParse(File.ReadAllText(counterPath),out long start)
                    && start>=0 && start<=BatchPlan.Limit) { first.Value=start; remember.Checked=true; }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            FolderRow("Source",input);
            var choice=new FlowLayoutPanel { AutoSize=true,WrapContents=false };
            choice.Controls.AddRange(new Control[]{select,clear});
            Row(null,choice); settings.Add(choice);
            select.Click+=(s,e)=>
            {
                using (var dialog=new OpenFileDialog { Multiselect=true,Filter=Files.Filter,InitialDirectory=input.Text,
                                                       RestoreDirectory=true })
                {
                    if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                    input.Text=Path.GetDirectoryName(dialog.FileNames[0]);
                    selected=dialog.FileNames.ToList(); selected.Sort(Core.CompareNames);
                    Preview();
                }
            };
            clear.Click+=(s,e)=>{ selected=null; Preview(); };
            input.TextChanged+=(s,e)=>{ selected=null; Preview(); };
            Row("Format",format);
            destination=FolderRow("Target",output);
            Row("Pattern",pattern);
            Row(null,new Label { AutoSize=true,Text=T("Hint"),ForeColor=Color.DimGray });
            var counters=new TableLayoutPanel { ColumnCount=2,AutoSize=true };
            counters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            counters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
            first.Dock=step.Dock=DockStyle.Fill; counters.Controls.Add(first); counters.Controls.Add(step);
            Row("Counter",counters); Row(null,remember);
            Row("Quality",quality); Row("Longest",edge);
            Row(null,sample); Row(null,progress);
            settings.AddRange(new Control[]{pattern,format,quality,edge,counters,remember,test});
            Actions("Run",false); ok.Parent.Controls.Add(test);
            void Preview()
            {
                clear.Enabled=selected!=null;
                select.Text=selected==null ? T("PickFiles") : string.Format(T("Selected"),selected.Count);
                edge.Enabled=quality.Enabled=format.SelectedIndex>=2;
                destination.Enabled=!InPlace;
                ok.Text=InPlace ? T("RenameNow") : T("Run");
                try
                {
                    var source=selected??new List<string>{file??"IMG_2026.jpg"};
                    var names=Enumerable.Range(0,selected==null ? 3 : Math.Min(3,selected.Count))
                        .Select(i=>BatchPlan.Filename(source[i%source.Count],(long)(first.Value+i*step.Value),pattern.Text,Extension));
                    sample.Text=T("Example")+"    "+string.Join("   ·   ",names.Distinct());
                }
                catch (ArgumentException) { sample.Text=T("BadName"); }
            }
            pattern.TextChanged+=(s,e)=>Preview(); format.SelectedIndexChanged+=(s,e)=>Preview();
            first.ValueChanged+=(s,e)=>Preview(); step.ValueChanged+=(s,e)=>Preview(); Preview();
            test.Click+=async (s,e)=>await Run(true);
            ok.Click+=async (s,e)=>await Run(false);
            // Closing during a job cancels it and closes once the job has stopped.
            FormClosing+=(s,e)=>{ if (cancelJob!=null) { e.Cancel=true; closeRequested=true; cancelJob.Cancel(); } };
        }

        Control FolderRow(string key,TextBox field)
        {
            var row=new TableLayoutPanel { AutoSize=true,ColumnCount=2 };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            field.Dock=DockStyle.Fill;
            var choose=new Button { Text="…",Width=36,Height=27,AccessibleName=T(key) };
            choose.Click+=(s,e)=>
            {
                using (var d=new FolderBrowserDialog { SelectedPath=field.Text,Description=T(key) })
                    if (d.ShowDialog(this)==DialogResult.OK) field.Text=d.SelectedPath;
            };
            row.Controls.Add(field); row.Controls.Add(choose); Row(key,row); settings.Add(row);
            return row;
        }
        void Review(BatchPlan plan)
        {
            using (var preview=new Form { Text=string.Format(T("Planned"),plan.Sources.Count),Font=Font,
                StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,Size=new Size(790,490) })
            {
                var list=new ListView { View=View.Details,Dock=DockStyle.Fill,FullRowSelect=true,
                    VirtualMode=true,VirtualListSize=plan.Sources.Count };
                list.Columns.Add(T("Source"),360); list.Columns.Add(T("Target"),370);
                list.RetrieveVirtualItem+=(s,e)=>e.Item=new ListViewItem(new[]{Path.GetFileName(plan.Sources[e.ItemIndex]),
                                                                             Path.GetFileName(plan.Targets[e.ItemIndex])});
                preview.Controls.Add(list); preview.ShowDialog(this);
            }
        }
        internal static void Export(string source,string target,string ext,int edge,int quality)
        {
            if (ext==null)
            {
                Files.Commit(target,false,s=>{ using (var original=File.OpenRead(source)) original.CopyTo(s); });
                return;
            }
            using (var pic=Photo.Load(source))
            {
                int w=pic.Image.Width,h=pic.Image.Height;
                double k=(double)edge/Math.Max(w,h);
                if (k>0 && k<1)
                {
                    using (var small=pic.Resize(Math.Max(1,(int)Math.Round(w*k)),Math.Max(1,(int)Math.Round(h*k))))
                        Files.Commit(target,false,s=>small.Write(s,ext,quality));
                }
                else Files.Commit(target,false,s=>pic.Write(s,ext,quality));
            }
        }

        async Task Run(bool dry)
        {
            if (cancelJob!=null) return;
            cancelJob=new CancellationTokenSource();
            var token=cancelJob.Token;
            string src=input.Text, dest=output.Text, ext=Extension, template=pattern.Text;
            bool rename=InPlace;
            int max=(int)edge.Value,q=(int)quality.Value, start=(int)first.Value,increment=(int)step.Value;
            ok.Enabled=false; foreach (var c in settings) c.Enabled=false;
            progress.Value=0;
            IProgress<int> report=new Progress<int>(n=>{ if (!IsDisposed) progress.Value=n; });
            bool finish=false;
            try
            {
                if (!rename && !Path.IsPathRooted(dest)) throw new ArgumentException(T("Target"));
                var plan=await Task.Run(()=>new BatchPlan(selected??Files.Folder(src),dest,template,ext,
                                                          start,increment,rename,token),token);
                if (dry) { Review(plan); return; }
                bool success=true;
                if (rename)
                {
                    string question=string.Format(T("Confirm"),plan.Sources.Count)+"\n"+src+"\n\n"+
                        string.Join("\n",plan.Sources.Take(3).Select((s,i)=>Path.GetFileName(s)+"  →  "+Path.GetFileName(plan.Targets[i])));
                    if (MessageBox.Show(this,question,"QikImage",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
                                        MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
                    await Task.Run(()=>plan.Rename(token,report),token);
                    Renames=plan; finish=true;
                    MessageBox.Show(this,string.Format(T("Renamed"),plan.Sources.Count),"QikImage");
                }
                else
                {
                    string result=await Task.Run(()=>
                    {
                        Directory.CreateDirectory(dest);
                        int failed=0, shown=0;
                        var errors=new List<string>();
                        for (int i=0;i<plan.Sources.Count;i++)
                        {
                            token.ThrowIfCancellationRequested();
                            try { Export(plan.Sources[i],plan.Targets[i],ext,max,q); }
                            catch (Exception ex) when (ex is IOException || ex is InvalidOperationException ||
                                ex is ArgumentException || ex is UnauthorizedAccessException || ex is InvalidDataException ||
                                ex is System.Runtime.InteropServices.ExternalException)
                            {
                                if (++failed<=5) errors.Add(Path.GetFileName(plan.Sources[i])+" — "+ex.Message);
                            }
                            int value=100*(i+1)/plan.Sources.Count;
                            if (value>shown) { shown=value; report.Report(value); }
                        }
                        success=failed==0;
                        return string.Format(T("Result"),plan.Sources.Count-failed,failed)+"\n"+string.Join("\n",errors);
                    },token);
                    MessageBox.Show(this,result,"QikImage");
                }
                if (success)
                {
                    if (remember.Checked && plan.Next<=BatchPlan.Limit)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(counterPath));
                        File.WriteAllText(counterPath,plan.Next.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        first.Value=plan.Next;
                    }
                    else if (File.Exists(counterPath)) File.Delete(counterPath);
                }
            }
            catch (OperationCanceledException) { sample.Text=T("Stopped"); }
            catch (Exception ex) { MessageBox.Show(this,ex.Message,"QikImage",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
            finally
            {
                cancelJob.Dispose(); cancelJob=null;
                foreach (var c in settings) c.Enabled=true;
                destination.Enabled=!InPlace; edge.Enabled=quality.Enabled=format.SelectedIndex>1; ok.Enabled=true;
                if (finish || closeRequested) Close();
            }
        }
    }
}
