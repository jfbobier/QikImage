using System.Drawing;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Photos.Tests
{
    [TestFixture, Category("Rendering")]
    public sealed class RenderingTests : FileTest
    {
        Photo opaque,transparent;

        [OneTimeSetUp]
        public void Prepare()
        {
            using (var marked=Pictures.Marked()) opaque=Photo.Load(Pictures.Save(marked,PathOf("opaque.jpg")));
            transparent=Photo.Load(Translucent(PathOf("alpha.png")));
        }

        [OneTimeTearDown]
        public void Release() { opaque?.Dispose(); transparent?.Dispose(); }

        internal static string Translucent(string path)
        {
            using (var photo=new Photo(new Bitmap(9,5,Photo.Format)))
            {
                for (int y=0;y<5;y++)
                    for (int x=0;x<9;x++)
                        photo.Image.SetPixel(x,y,Color.FromArgb(x*31,x*9+13,y*40,143));
                return Pictures.Save(photo,path);
            }
        }

        [Test]
        public void TransparentImageKeepsTheAlphaRenderer()
        {
            using (var target=new Bitmap(48,32))
            using (var g=Graphics.FromImage(target))
                Assert.That(transparent.PaintFit(g,new Rectangle(0,0,4,2)),Is.False);
        }

        [Test]
        public void NativeFitDrawsTopAndBottomInPlace()
        {
            using (var target=new Bitmap(48,32))
            {
                using (var g=Graphics.FromImage(target))
                    Assert.That(opaque.PaintFit(g,new Rectangle(0,0,48,32)),Is.True);
                Assert.That(target.GetPixel(4,4).R,Is.GreaterThan(205),"red corner");
                Assert.That(target.GetPixel(4,28).B,Is.GreaterThan(125),"blue bottom");
            }
        }

        [Test]
        public void NativeActualSizeKeepsOrientationAndMargins()
        {
            using (var target=new Bitmap(100,68))
            {
                using (var g=Graphics.FromImage(target))
                {
                    g.Clear(Color.Lime);
                    Assert.That(opaque.PaintFit(g,new Rectangle(2,2,96,64)),Is.True);
                }
                Assert.That(target.GetPixel(6,6).R,Is.GreaterThan(205));
                Assert.That(target.GetPixel(6,58).B,Is.GreaterThan(125));
                Assert.That(target.GetPixel(1,1).G,Is.EqualTo(255),"margin untouched");
            }
        }
    }

    [TestFixture, Category("GPU")]
    public sealed class GpuTests : FileTest
    {
        GpuDisplay device;
        Photo opaque,transparent,blue;

        [OneTimeSetUp]
        public void Prepare()
        {
            device=Task.Run(GpuDisplay.Create).GetAwaiter().GetResult();
            if (device==null) Assert.Ignore("Direct3D 11 and Direct2D are unavailable");
            using (var marked=Pictures.Marked()) opaque=Photo.Load(Pictures.Save(marked,PathOf("opaque.jpg")));
            transparent=Photo.Load(RenderingTests.Translucent(PathOf("alpha.png")));
            using (var flat=new Bitmap(96,64))
            {
                using (var g=Graphics.FromImage(flat)) g.Clear(Color.Blue);
                flat.Save(PathOf("blue.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            blue=Photo.Load(PathOf("blue.png"));
        }

        [OneTimeTearDown]
        public void Release()
        {
            opaque?.Dispose(); transparent?.Dispose(); blue?.Dispose(); device?.Dispose();
        }

        static int Paint(Photo photo,GpuDisplay device,Bitmap target,Rectangle area)
        {
            using (var g=Graphics.FromImage(target)) return photo.PaintGpu(device,g,area,target.Size);
        }

        [Test]
        public void FitsIntoAPaddedBackBuffer()
        {
            using (var target=new Bitmap(48,32))
            {
                using (var g=Graphics.FromImage(target)) g.Clear(Color.Lime);
                Assert.That(Paint(opaque,device,target,new Rectangle(2,2,44,28)),Is.EqualTo(1));
                Assert.That(target.GetPixel(5,5).R,Is.GreaterThan(200));
                Assert.That(target.GetPixel(6,27).B,Is.GreaterThan(120));
                Assert.That(target.GetPixel(1,1).G,Is.EqualTo(255),"margin untouched");
            }
        }

        [Test]
        public void ZoomAndPanSampleOnlyTheVisibleRegion()
        {
            using (var target=new Bitmap(48,32))
            {
                Assert.That(Paint(opaque,device,target,new Rectangle(-120,-72,192,128)),Is.EqualTo(1));
                Assert.That(target.GetPixel(4,5).B,Is.GreaterThan(120));
            }
        }

        [Test]
        public void TransparencyReturnsToTheCpu()
        {
            using (var target=new Bitmap(48,32))
                Assert.That(Paint(transparent,device,target,new Rectangle(0,0,4,2)),Is.EqualTo(0));
        }

        [Test]
        public void ANewPhotoReplacesTheTextureAtTheSameSize()
        {
            using (var target=new Bitmap(48,32))
                foreach (var photo in new[]{opaque,blue,opaque})
                {
                    Assert.That(Paint(photo,device,target,new Rectangle(0,0,48,32)),Is.EqualTo(1));
                    var corner=target.GetPixel(6,6);
                    if (photo==blue) Assert.That(corner.B>240 && corner.R<10,Is.True,"blue frame");
                    else Assert.That(corner.R,Is.GreaterThan(200),"red frame");
                }
        }
    }
}
