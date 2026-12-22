using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Resources;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NUnit.Framework;

namespace Photos.Tests
{
    [TestFixture, Category("UI")]
    public sealed class LocaleTests
    {
        [TestCase("en","&File")]
        [TestCase("fr","&Fichier")]
        [TestCase("es","&Archivo")]
        [TestCase("pt","&Arquivo")]
        [TestCase("zh-Hans","文件(&F)")]
        public void MenusAreTranslated(string code,string file)
        {
            try
            {
                Locale.Set(code,false);
                Assert.That(Locale.T("File"),Is.EqualTo(file));
            }
            finally { Locale.Set("en",false); }
        }

        [Test]
        public void EveryLanguageDefinesEveryString()
        {
            var table=new ResourceManager("Photos.Strings",typeof(Locale).Assembly);
            var english=Keys(table.GetResourceSet(CultureInfo.InvariantCulture,true,false));
            Assert.Multiple(()=>
            {
                foreach (string code in Locale.Codes.Skip(1))
                {
                    var set=table.GetResourceSet(CultureInfo.GetCultureInfo(code),true,false);
                    Assert.That(set,Is.Not.Null,code+" satellite assembly");
                    if (set!=null) Assert.That(Keys(set),Is.EquivalentTo(english),code);
                }
            });
        }

        static string[] Keys(ResourceSet set) =>
            set.Cast<DictionaryEntry>().Where(e=>!string.IsNullOrWhiteSpace(e.Value as string)).Select(e=>(string)e.Key).ToArray();
    }

    [TestFixture, Apartment(ApartmentState.STA), Category("UI")]
    public sealed class ViewerTests : FileTest
    {
        [OneTimeSetUp]
        public void Prepare() => Control.CheckForIllegalCrossThreadCalls=true;

        string SavePhoto(string folder,string name)
        {
            using (var photo=Pictures.Marked()) return Pictures.Save(photo,Path.Combine(folder,name));
        }

        static T Offscreen<T>(T form) where T : Form
        {
            form.ShowInTaskbar=false;
            form.Opacity=0;
            form.StartPosition=FormStartPosition.Manual;
            form.Location=new Point(-16000,-16000);
            return form;
        }

        // Run a script inside the production message loop, then close the window.
        // NUnit installs its own context on the test thread and Windows Forms only
        // replaces a default one, so install the context the application gets.
        static void Drive(Viewer viewer,Func<Task> script)
        {
            Exception failure=null;
            viewer.Shown+=async (sender,args)=>
            {
                try { await script(); }
                catch (Exception ex) { failure=ex; }
                finally { viewer.BeginInvoke((Action)viewer.Close); }
            };
            var previous=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            try { Application.Run(viewer); }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
            if (failure!=null) ExceptionDispatchInfo.Capture(failure).Throw();
        }

        static async Task<bool> Until(Func<bool> done,int milliseconds=6000)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds<milliseconds)
            {
                if (done()) return true;
                await Task.Delay(15);
            }
            return done();
        }

        static void Key(Form form,Keys key)
        {
            var message=Message.Create(form.Handle,0x0100,(IntPtr)(int)key,IntPtr.Zero);
            form.PreProcessMessage(ref message);
        }

        static string Position(Viewer viewer) => viewer.Controls.OfType<StatusStrip>().Single().Items[2].Text.Trim();

        [Test]
        public void ViewerAndDialogsRender()
        {
            string renders=Path.Combine(TestContext.CurrentContext.WorkDirectory,"renders");
            Directory.CreateDirectory(renders);
            string sample=SavePhoto(NewFolder("render"),"sample.png");
            using (var view=Offscreen(new Viewer(null)))
            using (var batch=Offscreen(new BatchBox(sample)))
            using (var resize=Offscreen(new ResizeBox(new Size(1920,1080))))
            {
                foreach (Form form in new Form[]{view,batch,resize})
                {
                    form.Show();
                    Application.DoEvents();
                    form.PerformLayout();
                    string file=Path.Combine(renders,form.GetType().Name+".png");
                    using (var image=new Bitmap(form.Width,form.Height))
                    {
                        form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                        image.Save(file,ImageFormat.Png);
                    }
                    TestContext.AddTestAttachment(file);
                    form.Close();
                    Application.DoEvents();
                }
                Assert.That(resize.WidthPx,Is.EqualTo(1920));
            }
        }

        [Test]
        public void BrowsesTheFolderWithKeysAndMenus()
        {
            string folder=NewFolder("browse");
            string jpeg=SavePhoto(folder,"été 2.jpg");
            SavePhoto(folder,"été 10.png");
            File.WriteAllText(Path.Combine(folder,"été 3.webm"),"video");
            File.WriteAllText(Path.Combine(folder,"été 1.mp4"),"video");
            var viewer=Offscreen(new Viewer(new FirstOpen(jpeg)));
            Drive(viewer,async ()=>
            {
                Assert.That(await Until(()=>viewer.Text.StartsWith("été 2.jpg") && Position(viewer)=="1 / 2"),
                            "open and enumerate the folder");
                var roots=viewer.MainMenuStrip.Items.OfType<ToolStripMenuItem>().ToArray();
                int[] counts={7,5,6,5,2};
                for (int i=0;i<counts.Length;i++)
                {
                    roots[i].ShowDropDown();
                    roots[i].DropDown.Close();
                    roots[i].ShowDropDown();
                    Assert.That(roots[i].DropDownItems.Count,Is.EqualTo(counts[i]),"items in "+roots[i].Text);
                    Assert.That(roots[i].DropDownItems[0].Text,Is.Not.Empty);
                    roots[i].DropDown.Close();
                }
                Assert.That(roots[0].DropDownItems[1].Enabled,Is.True,"Save as with a photo");
                Assert.That(roots[1].DropDownItems[1].Enabled,Is.False,"Crop without a selection");
                viewer.Controls.OfType<Canvas>().Single().Focus();
                await Task.Yield();
                Assert.That(roots.All(r=>!r.DropDown.Visible),Is.True,"menus closed");

                Key(viewer,Keys.Space);
                Assert.That(await Until(()=>viewer.Text.StartsWith("été 10.png")),"Space skips the videos");
                var status=viewer.Controls.OfType<StatusStrip>().Single();
                Key(viewer,Keys.Enter);
                Assert.That(viewer.FormBorderStyle==FormBorderStyle.None && !status.Visible,Is.True,"full screen");
                Key(viewer,Keys.Enter);
                Assert.That(viewer.FormBorderStyle==FormBorderStyle.Sizable && status.Visible,Is.True,"windowed");
                Key(viewer,Keys.Left);
                Assert.That(await Until(()=>viewer.Text.StartsWith("été 2.jpg")),"previous image");
            });
        }

        [Test]
        public void SpaceWhileOpeningAnotherFolderDoesNotBrowseTheOldOne()
        {
            string old=NewFolder("old"),fresh=NewFolder("new");
            string first=SavePhoto(old,"a1.jpg");
            SavePhoto(old,"a2.jpg");
            string other=SavePhoto(fresh,"b1.jpg");
            var viewer=Offscreen(new Viewer(new FirstOpen(first)));
            Drive(viewer,async ()=>
            {
                Assert.That(await Until(()=>viewer.Text.StartsWith("a1.jpg") && Position(viewer)=="1 / 2"),"first folder");
                viewer.Open(other);
                Key(viewer,Keys.Space);
                bool opened=await Until(()=>viewer.Text.StartsWith("b1.jpg") && Position(viewer)=="1 / 1");
                Assert.That(opened,"the requested file, shown "+viewer.Text);
                await Task.Delay(250);
                Assert.That(viewer.Text,Does.StartWith("b1.jpg"));
            });
        }
    }
}
