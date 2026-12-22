using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;

namespace Photos.Tests
{
    [TestFixture, Category("Rotation")]
    public sealed class JpegRotationTests : FileTest
    {
        string jpeg;

        [OneTimeSetUp]
        public void Prepare()
        {
            using (var photo=Pictures.Marked()) jpeg=Pictures.Save(photo,PathOf("marked.jpg"));
        }

        [Test]
        public void FourQuarterTurnsRestoreEveryDecodedPixel()
        {
            string turned=jpeg;
            for (int i=1;i<=4;i++)
            {
                string next=PathOf("chain"+i+".jpg");
                Files.Rotate(turned,next,1,1);
                using (var photo=Photo.Load(next))
                    Assert.That(photo.Width,Is.EqualTo(i%2==0 ? 96 : 64),"width after turn "+i);
                turned=next;
            }
            Assert.That(Raster.Load(turned).Differences(Raster.Load(jpeg)),Is.EqualTo(0));
        }

        [TestCase(2,80,48)]
        [TestCase(3,14,80)]
        public void TurnMovesTheMarkedCorner(int turns,int x,int y)
        {
            string target=PathOf("corner"+turns+".jpg");
            Files.Rotate(jpeg,target,turns,1);
            using (var photo=Photo.Load(target))
                Assert.That(photo.Image.GetPixel(x,y).R,Is.GreaterThan(200));
        }

        [Test]
        public void RefusesAPartialEdgeBlock()
        {
            string odd,fail=PathOf("fail.jpg");
            using (var photo=Pictures.Marked())
            using (var crop=photo.Crop(new Rectangle(0,0,55,41)))
                odd=Pictures.Save(crop,PathOf("odd.jpg"));
            Assert.Throws<InvalidDataException>(()=>Files.Rotate(odd,fail,1,1));
            Assert.That(File.Exists(fail),Is.False);
        }

        [Test]
        public void RefusesAnExistingSameOrDifferentFormatTarget()
        {
            string taken=PathOf("taken.jpg");
            File.WriteAllText(taken,"keep");
            Assert.Multiple(()=>
            {
                Assert.Throws<IOException>(()=>Files.Rotate(jpeg,taken,1,1),"existing target");
                Assert.Throws<IOException>(()=>Files.Rotate(jpeg,jpeg,1,1),"same file");
                Assert.Throws<IOException>(()=>Files.Rotate(jpeg,PathOf("other.png"),1,1),"different format");
                Assert.Throws<IOException>(()=>Files.Rotate(jpeg,PathOf("zero.jpg"),0,1),"zero turns");
            });
            Assert.That(File.ReadAllText(taken),Is.EqualTo("keep"));
        }
    }

    [TestFixture, Category("Rotation")]
    public sealed class PngRotationTests : FileTest
    {
        [Test]
        public void ColorAndAlphaSamplesMoveExactly([Values(1,2,3)] int turns)
        {
            string source=PathOf("alpha"+turns+".png"),target=PathOf("alpha"+turns+"-turned.png");
            using (var photo=new Photo(new Bitmap(9,5,Photo.Format)))
            {
                for (int y=0;y<5;y++)
                    for (int x=0;x<9;x++)
                        photo.Image.SetPixel(x,y,Color.FromArgb(x*31,x*9+13,y*40,143));
                Pictures.Save(photo,source);
            }
            Files.Rotate(source,target,turns,1);
            Assert.That(Raster.Load(target).Differences(Raster.Load(source).Turned(turns)),Is.EqualTo(0));
        }

        [TestCase(PixelFormat.Format1bppIndexed,1)]
        [TestCase(PixelFormat.Format4bppIndexed,4)]
        [TestCase(PixelFormat.Format8bppIndexed,8)]
        public void PaletteImagesKeepTheirBitDepth(PixelFormat format,int bits)
        {
            // An odd size leaves partly filled bytes at the end of every row.
            string source=Indexed(PathOf(bits+"bit.png"),format,bits,13,7);
            var header=Pictures.PngHeader(source);
            Assume.That(header,Is.EqualTo((bits,3)),"GDI+ should write a palette PNG at this depth");
            var original=Raster.Load(source);
            for (int turns=1;turns<=3;turns++)
            {
                string target=PathOf(bits+"bit-"+turns+".png");
                Files.Rotate(source,target,turns,1);
                Assert.That(Pictures.PngHeader(target),Is.EqualTo(header),"header after +"+turns*90);
                Assert.That(Raster.Load(target).Differences(original.Turned(turns)),Is.EqualTo(0),"pixels after +"+turns*90);
            }
        }

        [Test]
        public void InterlacedImagesTurnExactly([Values(1,2,3)] int turns)
        {
            string source=Pictures.Fixture("interlaced.png"),target=PathOf("interlaced-"+turns+".png");
            Assume.That(File.ReadAllBytes(source)[28],Is.EqualTo(1),"Adam7 fixture");
            Files.Rotate(source,target,turns,1);
            Assert.That(Raster.Load(target).Differences(Raster.Load(source).Turned(turns)),Is.EqualTo(0));
        }

        [Test]
        public void RefusesAnAnimatedImage()
        {
            string still=PathOf("still.png"),animated=PathOf("animated.png");
            using (var photo=Pictures.Marked(16,16)) Pictures.Save(photo,still);
            var bytes=File.ReadAllBytes(still);
            // An acTL chunk directly after IHDR marks an APNG.
            byte[] actl={0,0,0,8,(byte)'a',(byte)'c',(byte)'T',(byte)'L',0,0,0,2,0,0,0,0,0,0,0,0};
            File.WriteAllBytes(animated,bytes.Take(33).Concat(actl).Concat(bytes.Skip(33)).ToArray());
            Assert.Throws<InvalidDataException>(()=>Files.Rotate(animated,PathOf("animated-turned.png"),1,1));
        }

        static string Indexed(string path,PixelFormat format,int bits,int width,int height)
        {
            int colors=1<<bits;
            using (var bitmap=new Bitmap(width,height,format))
            {
                var palette=bitmap.Palette;
                for (int i=0;i<palette.Entries.Length;i++)
                    palette.Entries[i]=Color.FromArgb(255,i*53%256,i*97%256,i*151%256);
                bitmap.Palette=palette;
                var data=bitmap.LockBits(new Rectangle(0,0,width,height),ImageLockMode.WriteOnly,format);
                try
                {
                    var row=new byte[data.Stride];
                    for (int y=0;y<height;y++)
                    {
                        Array.Clear(row,0,row.Length);
                        for (int x=0;x<width;x++)
                        {
                            int index=(x*3+y*5)%colors,bit=x*bits;
                            row[bit/8]|=(byte)(index<<(8-bits-bit%8));
                        }
                        Marshal.Copy(row,0,IntPtr.Add(data.Scan0,y*data.Stride),row.Length);
                    }
                }
                finally { bitmap.UnlockBits(data); }
                bitmap.Save(path,ImageFormat.Png);
            }
            return path;
        }
    }
}
