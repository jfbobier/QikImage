using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;
using static Photos.Locale;

namespace Photos
{
    internal static class Tests
    {
        internal static int Run()
        {
            var obj=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"..","obj"));
            Directory.CreateDirectory(obj);
            string tmp=Path.Combine(obj,"test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            using (var log=new StreamWriter(Path.Combine(obj,"tests.log"),false) { AutoFlush=true })
            {
                void Check(bool ok,string label)
                {
                    if (!ok) throw new Exception(label);
                    log.WriteLine("PASS  "+label);
                }
                try
                {
                    for (int i=0;i<Codes.Length;i++)
                    {
                        Set(Codes[i],false);
                        Check(T("File")==new[]{"&File","&Fichier","&Archivo","&Arquivo","文件(&F)"}[i],"resources "+Codes[i]);
                    }
                    Set("en",false);
                    string png=Path.Combine(tmp,"été 10.png"), jpeg=Path.Combine(tmp,"été 2.jpg");
                    using (var p=new Photo(new Bitmap(96,64,Photo.Format)))
                    {
                        using (var g=Graphics.FromImage(p.Image))
                        {
                            g.Clear(Color.SteelBlue);
                            g.FillRectangle(Brushes.Red,0,0,32,32);
                        }
                        Files.Commit(png,false,s=>p.Write(s,".png"));
                        Files.Commit(jpeg,false,s=>p.Write(s,".jpg"));
                        using (var crop=p.Crop(new Rectangle(1,1,16,16)))
                        using (var small=crop.Resize(7,5))
                            Check(small.Image.Size==new Size(7,5) && small.Image.GetPixel(3,2).R==255,"crop and Lanczos");
                        foreach (string ext in Files.Encoders)
                        {
                            var file=Path.Combine(tmp,"converted."+ext);
                            Files.Commit(file,false,s=>p.Write(s,"."+ext));
                            using (var read=Photo.Load(file))
                                Check(read.Image.Size==p.Image.Size && read.Image.GetPixel(12,12).R>190,"round-trip "+ext);
                            File.Delete(file);
                        }
                        using (var odd=p.Crop(new Rectangle(0,0,55,41)))
                            Files.Commit(Path.Combine(tmp,"odd.jpg"),false,s=>odd.Write(s,".jpg"));
                    }
                    File.WriteAllText(Path.Combine(tmp,"été 3.webm"),"video");
                    File.WriteAllText(Path.Combine(tmp,"été 1.mp4"),"video");
                    using (var first=new FirstOpen(jpeg))
                    {
                        first.Ready.GetAwaiter().GetResult();
                        using (var photo=first.Take())
                            Check(photo?.Size==new Size(96,64) && first.Take()==null,"transfer first image exactly once");
                    }
                    var closed=new FirstOpen(png);
                    closed.Dispose();
                    closed.Ready.GetAwaiter().GetResult();
                    Check(closed.Take()==null,"close during first open");
                    using (var missing=new FirstOpen(Path.Combine(tmp,"missing.jpg")))
                    {
                        missing.Ready.GetAwaiter().GetResult();
                        Check(missing.Failure is InvalidDataException && missing.Take()==null,"first open reports invalid file");
                    }
                    var list=Files.Folder(tmp);
                    Check(list.Count==3 && list.IndexOf(jpeg)<list.IndexOf(png),"natural sort, skip movies");
                    string turned=jpeg;
                    for (int i=1;i<=4;i++)
                    {
                        string name=Path.Combine(tmp,i+".jpg");
                        Files.Rotate(turned,name,1,1);
                        using (var p=Photo.Load(name)) Check(p.Image.Width==(i%2==0 ? 96 : 64),"JPEG turn "+i);
                        turned=name;
                    }
                    using (var a=Photo.Load(jpeg))
                    using (var b=Photo.Load(turned))
                    {
                        for (int y=0;y<a.Image.Height;y++)
                            for (int x=0;x<a.Image.Width;x++)
                                if (a.Image.GetPixel(x,y)!=b.Image.GetPixel(x,y)) throw new Exception("round-trip pixel mismatch");
                        Check(true,"four lossless rotations restore every decoded pixel");
                    }
                    foreach (int n in new[]{2,3})
                    {
                        string name=Path.Combine(tmp,"rotate-"+n+".jpg");
                        Files.Rotate(jpeg,name,n,1);
                        using (var p=Photo.Load(name)) Check(p.Image.GetPixel(n==2?80:14,n==2?48:80).R>200,"JPEG +"+n*90);
                    }
                    bool refused=false;
                    try { Files.Rotate(Path.Combine(tmp,"odd.jpg"),Path.Combine(tmp,"fail.jpg"),1,1); }
                    catch (InvalidDataException) { refused=true; }
                    Check(refused && !File.Exists(Path.Combine(tmp,"fail.jpg")),"reject partial MCU transform");
                    string pngTest=Path.Combine(tmp,"alpha.png");
                    using (var p=new Photo(new Bitmap(9,5,Photo.Format)))
                    {
                        for (int y=0;y<5;y++) for (int x=0;x<9;x++)
                            p.Image.SetPixel(x,y,Color.FromArgb(x*31,x*9+13,y*40,143));
                        Files.Commit(pngTest,false,s=>p.Write(s,".png"));
                    }
                    using (var originalPng=Photo.Load(pngTest))
                    using (var opaque=Photo.Load(jpeg))
                    using (var targetBitmap=new Bitmap(48,32))
                    {
                        using (var screen=Graphics.FromImage(targetBitmap))
                        {
                            Check(!originalPng.PaintFit(screen,new Rectangle(0,0,4,2)),"transparent image keeps alpha renderer");
                            Check(opaque.PaintFit(screen,new Rectangle(0,0,48,32)),"native fit for opaque image");
                        }
                        Check(targetBitmap.GetPixel(4,4).R>205 && targetBitmap.GetPixel(4,28).B>125,
                              "native rendering preserves top and bottom colors");
                        using (var device=Task.Run(GpuDisplay.Create).GetAwaiter().GetResult())
                        {
                            if (device==null) log.WriteLine("SKIP  hardware acceleration unavailable");
                            else
                            {
                                using (var screen=Graphics.FromImage(targetBitmap))
                                {
                                    screen.Clear(Color.Lime);
                                    Check(opaque.PaintGpu(device,screen,new Rectangle(2,2,44,28),targetBitmap.Size)==1,
                                          "GPU fit into a padded back buffer");
                                }
                                Check(targetBitmap.GetPixel(5,5).R>200 && targetBitmap.GetPixel(6,27).B>120 &&
                                      targetBitmap.GetPixel(1,1).G==255,"GPU orientation, stride and margins");
                                using (var screen=Graphics.FromImage(targetBitmap))
                                    Check(opaque.PaintGpu(device,screen,new Rectangle(-120,-72,192,128),targetBitmap.Size)==1,
                                          "GPU zoom and pan clip to viewport");
                                Check(targetBitmap.GetPixel(4,5).B>120,"GPU zoom samples the visible region");
                                using (var screen=Graphics.FromImage(targetBitmap))
                                    Check(originalPng.PaintGpu(device,screen,new Rectangle(0,0,4,2),targetBitmap.Size)==0,
                                          "GPU returns transparency to the alpha renderer");
                                var other=Path.Combine(tmp,"blue.png");
                                using (var flat=new Bitmap(96,64))
                                {
                                    using (var g=Graphics.FromImage(flat)) g.Clear(Color.Blue);
                                    flat.Save(other,System.Drawing.Imaging.ImageFormat.Png);
                                }
                                using (var blue=Photo.Load(other))
                                {
                                    foreach (var pic in new[]{opaque,blue,opaque})
                                    {
                                        using (var g=Graphics.FromImage(targetBitmap))
                                            Check(pic.PaintGpu(device,g,new Rectangle(0,0,48,32),targetBitmap.Size)==1,
                                                  "GPU same-size upload");
                                        var corner=targetBitmap.GetPixel(6,6);
                                        Check(pic==blue ? corner.B>240 && corner.R<10 : corner.R>200,
                                              "GPU frame belongs to the new photo");
                                    }
                                }
                                File.Delete(other);
                                device.DropSource();
                            }
                        }
                        using (var actualSize=new Bitmap(100,68))
                        {
                            using (var screen=Graphics.FromImage(actualSize))
                            {
                                screen.Clear(Color.Lime);
                                Check(opaque.PaintFit(screen,new Rectangle(2,2,96,64)),"native actual-size paint");
                            }
                            Check(actualSize.GetPixel(6,6).R>205 && actualSize.GetPixel(6,58).B>125 &&
                                  actualSize.GetPixel(1,1).G==255,"native actual-size orientation and margins");
                        }
                    }
                    using (var originalPng=Photo.Load(pngTest))
                    for (int turn=1;turn<=3;turn++)
                    {
                        string rotated=Path.Combine(tmp,"alpha"+turn+".png");
                        Files.Rotate(pngTest,rotated,turn,1);
                        using (var result=Photo.Load(rotated))
                        {
                            for(int y=0;y<5;y++) for(int x=0;x<9;x++)
                            {
                                int u=turn==1?4-y:turn==2?8-x:y,v=turn==1?x:turn==2?4-y:8-x;
                                if(originalPng.Image.GetPixel(x,y)!=result.Image.GetPixel(u,v))
                                    throw new Exception("PNG sample mismatch");
                            }
                            Check(true,"PNG color and alpha +"+(turn*90));
                        }
                    }
                    bool invalid=false;
                    try { HeifRotation.Write(new byte[]{0,0,0,20,109,101,116,97},1,Stream.Null); }
                    catch(InvalidDataException) { invalid=true; }
                    Check(invalid,"reject a truncated HEIF box");
                    string target=Path.Combine(tmp,BatchPlan.Filename(png,42,"album-{n}",".jpg"));
                    string names=Path.Combine(tmp,"numbering");
                    Directory.CreateDirectory(names);
                    foreach (int i in new[]{1,2,3}) File.Copy(png,Path.Combine(names,"photo"+i+".png"));
                    var original=Files.Folder(names);
                    var plan=new BatchPlan(original,names,"2026-###",".jpg",34,1,false,default);
                    Check(plan.Next==37 && plan.Targets.Select(Path.GetFileName).SequenceEqual(
                        new[]{"2026-034.jpg","2026-035.jpg","2026-036.jpg"}) && Files.Folder(names).Count==3,
                        "numbering dry run starts at 034");
                    Check(BatchPlan.Filename("cat#1.jpg",1034,"$N-###",".png")=="cat#1-1034.png","original name and overflow");
                    var renames=new BatchPlan(original,names,"$N-###",null,34,3,true,default);
                    File.Copy(png,renames.Targets[1]);
                    bool rolled=false;
                    try { renames.Rename(default,null); } catch (IOException) { rolled=original.All(File.Exists); }
                    Check(rolled && !File.Exists(renames.Targets[0]),"rename rollback after late collision");
                    File.Delete(renames.Targets[1]);
                    renames.Rename(default,null);
                    Check(renames.Targets.All(File.Exists) && renames.Next==43 && renames.Targets[2].EndsWith("photo3-040.png"),
                        "rename originals with increment 3");
                    BatchBox.Export(png,target,".jpg",48,90);
                    using (var result=Photo.Load(target))
                        Check(target.EndsWith("album-0042.jpg") && result.Image.Width==48,"batch rename and resize");
                    bool safe=false;
                    try { BatchBox.Export(png,target,null,0,90); } catch (IOException) { safe=true; }
                    Check(safe && !Directory.EnumerateFiles(tmp,"*.tmp").Any(),"no clobber");
                    Check(PrintPhoto.Layout(new Size(400,200),new RectangleF(0,0,100,100),0,96,100)==
                        new RectangleF(0,25,100,50),"print fit and center");
                    var fixture=Environment.GetEnvironmentVariable("QIK_TEST_HEIC");
                    if (!string.IsNullOrEmpty(fixture))
                    {
                        var sw=Stopwatch.StartNew();
                        using (var heic=Photo.Load(fixture))
                        {
                            Check(heic.Image.Width>0,"HEIC "+heic.Image.Size+" "+sw.ElapsedMilliseconds+" ms");
                            string next=fixture;
                            for (int n=1;n<=4;n++)
                            {
                                string turnedHeif=Path.Combine(tmp,"turn"+n+Files.Ext(fixture));
                                Files.Rotate(next,turnedHeif,1,1);
                                using(var result=Photo.Load(turnedHeif))
                                {
                                    var a=heic.Image; var b=result.Image;
                                    Check(b.Size==(n%2==0?a.Size:new Size(a.Height,a.Width)),"HEIC dimensions after turn "+n);
                                    if(n==4)
                                        for (int y=0;y<a.Height;y+=31) for(int x=0;x<a.Width;x+=31)
                                            if(a.GetPixel(x,y)!=b.GetPixel(x,y)) throw new Exception("HEIC round-trip mismatch");
                                }
                                next=turnedHeif;
                            }
                        }
                    }
                    else log.WriteLine("SKIP  Set QIK_TEST_HEIC to a local HEIC example");
                    using (var view=new Viewer(null))
                    using (var batch=new BatchBox(png))
                    using (var resize=new ResizeBox(new Size(1920,1080)))
                    {
                        foreach (Form form in new Form[]{view,batch,resize})
                        {
                            form.ShowInTaskbar=false; form.Opacity=0;
                            form.StartPosition=FormStartPosition.Manual; form.Location=new Point(-16000,-16000);
                            form.Show(); Application.DoEvents(); form.PerformLayout();
                            using (var img=new Bitmap(form.Width,form.Height))
                            {
                                form.DrawToBitmap(img,new Rectangle(Point.Empty,img.Size));
                                img.Save(Path.Combine(obj,form.GetType().Name+".png"),System.Drawing.Imaging.ImageFormat.Png);
                            }
                            form.Close();
                            Application.DoEvents();
                        }
                        Check(resize.WidthPx==1920,"render viewer and dialogs");
                    }
                    using (var actual=new Viewer(new FirstOpen(jpeg)) { Opacity=0,ShowInTaskbar=false,
                        StartPosition=FormStartPosition.Manual,Location=new Point(-15000,-15000) })
                    {
                        // Run with the same message loop as the production app. Manually pumping
                        // a queue after the last window closed can lose the UI synchronization context.
                        async Task<bool> Until(Func<bool> done)
                        {
                            var watch=Stopwatch.StartNew();
                            while (watch.ElapsedMilliseconds<6000) {
                                if (done()) return true;
                                await Task.Delay(15);
                            }
                            return false;
                        }
                        void Key(Keys key)
                        {
                            var msg=Message.Create(actual.Handle,0x0100,(IntPtr)(int)key,IntPtr.Zero);
                            actual.PreProcessMessage(ref msg);
                        }
                        Exception failure=null;
                        Control.CheckForIllegalCrossThreadCalls=true;
                        actual.Shown+=async (sender,args)=>
                        {
                            try
                            {
                                var status=actual.Controls.OfType<StatusStrip>().Single();
                                string count=" / "+Files.Folder(tmp).Count;
                                Check(await Until(()=>actual.Text.StartsWith(Path.GetFileName(jpeg)) &&
                                     status.Items[2].Text.EndsWith(count)),"open and enumerate folder in viewer");
                                var roots=actual.MainMenuStrip.Items.OfType<ToolStripMenuItem>().ToArray();
                                int[] counts={7,5,6,5,2};
                                for (int i=0;i<counts.Length;i++)
                                {
                                    var root=roots[i];
                                    root.ShowDropDown();
                                    root.DropDown.Close();
                                    root.ShowDropDown();
                                    Check(root.DropDownItems.Count==counts[i] && root.DropDownItems[0].Text.Length>0,
                                          "menu opens twice "+root.Text);
                                    root.DropDown.Close();
                                }
                                Check(roots[0].DropDownItems[1].Enabled && !roots[1].DropDownItems[1].Enabled,
                                      "menu actions reflect selection");
                                actual.Controls.OfType<Canvas>().Single().Focus();
                                await Task.Yield();
                                Check(roots.All(r=>!r.DropDown.Visible),"all menus closed");
                                Key(Keys.Space);
                                Check(await Until(()=>actual.Text.StartsWith(Path.GetFileName(png))),"Space skips video, current title "+actual.Text);
                                Key(Keys.Enter);
                                Check(actual.FormBorderStyle==FormBorderStyle.None && !status.Visible,"fullscreen enters");
                                Key(Keys.Enter);
                                Check(actual.FormBorderStyle==FormBorderStyle.Sizable && status.Visible,"fullscreen exits");
                                Key(Keys.Left);
                                Check(await Until(()=>actual.Text.StartsWith(Path.GetFileName(jpeg))),"previous image");
                            }
                            catch (Exception ex) { failure=ex; }
                            finally { actual.BeginInvoke((Action)actual.Close); }
                        };
                        Application.Run(actual);
                        if (failure!=null) throw new InvalidOperationException("Window test failed",failure);
                    }
                    log.WriteLine("PASS  suite completed");
                    return 0;
                }
                catch (Exception ex) { log.WriteLine(ex); return 1; }
                finally { Directory.Delete(tmp,true); }
            }
        }
    }
}
