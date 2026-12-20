using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LotusAmbient;
internal sealed class ScreenGrab : IDisposable
{
    private const int W=96,H=54;
    private readonly Bitmap tiny=new(W,H,PixelFormat.Format32bppRgb);
    private readonly byte[] pixels=new byte[W*H*4];

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc,int mode);
    [DllImport("gdi32.dll")] private static extern int SetBrushOrgEx(IntPtr dc,int x,int y,IntPtr previous);
    [DllImport("gdi32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool StretchBlt(IntPtr dst,int dx,int dy,int dw,int dh,IntPtr src,int sx,int sy,int sw,int sh,uint rop);

    private const uint SpiGetScreenSaverRunning=0x0072;
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);

    public static bool ScreenSaverRunning() =>
        SystemParametersInfo(SpiGetScreenSaverRunning,0,out int running,0)&&running!=0;

    public (Rgb First,Rgb Second) Read(Rectangle bounds,bool edges,int light,bool split)
    {
        using var target=Graphics.FromImage(tiny);
        var source=GetDC(IntPtr.Zero);
        if(source==IntPtr.Zero) throw new IOException("Windows couldn’t capture this desktop.");
        try
        {
            var output=target.GetHdc();
            try
            {
                SetStretchBltMode(output,4); // HALFTONE scaling
                SetBrushOrgEx(output,0,0,IntPtr.Zero);
                if(!StretchBlt(output,0,0,W,H,source,bounds.X,bounds.Y,bounds.Width,bounds.Height,0x00CC0020))
                    throw new IOException("Couldn’t sample the display. Try windowed or borderless mode.");
            }
            finally {target.ReleaseHdc(output);}
        }
        finally {ReleaseDC(IntPtr.Zero,source);}
        var bitmapData=tiny.LockBits(new(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try
        {
            for(int y=0;y<H;y++) Marshal.Copy(IntPtr.Add(bitmapData.Scan0,y*bitmapData.Stride),pixels,y*W*4,W*4);
        }
        finally {tiny.UnlockBits(bitmapData);}
        if(!split)
        {
            var all=ColorEngine.Choose(pixels,W,H,edges,light);
            return (all,all);
        }
        return (ColorEngine.Choose(pixels,W,H,edges,light,ScreenZone.Left),
                ColorEngine.Choose(pixels,W,H,edges,light,ScreenZone.Right));
    }
    public void Dispose()=>tiny.Dispose();
}
