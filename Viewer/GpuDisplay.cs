using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Photos
{
    // A SafeHandle also covers a window closed while the worker is creating
    // the device. No background task reads a Photo or touches a window.
    internal sealed class GpuDisplay : SafeHandleZeroOrMinusOneIsInvalid
    {
        const string Dll="ImageCore.dll";
        private GpuDisplay() : base(true) { }
        [DllImport(Dll)] static extern GpuDisplay CreateDisplay();
        [DllImport(Dll)] static extern void CloseDisplay(IntPtr display);
        [DllImport(Dll)] static extern void DropTexture(GpuDisplay display);
        [DllImport(Dll)] static extern int PaintAccelerated(GpuDisplay display,IntPtr picture,
            IntPtr dc,int x,int y,int w,int h,int canvasWidth,int canvasHeight);
        internal static GpuDisplay Create()
        {
            try
            {
                var display=CreateDisplay();
                if (!display.IsInvalid) return display;
                display.Dispose();
            }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }
            return null;
        }
        protected override bool ReleaseHandle() { CloseDisplay(handle); return true; }
        internal void DropSource() => DropTexture(this);
        internal int Paint(IntPtr picture,IntPtr dc,System.Drawing.Rectangle area,System.Drawing.Size size) =>
            PaintAccelerated(this,picture,dc,area.X,area.Y,area.Width,area.Height,size.Width,size.Height);
    }
}
