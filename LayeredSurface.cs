using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HP2ShiftLight
{
    // UpdateLayeredWindow submits the pixels, dimensions and screen location together.
    internal sealed class LayeredSurface : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Header {
            public uint size;
            public int width,height;
            public ushort planes,depth;
            public uint compression,imageSize;
            public int xPixels,yPixels;
            public uint colors,important;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Blend { public byte operation,flags,opacity,alpha; }
        [DllImport("gdi32",SetLastError=true)] private static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32",SetLastError=true)] private static extern IntPtr CreateDIBSection(IntPtr dc,ref Header info,uint usage,out IntPtr pixels,IntPtr section,uint offset);
        [DllImport("gdi32")] private static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32",SetLastError=true)] private static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref Point destination,
            ref Size size,IntPtr source,ref Point origin,uint key,ref Blend blend,uint flags);

        private IntPtr dc,dib,previous;
        internal Bitmap Pixels {get;private set;}
        internal void Ensure(Size size) {
            if(Pixels!=null && Pixels.Width>=size.Width && Pixels.Height>=size.Height) return;
            Dispose();
            int w=(size.Width+31)&~31, h=(size.Height+31)&~31;
            var info=new Header {size=(uint)Marshal.SizeOf(typeof(Header)),width=w,height=-h,planes=1,depth=32};
            try {
                dc=CreateCompatibleDC(IntPtr.Zero);
                if(dc==IntPtr.Zero) throw new Win32Exception();
                IntPtr bits;
                dib=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0);
                if(dib==IntPtr.Zero) throw new Win32Exception();
                previous=SelectObject(dc,dib);
                if(previous==IntPtr.Zero || previous==new IntPtr(-1)) throw new Win32Exception();
                Pixels=new Bitmap(w,h,w*4,PixelFormat.Format32bppPArgb,bits);
            } catch { Dispose(); throw; }
        }
        internal bool Present(IntPtr window,Rectangle rect) {
            var blend=new Blend {opacity=255,alpha=1};
            Point destination=rect.Location, origin=Point.Empty;
            Size size=rect.Size;
            return UpdateLayeredWindow(window,IntPtr.Zero,ref destination,ref size,dc,ref origin,0,ref blend,2);
        }
        public void Dispose() {
            if(Pixels!=null){Pixels.Dispose();Pixels=null;}
            if(previous!=IntPtr.Zero && previous!=new IntPtr(-1)) SelectObject(dc,previous);
            previous=IntPtr.Zero;
            if(dib!=IntPtr.Zero){DeleteObject(dib);dib=IntPtr.Zero;}
            if(dc!=IntPtr.Zero){DeleteDC(dc);dc=IntPtr.Zero;}
        }
    }
}
