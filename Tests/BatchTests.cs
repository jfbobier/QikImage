using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Photos.Tests
{
    [TestFixture, Category("Batch")]
    public sealed class BatchTests : FileTest
    {
        string png;

        [OneTimeSetUp]
        public void Prepare()
        {
            using (var photo=Pictures.Marked()) png=Pictures.Save(photo,PathOf("été 10.png"));
        }

        List<string> Copies(string folder,int count)
        {
            for (int i=1;i<=count;i++) File.Copy(png,Path.Combine(folder,"photo"+i+".png"));
            return Files.Folder(folder);
        }

        [TestCase("2026-###",34,".jpg","2026-034.jpg")]
        [TestCase("$N-####",5,".jpg","Beach-0005.jpg")]
        [TestCase("{name}-{n}",7,".png","Beach-0007.png")]
        [TestCase("$N",1,null,"Beach.tif")]
        public void NamesFollowThePattern(string pattern,long counter,string extension,string expected) =>
            Assert.That(BatchPlan.Filename(@"C:\Pictures\Beach.tif",counter,pattern,extension),Is.EqualTo(expected));

        [Test]
        public void OriginalNameIsLiteralAndCountersGrowPastTheirWidth() =>
            Assert.That(BatchPlan.Filename("cat#1.jpg",1034,"$N-###",".png"),Is.EqualTo("cat#1-1034.png"));

        [TestCase("con")]
        [TestCase("LPT1")]
        [TestCase("nul.txt")]
        [TestCase("a/b")]
        [TestCase(@"a\b")]
        [TestCase("a:b")]
        [TestCase("trailing.")]
        [TestCase("trailing ")]
        [TestCase("   ")]
        [TestCase("#################################")]
        public void RejectsUnsafeNames(string pattern) =>
            Assert.Throws<ArgumentException>(()=>BatchPlan.Filename("x.jpg",1,pattern,".jpg"));

        [Test]
        public void RejectsACounterOutsideTheLimit()
        {
            Assert.Throws<ArgumentException>(()=>BatchPlan.Filename("x.jpg",-1,"###",".jpg"));
            Assert.Throws<ArgumentException>(()=>BatchPlan.Filename("x.jpg",BatchPlan.Limit+1,"###",".jpg"));
        }

        [Test]
        public void DryRunNumbersFromTheStartValueAndWritesNothing()
        {
            string folder=NewFolder("numbering");
            var plan=new BatchPlan(Copies(folder,3),folder,"2026-###",".jpg",34,1,false,default);
            Assert.That(plan.Next,Is.EqualTo(37));
            Assert.That(plan.Targets.Select(Path.GetFileName),Is.EqualTo(new[]{"2026-034.jpg","2026-035.jpg","2026-036.jpg"}));
            Assert.That(Files.Folder(folder).Count,Is.EqualTo(3));
        }

        [Test]
        public void RefusesDuplicateAndOccupiedTargets()
        {
            string folder=NewFolder("conflicts");
            var sources=Copies(folder,2);
            Assert.Throws<IOException>(()=>new BatchPlan(sources,folder,"same",".jpg",1,1,false,default),"duplicate");
            File.WriteAllText(Path.Combine(folder,"taken-001.jpg"),"keep");
            Assert.Throws<IOException>(()=>new BatchPlan(sources,folder,"taken-###",".jpg",1,1,false,default),"occupied");
            // In place, photo1 -> photo2 would need photo2 to move first.
            Assert.Throws<IOException>(()=>new BatchPlan(sources,folder,"photo#",null,2,1,true,default),"swap");
        }

        [Test]
        public void RenameRollsBackAfterALateCollision()
        {
            string folder=NewFolder("rollback");
            var originals=Copies(folder,3);
            var plan=new BatchPlan(originals,folder,"$N-###",null,34,3,true,default);
            File.Copy(png,plan.Targets[1]);
            Assert.Throws<IOException>(()=>plan.Rename(default,null));
            Assert.That(originals.All(File.Exists),Is.True,"originals restored");
            Assert.That(File.Exists(plan.Targets[0]),Is.False,"first move undone");
        }

        [Test]
        public void RenameAppliesTheIncrement()
        {
            string folder=NewFolder("rename");
            var plan=new BatchPlan(Copies(folder,3),folder,"$N-###",null,34,3,true,default);
            plan.Rename(default,null);
            Assert.That(Files.Folder(folder).Select(Path.GetFileName),Is.EqualTo(new[]{"photo1-034.png","photo2-037.png","photo3-040.png"}));
            Assert.That(plan.Next,Is.EqualTo(43));
        }

        [Test]
        public void ExportConvertsAndLimitsTheLongSide()
        {
            string folder=NewFolder("export"),target=Path.Combine(folder,BatchPlan.Filename(png,42,"album-{n}",".jpg"));
            BatchBox.Export(png,target,".jpg",48,90);
            Assert.That(Path.GetFileName(target),Is.EqualTo("album-0042.jpg"));
            using (var result=Photo.Load(target)) Assert.That(result.Size,Is.EqualTo(new Size(48,32)));
        }

        [Test]
        public void ExportNeverOverwrites()
        {
            string folder=NewFolder("clobber"),target=Path.Combine(folder,"taken.png");
            File.WriteAllText(target,"keep");
            Assert.Throws<IOException>(()=>BatchBox.Export(png,target,null,0,90));
            Assert.That(File.ReadAllText(target),Is.EqualTo("keep"));
            Assert.That(Directory.EnumerateFiles(folder,"*.tmp"),Is.Empty);
        }
    }

    [TestFixture, Category("Printing")]
    public sealed class PrintLayoutTests
    {
        static readonly RectangleF Page=new RectangleF(0,0,100,100);

        [TestCase(0,96f,100f,0f,25f,100f,50f)]    // fit inside the margins
        [TestCase(1,96f,100f,-50f,0f,200f,100f)]  // fill and crop
        [TestCase(2,200f,100f,-50f,0f,200f,100f)] // 400 pixels at 200 dpi is two inches
        [TestCase(3,100f,50f,-50f,0f,200f,100f)]  // half of the size at 100 dpi
        public void PlacesTheImageOnThePage(int mode,float dpi,float percent,float x,float y,float w,float h) =>
            Assert.That(PrintPhoto.Layout(new Size(400,200),Page,mode,dpi,percent),Is.EqualTo(new RectangleF(x,y,w,h)));
    }
}
