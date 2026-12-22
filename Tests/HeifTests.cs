using System;
using System.IO;
using NUnit.Framework;

namespace Photos.Tests
{
    // Structure tests run everywhere. Decoding tests need a HEIF decoder in Windows or ImageMagick.
    [TestFixture, Category("HEIF")]
    public sealed class HeifTests : FileTest
    {
        static byte[] Turn(byte[] file,int turns)
        {
            using (var output=new MemoryStream())
            {
                // Write patches offsets in the array it receives.
                HeifRotation.Write((byte[])file.Clone(),turns,output);
                return output.ToArray();
            }
        }

        [Test]
        public void AddsAnEssentialRotationAndMovesNoMediaBytes([Values(1,2,3)] int turns,[Values] bool mediaFirst)
        {
            var spec=new HeifFile { MediaFirst=mediaFirst };
            int size=spec.Size(64,48);
            spec.Add(1,size);
            spec.Add(2,size);
            var file=spec.Build();
            var before=new HeifView(file);
            var after=new HeifView(Turn(file,turns));
            Assert.Multiple(()=>
            {
                // HEIF counts counterclockwise quarter turns.
                Assert.That(after.Angle(1),Is.EqualTo((4-turns)%4));
                Assert.That(after.RotationIsEssential(1),Is.True);
                Assert.That(after.Angle(2),Is.Null,"an unrelated image");
                Assert.That(after.Payload(1),Is.EqualTo(before.Payload(1)));
                Assert.That(after.Payload(2),Is.EqualTo(before.Payload(2)));
            });
        }

        [Test]
        public void ReusesAnEquivalentRotationProperty()
        {
            var spec=new HeifFile();
            int size=spec.Size(64,48),half=spec.Rotation(2),quarter=spec.Rotation(1);
            spec.Add(1,size,half);
            var after=new HeifView(Turn(spec.Build(),1));
            Assert.That(after.RotationProperty(1),Is.EqualTo(quarter));
            Assert.That(after.PropertyCount,Is.EqualTo(3),"no property added");
        }

        [Test]
        public void NeverEditsARotationSharedWithAnotherImage()
        {
            var spec=new HeifFile();
            int size=spec.Size(64,48),shared=spec.Rotation(1);
            spec.Add(1,size,shared);
            spec.Add(2,size,shared);
            var after=new HeifView(Turn(spec.Build(),1));
            Assert.That(after.Angle(1),Is.EqualTo(0));
            Assert.That(after.RotationProperty(2),Is.EqualTo(shared));
            Assert.That(after.Angle(2),Is.EqualTo(1));
        }

        [Test]
        public void TurnsThumbnailsAndAuxiliaryImagesWithThePrimary()
        {
            var spec=new HeifFile();
            int size=spec.Size(64,48),small=spec.Size(16,12);
            spec.Add(1,size);
            spec.Add(2,small);
            spec.Add(3,size);
            spec.Add(4,small);
            spec.Add(5);
            spec.Reference("thmb",2,1);
            spec.Reference("auxl",3,1);  // alpha or depth of the primary image
            spec.Reference("auxl",4,2);  // alpha of the thumbnail
            spec.Reference("cdsc",5,1);  // Exif metadata
            var after=new HeifView(Turn(spec.Build(),1));
            Assert.Multiple(()=>
            {
                foreach (int item in new[]{1,2,3,4}) Assert.That(after.Angle(item),Is.EqualTo(3),"item "+item);
                Assert.That(after.Angle(5),Is.Null,"metadata item");
            });
        }

        [Test]
        public void LeavesGridTilesAlone()
        {
            // The usual iPhone layout: the primary image is a grid of coded tiles.
            var spec=new HeifFile();
            int size=spec.Size(64,48),tile=spec.Size(32,48);
            spec.Add(1,size);
            spec.Add(10,tile);
            spec.Add(11,tile);
            spec.Reference("dimg",1,10,11);
            var after=new HeifView(Turn(spec.Build(),1));
            Assert.That(after.Angle(1),Is.EqualTo(3));
            Assert.That(after.Angle(10),Is.Null);
            Assert.That(after.Angle(11),Is.Null);
        }

        [Test]
        public void TurnsAnHdrToneMapWithThePhotoAndGainMap()
        {
            // The iPhone layout since iOS 18: a grid photo, a hidden grid gain map that
            // is also Apple's auxiliary image, and a tone map deriving from both that an
            // alternative group prefers. Every item starts with its own 0° rotation.
            var spec=new HeifFile();
            int size=spec.Size(64,48),tile=spec.Size(32,48),map=spec.Size(32,24),upright=spec.Rotation(0);
            spec.Add(43,size,upright); spec.Type(43,"grid");
            spec.Add(1,tile); spec.Add(2,tile); spec.Add(3,map);
            spec.Add(61,map,upright); spec.Type(61,"grid");
            spec.Add(63,size,upright); spec.Type(63,"tmap");
            spec.Add(44); spec.Type(44,"Exif");
            spec.Primary=43;
            spec.Reference("dimg",43,1,2);
            spec.Reference("cdsc",44,43,63);
            spec.Reference("dimg",61,3);
            spec.Reference("auxl",61,43);
            spec.Reference("dimg",63,43,61);
            spec.Group("altr",64,63,43);
            var after=new HeifView(Turn(spec.Build(),1));
            Assert.Multiple(()=>
            {
                foreach (int item in new[]{43,61,63}) Assert.That(after.Angle(item),Is.EqualTo(3),"item "+item);
                foreach (int item in new[]{1,2,3}) Assert.That(after.Angle(item),Is.Null,"tile "+item);
                Assert.That(after.Angle(44),Is.Null,"Exif");
            });
        }

        [Test]
        public void TurnsAToneMapWhoseGainMapOnlyFeedsIt()
        {
            // The ISO layout without Apple's auxiliary link: only the tone map uses the gain map.
            var spec=new HeifFile();
            int size=spec.Size(64,48),map=spec.Size(32,24);
            spec.Add(1,size);
            spec.Add(2,map);
            spec.Add(3,size); spec.Type(3,"tmap");
            spec.Reference("dimg",3,1,2);
            spec.Group("altr",10,3,1);
            var after=new HeifView(Turn(spec.Build(),2));
            Assert.Multiple(()=>
            {
                foreach (int item in new[]{1,2,3}) Assert.That(after.Angle(item),Is.EqualTo(2),"item "+item);
            });
        }

        [TestCase("mirrored primary")]
        [TestCase("crop after rotation")]
        [TestCase("two rotations")]
        [TestCase("overlay derived from the primary")]
        [TestCase("tone map at another angle")]
        [TestCase("alternative to the primary")]
        [TestCase("movie track")]
        public void RefusesALayoutItCannotTurnSafely(string layout)
        {
            var spec=new HeifFile();
            int size=spec.Size(64,48);
            switch (layout)
            {
                case "mirrored primary": spec.Add(1,size,spec.Mirror(0)); break;
                case "crop after rotation": spec.Add(1,size,spec.Rotation(1),spec.Crop()); break;
                case "two rotations": spec.Add(1,size,spec.Rotation(1),spec.Rotation(2)); break;
                case "overlay derived from the primary":
                    spec.Add(1,size); spec.Add(2,size); spec.Add(7,size); spec.Type(7,"iovl");
                    spec.Reference("dimg",7,1,2);
                    break;
                case "tone map at another angle":
                    // libavif keeps rotation on the inputs only, so the tone map stays at 0°.
                    int quarter=spec.Rotation(1);
                    spec.Add(1,size,quarter); spec.Add(2,size,quarter); spec.Add(7,size); spec.Type(7,"tmap");
                    spec.Reference("dimg",7,1,2);
                    break;
                case "alternative to the primary":
                    spec.Add(1,size); spec.Add(7,size);
                    spec.Group("altr",100,7,1);
                    break;
                case "movie track": spec.Add(1,size); spec.Movie=true; break;
            }
            Assert.Throws<InvalidDataException>(()=>Turn(spec.Build(),1));
        }

        [Test]
        public void RefusesATruncatedBox()
        {
            Assert.Throws<InvalidDataException>(()=>HeifRotation.Write(new byte[]{0,0,0,20,109,101,116,97},1,Stream.Null));
        }

        // A 320 × 200 AV1 image with an alpha plane in a HEIF container.
        static Raster Decode(string path)
        {
            try { return Raster.Load(path); }
            catch (InvalidDataException) { Assert.Ignore("No HEIF decoder: install the AV1 extension or ImageMagick 7"); throw; }
        }

        [Test]
        public void TurnsARealFileWithAlphaExactly([Values(1,2,3)] int turns)
        {
            string source=Pictures.Fixture("alpha.heif"),target=PathOf("alpha-"+turns+".heif");
            var original=Decode(source);
            Files.Rotate(source,target,turns,1);
            Assert.That(Decode(target).Differences(original.Turned(turns)),Is.EqualTo(0));
        }

        [Test]
        public void FourChainedTurnsRestoreARealFile()
        {
            string current=Pictures.Fixture("alpha.heif");
            var original=Decode(current);
            for (int i=1;i<=4;i++)
            {
                string next=PathOf("alpha-chain"+i+".heif");
                Files.Rotate(current,next,1,1);
                current=next;
            }
            Assert.That(Decode(current).Differences(original),Is.EqualTo(0));
        }

        [Test]
        public void TurnsALocalCameraFile()
        {
            string fixture=Environment.GetEnvironmentVariable("QIK_TEST_HEIC");
            if (string.IsNullOrEmpty(fixture)) Assert.Ignore("Set QIK_TEST_HEIC to a local camera HEIC file");
            var original=Decode(fixture);
            string current=fixture;
            for (int n=1;n<=4;n++)
            {
                string next=PathOf("camera"+n+Files.Ext(fixture));
                Files.Rotate(current,next,1,1);
                var result=Decode(next);
                Assert.That(result.Size,Is.EqualTo(n%2==0 ? original.Size : new System.Drawing.Size(original.Height,original.Width)),
                            "size after turn "+n);
                if (n==4) Assert.That(result.Differences(original),Is.EqualTo(0));
                current=next;
            }
        }
    }
}
