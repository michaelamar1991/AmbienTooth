using System.Text.Json;

namespace LotusAmbient;

public sealed record SavedStrip(ulong Address,int AddressType,string Name,bool HiLighting,DeviceKind? Kind=null)
{
    public DeviceKind Protocol=>Kind??(HiLighting?DeviceKind.HiLighting:DeviceKind.Lotus);
    public bool IsValid=>Protocol is DeviceKind.Lotus or DeviceKind.HiLighting or DeviceKind.Triones or DeviceKind.LedBlue && Address is >0 and <=0xFFFFFFFFFFFFUL && AddressType is >=0 and <=2 &&
                         !string.IsNullOrWhiteSpace(Name)&&Name.Length<=248;
}

public sealed record StartupProfile(string Display, SavedStrip First, SavedStrip? Second,
                                    bool Legacy, bool Edges, bool Split, int Brightness, int FadeMs,
                                    SavedStrip? Third=null,SavedStrip? Fourth=null,LightLayout? Layout=null)
{
    public static StartupProfile? Read(string text)
    {
        try
        {
            var profile=JsonSerializer.Deserialize<StartupProfile>(text);
            return profile is not null && profile.IsValid ? profile : null;
        }
        catch(JsonException) { return null; }
    }
    public LightLayout Mapping=>Layout??(Split?LightLayout.Sides:LightLayout.Same);
    public SavedStrip?[] GetSlots()=>[First,Second,Third,Fourth];
    private bool ValidLights()
    {
        var selected=GetSlots().OfType<SavedStrip>().ToArray();
        return selected.All(x=>x.IsValid)&&selected.Select(x=>x.Address).Distinct().Count()==selected.Length;
    }
    public bool IsValid=>!string.IsNullOrWhiteSpace(Display)&&Display.Length<=120&& First?.IsValid==true &&
        Enum.IsDefined(Mapping) && ValidLights() &&
        Brightness is >=0 and <=100 && FadeMs is >=100 and <=1500;
    public string Encode()=>JsonSerializer.Serialize(this);
    public static string BuildRunCommand(string exe)
    {
        if(string.IsNullOrWhiteSpace(exe)||exe.Contains('"')||exe.Contains('\r')||exe.Contains('\n')||exe.Contains('\0'))
            throw new ArgumentException("Invalid app path.");
        string command=$"\"{exe}\" --startup";
        if(command.Length>260)throw new ArgumentException("Move AmbienTooth into a shorter folder path, then try again.");
        return command;
    }
}
