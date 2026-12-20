using Microsoft.Win32;

namespace LotusAmbient;

internal static class StartupSettings
{
    private const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Entry="LotusAmbient";
    private static string ProfilePath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Lotus Ambient","startup.json");

    public static bool Registered()
    {
        using var key=Registry.CurrentUser.OpenSubKey(RunKey);
        return Environment.ProcessPath is string path && key?.GetValue(Entry) is string value
            && string.Equals(value,StartupProfile.BuildRunCommand(path),StringComparison.OrdinalIgnoreCase);
    }
    public static StartupProfile? Read()
    {
        try
        {
            var p=ProfilePath;
            if(!File.Exists(p)||new FileInfo(p).Length>10000) return null;
            return StartupProfile.Read(File.ReadAllText(p));
        }
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
    }
    public static void Enable(StartupProfile profile)
    {
        if(!profile.IsValid) throw new ArgumentException("Choose a display and a valid Bluetooth strip.");
        var path=Environment.ProcessPath ?? throw new IOException("Can't find the app's current path.");
        var command=StartupProfile.BuildRunCommand(path);
        using var key=Registry.CurrentUser.CreateSubKey(RunKey,true)
            ?? throw new IOException("Windows did not expose the current-user sign-in settings.");
        var target=ProfilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var tmp=target+".tmp";
        File.WriteAllText(tmp,profile.Encode());
        File.Move(tmp,target,true);
        key.SetValue(Entry,command,RegistryValueKind.String);
    }
    public static void Disable()
    {
        using var key=Registry.CurrentUser.OpenSubKey(RunKey,true);
        key?.DeleteValue(Entry,false);
    }
}
