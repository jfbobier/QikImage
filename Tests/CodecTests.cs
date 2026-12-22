using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Photos.Tests
{
    [TestFixture, Category("Codecs")]
    public sealed class CodecTests : FileTest
    {
        static readonly string[] Builtin={"jpg","png","bmp","gif","tif"};
        static readonly string[] Extra={"webp","jxl","avif"};

        [TestCaseSource(nameof(Builtin))]
        public void RoundTripsABuiltInFormat(string ext) => RoundTrip(ext);

        [TestCaseSource(nameof(Extra)), Category("ImageMagick")]
        public void RoundTripsAnImageMagickFormat(string ext)
        {
            if (Core.HasExtra()==0) Assert.Ignore("ImageMagick 7 is not installed");
            RoundTrip(ext);
        }

        void RoundTrip(string ext)
        {
            string file=PathOf("converted."+ext);
            using (var photo=Pictures.Marked()) Pictures.Save(photo,file);
            using (var read=Photo.Load(file))
            {
                Assert.That(read.Size,Is.EqualTo(new Size(96,64)));
                Assert.That(read.Image.GetPixel(12,12).R,Is.GreaterThan(190));
            }
        }

        [TestCase("photo.jpg","jpg")]
        [TestCase("photo.JPEG","jpg")]
        [TestCase("photo.jpe","jpg")]
        [TestCase("photo.jfif","jpg")]
        [TestCase("scan.tiff","tif")]
        [TestCase("scan.TIF","tif")]
        [TestCase("logo.png","png")]
        [TestCase("phone.heic","heic")]
        public void SaveAsStartsFromTheSourceFormat(string file,string expected) =>
            Assert.That(Files.EncoderName(file),Is.EqualTo(expected));

        [Test]
        public void CropThenLanczosResize()
        {
            using (var photo=Pictures.Marked())
            using (var crop=photo.Crop(new Rectangle(1,1,16,16)))
            using (var small=crop.Resize(7,5))
            {
                Assert.That(small.Size,Is.EqualTo(new Size(7,5)));
                Assert.That(small.Image.GetPixel(3,2).R,Is.EqualTo(255));
            }
        }

        [TestCase(5,3)]
        [TestCase(37,23)]
        [TestCase(200,140)]
        public void LanczosKeepsAFlatTranslucentColor(int width,int height)
        {
            var color=Color.FromArgb(128,10,200,30);
            using (var photo=new Photo(new Bitmap(64,40,Photo.Format)))
            {
                using (var g=Graphics.FromImage(photo.Image)) { g.CompositingMode=CompositingMode.SourceCopy; g.Clear(color); }
                using (var resized=photo.Resize(width,height))
                {
                    int worst=Raster.Of(resized).Pixels.Select(p=>Color.FromArgb(p)).Max(c=>new[]{
                        Math.Abs(c.A-color.A),Math.Abs(c.R-color.R),Math.Abs(c.G-color.G),Math.Abs(c.B-color.B)}.Max());
                    Assert.That(worst,Is.LessThanOrEqualTo(1));
                }
            }
        }

        [Test]
        public void JpegFlattensTransparencyOnWhite()
        {
            string file=PathOf("clear.jpg");
            using (var photo=new Photo(new Bitmap(32,32,Photo.Format))) Pictures.Save(photo,file);
            var c=Color.FromArgb(Raster.Load(file)[16,16]);
            Assert.That(Math.Min(c.R,Math.Min(c.G,c.B)),Is.GreaterThan(245));
        }

        [Test]
        public void ResizeRefusesSizesBeyondTheLimits()
        {
            using (var photo=Pictures.Marked())
            {
                Assert.Throws<ArgumentException>(()=>photo.Resize(70000,10),"side over 65,535");
                Assert.Throws<ArgumentException>(()=>photo.Resize(20000,6000),"area over 100 MP");
            }
        }

        [Test]
        public void FailedWriteLeavesNoFileBehind()
        {
            string folder=NewFolder("failed"),target=Path.Combine(folder,"out.png");
            Assert.Throws<InvalidOperationException>(()=>Files.Commit(target,false,s=>
            {
                s.WriteByte(1);
                throw new InvalidOperationException("encoder failed");
            }));
            Assert.That(Directory.EnumerateFileSystemEntries(folder),Is.Empty);
        }

        [Test]
        public void CommitReplacesOnlyWhenAsked()
        {
            string folder=NewFolder("commit"),target=Path.Combine(folder,"out.bin");
            File.WriteAllText(target,"keep");
            Assert.Throws<IOException>(()=>Files.Commit(target,false,s=>s.WriteByte(1)));
            Assert.That(File.ReadAllText(target),Is.EqualTo("keep"));
            Files.Commit(target,true,s=>s.WriteByte(1));
            Assert.That(File.ReadAllBytes(target),Is.EqualTo(new byte[]{1}));
            Assert.That(Directory.EnumerateFiles(folder),Has.Exactly(1).Items,"no temporary files");
        }

        [Test]
        public void FolderListsImagesInNaturalOrderWithoutVideos()
        {
            string folder=NewFolder("listing");
            using (var photo=Pictures.Marked())
            {
                Pictures.Save(photo,Path.Combine(folder,"été 10.png"));
                Pictures.Save(photo,Path.Combine(folder,"été 2.jpg"));
            }
            File.WriteAllText(Path.Combine(folder,"été 3.webm"),"video");
            File.WriteAllText(Path.Combine(folder,"été 1.mp4"),"video");
            Assert.That(Files.Folder(folder).Select(Path.GetFileName),Is.EqualTo(new[]{"été 2.jpg","été 10.png"}));
        }

        [Test]
        public void FirstOpenHandsOverTheImageExactlyOnce()
        {
            string jpeg;
            using (var photo=Pictures.Marked()) jpeg=Pictures.Save(photo,PathOf("first.jpg"));
            using (var first=new FirstOpen(jpeg))
            {
                first.Ready.GetAwaiter().GetResult();
                using (var photo=first.Take())
                {
                    Assert.That(photo?.Size,Is.EqualTo(new Size(96,64)));
                    Assert.That(first.Take(),Is.Null);
                }
            }
        }

        [Test]
        public void ClosingDuringTheFirstOpenReleasesTheImage()
        {
            string png;
            using (var photo=Pictures.Marked()) png=Pictures.Save(photo,PathOf("closed.png"));
            var closed=new FirstOpen(png);
            closed.Dispose();
            closed.Ready.GetAwaiter().GetResult();
            Assert.That(closed.Take(),Is.Null);
        }

        [Test]
        public void FirstOpenReportsAMissingFile()
        {
            using (var missing=new FirstOpen(PathOf("missing.jpg")))
            {
                missing.Ready.GetAwaiter().GetResult();
                Assert.That(missing.Failure,Is.InstanceOf<InvalidDataException>());
                Assert.That(missing.Take(),Is.Null);
            }
        }
    }

    [TestFixture, Category("ImageMagick")]
    public sealed class ImageMagickTests : FileTest
    {
        [OneTimeSetUp]
        public void RequireImageMagick()
        {
            if (Core.HasExtra()==0) Assert.Ignore("ImageMagick 7 is not installed");
        }

        [Test]
        public void LayeredPhotoshopFileShowsTheComposite()
        {
            // 200 × 100 red composite, then a full red layer and a 40 × 30 blue layer.
            using (var photo=Photo.Load(Pictures.Fixture("layered.psd")))
            {
                Assert.That(photo.Size,Is.EqualTo(new Size(200,100)));
                Assert.That(photo.Image.GetPixel(100,50).ToArgb(),Is.EqualTo(Color.Red.ToArgb()));
            }
        }

        [Test]
        public void HugeImageIsRefusedBeforeItIsDecoded()
        {
            // 144 megapixels of RLE data take 7 MB on disk but over 1.6 GB inside ImageMagick.
            string huge=PathOf("huge.psd");
            File.WriteAllBytes(huge,Pictures.BlankPsd(12000,12000));
            var self=System.Diagnostics.Process.GetCurrentProcess();
            self.Refresh();
            long peak=self.PeakWorkingSet64;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            Assert.Throws<InvalidDataException>(()=>Photo.Load(huge).Dispose());
            watch.Stop();
            self.Refresh();
            Assert.That((self.PeakWorkingSet64-peak)>>20,Is.LessThan(512),"MiB added to the peak working set");
            Assert.That(watch.Elapsed,Is.LessThan(TimeSpan.FromSeconds(20)));
        }
    }
}
