using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using static Photos.Locale;

namespace Photos
{
    internal static class Core
    {
        const string Dll = "ImageCore.dll";
        [DllImport(Dll, ExactSpelling = true, CharSet = CharSet.Unicode)]
        internal static extern IntPtr OpenPixels(string path, [MarshalAs(UnmanagedType.LPStr)] string format,
            out int width, out int height, out int tag, out IntPtr pixels);
        [DllImport(Dll)] internal static extern void ClosePixels(IntPtr pic);
        [DllImport(Dll)] internal static extern int PaintFit(IntPtr pic, IntPtr dc, int x,int y,int width,int height);
        [DllImport(Dll)] internal static extern int Lanczos(IntPtr src, int sw, int sh, int stride,
            IntPtr dst, int dw, int dh, int pitch);
        [DllImport(Dll)] internal static extern int RotateJpeg(byte[] data, UIntPtr len, int turns, int tag,
            out IntPtr blob, out UIntPtr size);
        [DllImport(Dll)] internal static extern void FreeJpeg(IntPtr blob);
        [DllImport(Dll)] internal static extern IntPtr RotatePng(byte[] data, UIntPtr length, int turns, out UIntPtr size);
        [DllImport(Dll)] internal static extern void FreePng(IntPtr blob);
        [DllImport(Dll)] internal static extern int HasExtra();
        [DllImport(Dll)] internal static extern IntPtr EncodeExtra(IntPtr data, int w, int h, string format,
            int quality, out UIntPtr size);
        [DllImport(Dll)] internal static extern void FreeExtra(IntPtr blob);
        [DllImport(Dll, CharSet = CharSet.Unicode, ExactSpelling = true)]
        internal static extern int Recycle(IntPtr owner, string path);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling=true)]
        static extern int StrCmpLogicalW(string a, string b);
        internal static int CompareNames(string a, string b)
        {
            int order = StrCmpLogicalW(a, b);
            return order == 0 ? StringComparer.Ordinal.Compare(a,b) : order;
        }
    }

    internal sealed class Photo : IDisposable
    {
        public const PixelFormat Format = PixelFormat.Format32bppArgb;
        // A bitmap wrapper is only needed for editing, printing and GDI+ fallback.
        Bitmap bitmap;
        readonly IntPtr pixels;
        public Size Size { get; }
        public int Width => Size.Width;
        public int Height => Size.Height;
        public Bitmap Image
        {
            get
            {
                if (bitmap==null)
                {
                    if (handle==IntPtr.Zero) throw new ObjectDisposedException(nameof(Photo));
                    bitmap=new Bitmap(Width,Height,Width*4,Format,pixels);
                }
                return bitmap;
            }
        }
        public int Orientation { get; }
        IntPtr handle;
        public Photo(Bitmap image)
        {
            bitmap=image; Size=image.Size; Orientation=1;
        }
        Photo(IntPtr owner, IntPtr data, int w, int h, int tag)
        {
            handle=owner; pixels=data; Size=new Size(w,h); Orientation=tag;
        }
        public void Dispose()
        {
            bitmap?.Dispose(); bitmap=null;
            if (handle != IntPtr.Zero) Core.ClosePixels(handle);
            handle = IntPtr.Zero;
        }
        public static Photo Load(string path)
        {
            if (!Files.IsPhoto(path)) throw new InvalidDataException(T("Invalid"));
            var h = Core.OpenPixels(path, Files.Extra(path), out int w, out int height, out int tag, out IntPtr data);
            if (h == IntPtr.Zero) throw new InvalidDataException(T("Invalid") + "\n" + Path.GetFileName(path));
            try { return new Photo(h,data,w,height,tag); }
            catch { Core.ClosePixels(h); throw; }
        }
        internal bool Native => handle!=IntPtr.Zero;
        internal int PaintGpu(GpuDisplay gpu,Graphics graphics,Rectangle dest,Size canvas)
        {
            if (!Native) return 0;
            var dc=graphics.GetHdc();
            try { return gpu.Paint(handle,dc,dest,canvas); }
            finally { graphics.ReleaseHdc(dc); }
        }
        internal bool PaintFit(Graphics graphics,Rectangle dest)
        {
            if (handle==IntPtr.Zero) return false;
            var dc=graphics.GetHdc();
            try { return Core.PaintFit(handle,dc,dest.X,dest.Y,dest.Width,dest.Height)!=0; }
            finally { graphics.ReleaseHdc(dc); }
        }
        public Photo Crop(Rectangle r)
        {
            if (!new Rectangle(Point.Empty,Image.Size).Contains(r) || r.Width<1 || r.Height<1)
                throw new ArgumentException(T("Dimensions"));
            return new Photo(Image.Clone(r,Format));
        }
        public Photo Resize(int w, int h)
        {
            if (w<1 || h<1 || w>65535 || h>65535 || (long)w*h>100000000)
                throw new ArgumentException(T("Dimensions"));
            var dst = new Bitmap(w,h,Format);
            try
            {
                var s = Image.LockBits(new Rectangle(Point.Empty,Image.Size),ImageLockMode.ReadOnly,Format);
                try
                {
                    var d = dst.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,Format);
                    try
                    {
                        if (Core.Lanczos(s.Scan0,s.Width,s.Height,s.Stride,d.Scan0,w,h,d.Stride)==0)
                            throw new InvalidOperationException(T("Dimensions"));
                    }
                    finally { dst.UnlockBits(d); }
                }
                finally { Image.UnlockBits(s); }
                return new Photo(dst);
            }
            catch { dst.Dispose(); throw; }
        }

        public void Write(Stream output, string ext, int quality = 92)
        {
            switch (ext)
            {
                case ".jpg": case ".jpeg": case ".jpe": case ".jfif":
                    using (var rgb = new Bitmap(Image.Width,Image.Height,PixelFormat.Format24bppRgb))
                    using (var opts = new EncoderParameters(1))
                    {
                        using (var g = Graphics.FromImage(rgb)) { g.Clear(Color.White); g.DrawImageUnscaled(Image,0,0); }
                        opts.Param[0] = new EncoderParameter(Encoder.Quality,(long)quality);
                        rgb.Save(output,ImageCodecInfo.GetImageEncoders().First(x=>x.FormatID==ImageFormat.Jpeg.Guid),opts);
                    }
                    break;
                case ".png": Image.Save(output,ImageFormat.Png); break;
                case ".bmp": Image.Save(output,ImageFormat.Bmp); break;
                case ".gif": Image.Save(output,ImageFormat.Gif); break;
                case ".tif": case ".tiff": Image.Save(output,ImageFormat.Tiff); break;
                case ".webp": case ".jxl": case ".avif":
                    var bits = Image.LockBits(new Rectangle(Point.Empty,Image.Size),ImageLockMode.ReadOnly,Format);
                    try
                    {
                        if (bits.Stride!=bits.Width*4) throw new InvalidDataException(T("Invalid"));
                        var p = Core.EncodeExtra(bits.Scan0,bits.Width,bits.Height,Files.Extra(ext),quality,out var n);
                        if (p==IntPtr.Zero) throw new InvalidOperationException(T("Encoder"));
                        try { Files.CopyBlob(p,n,output); }
                        finally { Core.FreeExtra(p); }
                    }
                    finally { Image.UnlockBits(bits); }
                    break;
                default: throw new InvalidDataException(T("Encoder"));
            }
        }
    }

    internal static class Files
    {
        public static readonly string[] Extensions = ("jpg jpeg jpe jfif png bmp dib gif tif tiff ico jxr wdp hdp " +
            "heic heif avif webp jxl dng cr2 cr3 nef nrw arw orf rw2 raf pef srw dds psd jp2 exr qoi")
            .Split(' ').Select(x=>"."+x).ToArray();
        public static string[] Encoders => (Core.HasExtra()!=0 ? "jpg png bmp gif tif webp jxl avif" : "jpg png bmp gif tif").Split(' ');
        public static string Filter => T("Images")+"|"+string.Join(";",Extensions.Select(x=>"*"+x));
        public static string Ext(string path) => Path.GetExtension(path).ToLowerInvariant();
        // The Save As format list entry for an existing file name.
        public static string EncoderName(string path)
        {
            if (Jpeg(path)) return "jpg";
            string ext=Ext(path).TrimStart('.');
            return ext=="tiff" ? "tif" : ext;
        }
        public static bool IsPhoto(string path) => Extensions.Contains(Ext(path));
        public static bool Jpeg(string path) => new[]{".jpg",".jpeg",".jpe",".jfif"}.Contains(Ext(path));
        public static string Extra(string path)
        {
            switch (Ext(path))
            {
                case ".heic": case ".heif": return "HEIC";
                case ".avif": case ".webp": case ".jxl": case ".psd": case ".jp2": case ".exr": case ".qoi":
                    return Ext(path).Substring(1).ToUpperInvariant();
                default: return "";
            }
        }
        public static List<string> Folder(string folder)
        {
            var paths = Directory.EnumerateFiles(folder).Where(IsPhoto).ToList();
            paths.Sort(Core.CompareNames);
            return paths;
        }
        public static void CopyBlob(IntPtr blob, UIntPtr size, Stream output)
        {
            int left = checked((int)size.ToUInt64());
            if (left==0) throw new InvalidDataException(T("Invalid"));
            var buf = new byte[Math.Min(65536,left)];
            while (left>0)
            {
                int n = Math.Min(left,buf.Length);
                Marshal.Copy(blob,buf,0,n);
                output.Write(buf,0,n);
                left-=n;
                blob=IntPtr.Add(blob,n);
            }
        }
        // Commit only a complete file. Batch output always uses the no-overwrite path.
        public static void Commit(string target, bool replace, Action<Stream> write)
        {
            string temp = Path.Combine(Path.GetDirectoryName(target),".qik-"+Guid.NewGuid().ToString("N")+".tmp");
            using (var output = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                try { write(output); output.Flush(true); }
                catch { output.Dispose(); File.Delete(temp); throw; }
            }
            try
            {
                if (replace && File.Exists(target)) File.Replace(temp,target,null);
                else File.Move(temp,target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        internal static string RotationFormat(string file)
        {
            if (Jpeg(file)) return "jpg";
            switch (Ext(file))
            {
                case ".png": return "png";
                case ".heic": return "heic";
                case ".heif": return "heif";
                default: return null;
            }
        }
        public static void Rotate(string source, string target, int turns, int orientation)
        {
            string format=RotationFormat(source);
            if (format==null || turns<1 || turns>3 || RotationFormat(target)!=format || File.Exists(target) ||
                StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(source),Path.GetFullPath(target)))
                throw new IOException(T("Separate"));
            var data = File.ReadAllBytes(source);
            if (format=="heic" || format=="heif")
            {
                Commit(target,false,s=>HeifRotation.Write(data,turns,s));
                return;
            }
            if (format=="png")
            {
                var result=Core.RotatePng(data,(UIntPtr)data.Length,turns,out var length);
                if (result==IntPtr.Zero) throw new InvalidDataException(T("PngFail"));
                try { Commit(target,false,s=>CopyBlob(result,length,s)); }
                finally { Core.FreePng(result); }
                return;
            }
            if (Core.RotateJpeg(data,(UIntPtr)data.Length,turns,orientation,out var ptr,out var size)==0)
                throw new InvalidDataException(T("Imperfect"));
            try { Commit(target,false,s=>CopyBlob(ptr,size,s)); }
            finally { Core.FreeJpeg(ptr); }
        }
    }
}
