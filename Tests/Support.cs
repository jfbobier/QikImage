using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NUnit.Framework;

namespace Photos.Tests
{
    [SetUpFixture]
    public sealed class Session
    {
        [OneTimeSetUp]
        public void Start()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Locale.Set("en",false);
        }
    }

    // Each fixture works in its own folder. The accent checks non-ASCII paths.
    public abstract class FileTest
    {
        protected string Folder { get; private set; }

        [OneTimeSetUp]
        public void CreateFolder()
        {
            Folder=Path.Combine(Path.GetTempPath(),"qik-tests-été-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Folder);
        }

        [OneTimeTearDown]
        public void DeleteFolder()
        {
            try { Directory.Delete(Folder,true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        protected string PathOf(string name) => Path.Combine(Folder,name);

        protected string NewFolder(string name)
        {
            string path=PathOf(name+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            Directory.CreateDirectory(path);
            return path;
        }
    }

    internal static class Pictures
    {
        public static string Fixture(string name) =>
            Path.Combine(TestContext.CurrentContext.TestDirectory,"Fixtures",name);

        // Steel blue with a red 32 × 32 square in the top-left corner.
        public static Photo Marked(int width=96,int height=64)
        {
            var photo=new Photo(new Bitmap(width,height,Photo.Format));
            using (var g=Graphics.FromImage(photo.Image))
            {
                g.Clear(Color.SteelBlue);
                g.FillRectangle(Brushes.Red,0,0,32,32);
            }
            return photo;
        }

        public static string Save(Photo photo,string path)
        {
            Files.Commit(path,false,s=>photo.Write(s,Files.Ext(path)));
            return path;
        }

        // Red, lime, blue and yellow quadrants tell every flip and turn apart.
        public static Bitmap Quadrants(int width,int height)
        {
            var bitmap=new Bitmap(width,height,PixelFormat.Format32bppArgb);
            int w=width/2,h=height/2;
            using (var g=Graphics.FromImage(bitmap))
            {
                g.FillRectangle(Brushes.Red,0,0,w,h);
                g.FillRectangle(Brushes.Lime,w,0,width-w,h);
                g.FillRectangle(Brushes.Blue,0,h,w,height-h);
                g.FillRectangle(Brushes.Yellow,w,h,width-w,height-h);
            }
            return bitmap;
        }

        public static byte[] Jpeg(Bitmap image,long quality=95)
        {
            var encoder=ImageCodecInfo.GetImageEncoders().First(e=>e.FormatID==ImageFormat.Jpeg.Guid);
            using (var options=new EncoderParameters(1))
            using (var output=new MemoryStream())
            {
                options.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,quality);
                image.Save(output,encoder,options);
                return output.ToArray();
            }
        }

        // Insert a big-endian EXIF APP1 segment that holds only the Orientation tag.
        public static byte[] WithOrientation(byte[] jpeg,int tag)
        {
            byte[] app1={0xFF,0xE1,0,34,(byte)'E',(byte)'x',(byte)'i',(byte)'f',0,0,
                         (byte)'M',(byte)'M',0,0x2A,0,0,0,8,
                         0,1,0x01,0x12,0,3,0,0,0,1,0,(byte)tag,0,0,
                         0,0,0,0};
            int at=2;
            if (jpeg[2]==0xFF && jpeg[3]==0xE0) at=4+(jpeg[4]<<8|jpeg[5]);
            return jpeg.Take(at).Concat(app1).Concat(jpeg.Skip(at)).ToArray();
        }

        // A flat RGB Photoshop file whose RLE data is small however large it claims to be.
        public static byte[] BlankPsd(int width,int height)
        {
            var row=new MemoryStream();
            for (int left=width;left>0;left-=128)
            {
                int run=Math.Min(128,left);
                row.WriteByte(run==1 ? (byte)0 : (byte)(257-run));
                row.WriteByte(0);
            }
            byte[] packed=row.ToArray();
            using (var file=new MemoryStream())
            using (var w=new BinaryWriter(file))
            {
                void U16(int v) { w.Write((byte)(v>>8)); w.Write((byte)v); }
                void U32(int v) { U16(v>>16); U16(v); }
                w.Write(new[]{(byte)'8',(byte)'B',(byte)'P',(byte)'S'});
                U16(1); w.Write(new byte[6]); U16(3); U32(height); U32(width); U16(8); U16(3);
                U32(0); U32(0); U32(0);
                U16(1);
                for (int i=0;i<3*height;i++) U16(packed.Length);
                for (int i=0;i<3*height;i++) w.Write(packed);
                w.Flush();
                return file.ToArray();
            }
        }

        // Bit depth and color type from a PNG header.
        public static (int Depth,int ColorType) PngHeader(string path)
        {
            var b=File.ReadAllBytes(path);
            return (b[24],b[25]);
        }
    }

    // Decoded 32-bit ARGB pixels with the geometry used by the assertions.
    internal sealed class Raster
    {
        public readonly int Width,Height;
        public readonly int[] Pixels;
        public Raster(int width,int height) { Width=width; Height=height; Pixels=new int[width*height]; }
        public Size Size => new Size(Width,Height);
        public int this[int x,int y]
        {
            get => Pixels[y*Width+x];
            set => Pixels[y*Width+x]=value;
        }

        public static Raster Of(Bitmap bitmap)
        {
            var r=new Raster(bitmap.Width,bitmap.Height);
            var bits=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try
            {
                for (int y=0;y<r.Height;y++)
                    Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),r.Pixels,y*r.Width,r.Width);
            }
            finally { bitmap.UnlockBits(bits); }
            return r;
        }

        public static Raster Of(Photo photo) => Of(photo.Image);

        public static Raster Load(string path)
        {
            using (var photo=Photo.Load(path)) return Of(photo);
        }

        // The image a viewer should show for each EXIF orientation value.
        public Raster Oriented(int tag)
        {
            bool swap=tag>=5;
            var d=new Raster(swap ? Height : Width,swap ? Width : Height);
            int w=Width,h=Height;
            for (int y=0;y<d.Height;y++)
                for (int x=0;x<d.Width;x++)
                {
                    int sx,sy;
                    switch (tag)
                    {
                        case 1: sx=x; sy=y; break;
                        case 2: sx=w-1-x; sy=y; break;
                        case 3: sx=w-1-x; sy=h-1-y; break;
                        case 4: sx=x; sy=h-1-y; break;
                        case 5: sx=y; sy=x; break;
                        case 6: sx=y; sy=h-1-x; break;
                        case 7: sx=w-1-y; sy=h-1-x; break;
                        case 8: sx=w-1-y; sy=x; break;
                        default: throw new ArgumentOutOfRangeException(nameof(tag));
                    }
                    d[x,y]=this[sx,sy];
                }
            return d;
        }

        public Raster Turned(int clockwise)
        {
            var r=this;
            for (int i=0;i<clockwise;i++) r=r.Oriented(6);
            return r;
        }

        // -1 when the sizes differ, otherwise the number of unequal pixels.
        public int Differences(Raster other)
        {
            if (other.Width!=Width || other.Height!=Height) return -1;
            int n=0;
            for (int i=0;i<Pixels.Length;i++) if (Pixels[i]!=other.Pixels[i]) n++;
            return n;
        }

        // Colors at the centers of the top-left, top-right, bottom-left and bottom-right quadrants.
        public string Layout() => new string(new[]{Name(this[Width/4,Height/4]),Name(this[3*Width/4,Height/4]),
                                                    Name(this[Width/4,3*Height/4]),Name(this[3*Width/4,3*Height/4])});

        static char Name(int argb)
        {
            var c=Color.FromArgb(argb);
            var named=new[]{('R',Color.Red),('G',Color.Lime),('B',Color.Blue),('Y',Color.Yellow)};
            return named.OrderBy(n=>Square(c.R-n.Item2.R)+Square(c.G-n.Item2.G)+Square(c.B-n.Item2.B)).First().Item1;
        }

        static int Square(int v) => v*v;
    }
}
