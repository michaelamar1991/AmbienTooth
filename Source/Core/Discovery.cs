namespace LotusAmbient;

public enum DeviceKind { Other, Lotus, HiLighting, Triones, LedBlue }

public static class Discovery
{
    public static DeviceKind Identify(string name,bool lotusService)
    {
        name=name.Trim();
        if(name.StartsWith("L7161",StringComparison.OrdinalIgnoreCase)
            ||name.StartsWith("HiLighting",StringComparison.OrdinalIgnoreCase)
            ||name.StartsWith("Hi Lighting",StringComparison.OrdinalIgnoreCase))
            return DeviceKind.HiLighting;

        if(name.StartsWith("Triones",StringComparison.OrdinalIgnoreCase))
            return DeviceKind.Triones;
        if(name.StartsWith("LEDBlue-",StringComparison.OrdinalIgnoreCase)
            ||name.StartsWith("LEDBLE-",StringComparison.OrdinalIgnoreCase))
            return DeviceKind.LedBlue;

        if(lotusService||name.StartsWith("ELK",StringComparison.OrdinalIgnoreCase)
            ||name.StartsWith("XSL-",StringComparison.OrdinalIgnoreCase)
            ||name.StartsWith("LED LIGHT STRIP",StringComparison.OrdinalIgnoreCase)
            ||name.Contains("Lotus",StringComparison.OrdinalIgnoreCase))
            return DeviceKind.Lotus;
        return DeviceKind.Other;
    }
    // Windows commonly splits the advertised service and name across packets.
    public static (string Name,bool Lotus,bool Uart) Merge(
        (string Name,bool Lotus,bool Uart) old,(string Name,bool Lotus,bool Uart) next)
        => (string.IsNullOrWhiteSpace(next.Name)?old.Name:next.Name,old.Lotus||next.Lotus,old.Uart||next.Uart);
}
