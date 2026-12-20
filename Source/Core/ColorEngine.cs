namespace LotusAmbient;
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public int Difference(Rgb other) => Math.Max(Math.Abs(R-other.R), Math.Max(Math.Abs(G-other.G), Math.Abs(B-other.B)));
    public static Rgb Scale(double r, double g, double b) =>
        new(Q(r), Q(g), Q(b));
    private static byte Q(double n) => (byte)Math.Clamp((int)Math.Round(n), 0, 255);

    public byte[] TrionesFrame()=>[0x56,R,G,B,0x00,0xF0,0xAA];
    public byte[] HiLightingFrame()=>new byte[]{0x55,0x07,0x01,R,G,B};

    public byte[] LotusFrame(bool legacy = false) =>
        new byte[]{0x7E, legacy ? (byte)0x00 : (byte)0x07, 0x05, 0x03, R, G, B, legacy ? (byte)0x00 : (byte)0x10, 0xEF};
}

public enum ScreenZone { Whole, Left, Right }

public static class ColorEngine
{
    // Sample an already-resized BGRX frame. Exclude the outside row/column as
    // overlays or screen borders are often concentrated there.
    public static Rgb Choose(ReadOnlySpan<byte> frame, int width, int height, bool edges, int brightness, ScreenZone zone=ScreenZone.Whole)
    {
        if (width < 8 || height < 8 || frame.Length < checked(width*height*4))
            throw new ArgumentException("Invalid screen sample.");
        int xpad = Math.Max(1, width/25), ypad = Math.Max(1, height/30);
        // Ignore symmetrical, almost-black top/bottom letterboxing when both ends
        // have at least two dark rows. Leave dark scenes dark.
        int top = ypad, bottom = height-ypad;
        while (top < height/4 && DarkRow(frame,width,top)) top++;
        while (bottom > height*3/4 && DarkRow(frame,width,bottom-1)) bottom--;
        if (top-ypad < 2 || height-ypad-bottom < 2)
            (top,bottom)=(ypad,height-ypad);
        double r=0,g=0,b=0, w=0, lights=0;
        int active=0, total=0;
        int xedge = width/5, yedge = Math.Max(1,(bottom-top)/5);
        for(int y=top;y<bottom;y++)
        for(int x=xpad;x<width-xpad;x++)
        {
            if ((zone==ScreenZone.Left && x>=width/2) || (zone==ScreenZone.Right && x<width/2)) continue;
            if (edges && x>=xedge && x<width-xedge && y>=top+yedge && y<bottom-yedge) continue;
            int i=(y*width+x)*4;
            int pxR=frame[i+2], pxG=frame[i+1], pxB=frame[i];
            int hi=Math.Max(pxR,Math.Max(pxG,pxB)), lo=Math.Min(pxR,Math.Min(pxG,pxB));
            total++;
            lights += hi;
            if (hi<12) continue;
            active++;
            double weight=(.35 + (hi-lo)/128.0)*(.4 + hi/255.0);
            r+=weight*pxR; g+=weight*pxG; b+=weight*pxB; w+=weight;
        }
        if (w==0 || total==0 || active*100 < 3*total) return default;
        // Keep tiny highlights from lighting the whole room in near-black scenes.
        double scene = Math.Min(1, lights/total/36);
        double gain=scene*Math.Clamp(brightness,0,100)/100.0;
        return Rgb.Scale(r/w*gain,g/w*gain,b/w*gain);
    }

    private static bool DarkRow(ReadOnlySpan<byte> f,int width,int row)
    {
        int dark=0;
        for(int x=1;x<width-1;x++)
        {
            int i=(row*width+x)*4;
            if (f[i]<10 && f[i+1]<10 && f[i+2]<10) dark++;
        }
        return dark*100 >= (width-2)*97;
    }
}

public sealed class Fade
{
    private double red, green, blue;
    private bool started;
    public Rgb Apply(Rgb target, double seconds, int smoothingMs)
    {
        double k = !started || smoothingMs <= 0 ? 1 : 1 - Math.Exp(-Math.Max(0,seconds)*1000/smoothingMs);
        started=true;
        red += (target.R-red)*k; green += (target.G-green)*k; blue += (target.B-blue)*k;
        return Rgb.Scale(red,green,blue);
    }
}
