using System.IO;
using NUnit.Framework;

namespace Photos.Tests
{
    // Every EXIF orientation through the viewer's decoder and the lossless JPEG turn.
    [TestFixture, Category("Orientation")]
    public sealed class OrientationTests : FileTest
    {
        byte[] stored;
        Raster storedPixels;

        [OneTimeSetUp]
        public void Prepare()
        {
            // 64 × 48 is a whole number of MCUs, so every turn is perfect.
            using (var image=Pictures.Quadrants(64,48)) stored=Pictures.Jpeg(image);
            string plain=PathOf("plain.jpg");
            File.WriteAllBytes(plain,stored);
            storedPixels=Raster.Load(plain);
            Assert.That(storedPixels.Layout(),Is.EqualTo("RGBY"),"quadrant fixture");
        }

        string Tagged(int tag)
        {
            string path=PathOf("tag"+tag+".jpg");
            if (!File.Exists(path)) File.WriteAllBytes(path,Pictures.WithOrientation(stored,tag));
            return path;
        }

        [Test]
        public void DecodeAppliesTheExifOrientation([Range(1,8)] int tag)
        {
            var expected=storedPixels.Oriented(tag);
            using (var photo=Photo.Load(Tagged(tag)))
            {
                Assert.That(photo.Orientation,Is.EqualTo(tag),"tag read");
                Assert.That(photo.Size,Is.EqualTo(expected.Size),"size");
                Assert.That(Raster.Of(photo).Layout(),Is.EqualTo(expected.Layout()),"quadrants TL TR BL BR");
            }
        }

        [Test]
        public void LosslessTurnRotatesTheDisplayedImage([Range(1,8)] int tag,[Values(1,2,3)] int turns)
        {
            string source=Tagged(tag),target=PathOf("tag"+tag+"-turn"+turns+".jpg");
            if (File.Exists(target)) File.Delete(target);
            Raster shown;
            int read;
            using (var photo=Photo.Load(source)) { shown=Raster.Of(photo); read=photo.Orientation; }
            Files.Rotate(source,target,turns,read);
            using (var photo=Photo.Load(target))
            {
                Assert.That(photo.Orientation,Is.EqualTo(tag),"the orientation tag is copied");
                Assert.That(Raster.Of(photo).Layout(),Is.EqualTo(shown.Turned(turns).Layout()),"quadrants TL TR BL BR");
            }
        }
    }
}
