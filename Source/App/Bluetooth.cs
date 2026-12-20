using System.Collections.Concurrent;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace LotusAmbient;
internal sealed record Strip(ulong Address, BluetoothAddressType AddressType, string Name, short Signal,DeviceKind Kind=DeviceKind.Lotus,bool UartHint=false)
{
    public bool Unverified=>Kind==DeviceKind.Other;
    public override string ToString() => $"{Name}  ·  {Address & 0xFFFF:X4}"+
        (Unverified?(UartHint?"  ·  BLE serial, unverified":"  ·  unverified"):$"  ·  {Kind}");
}
internal sealed class BluetoothLink : IDisposable
{
    private static readonly Guid ServiceId=new("0000fff0-0000-1000-8000-00805f9b34fb");
    private static readonly Guid ColorId=new("0000fff3-0000-1000-8000-00805f9b34fb");
    private static readonly Guid UartId=new("6e400001-b5a3-f393-e0a9-e50e24dcca9e");
    private static readonly Guid UartWriteId=new("6e400002-b5a3-f393-e0a9-e50e24dcca9e");
    private readonly DeviceKind kind;
    private static Guid Short(string uuid)=>new($"0000{uuid}-0000-1000-8000-00805f9b34fb");
    private static (Guid Service,Guid Color) Endpoint(DeviceKind kind)=>kind switch
    {
        DeviceKind.Lotus=>(ServiceId,ColorId),
        DeviceKind.HiLighting=>(UartId,UartWriteId),
        DeviceKind.Triones=>(Short("ffd5"),Short("ffd9")),
        DeviceKind.LedBlue=>(Short("ffe5"),Short("ffe9")),
        _=>throw new UnsupportedLightException("Select a known controller profile first.")
    };
    private readonly BluetoothLEDevice device;
    private readonly GattDeviceService service;
    private readonly GattCharacteristic color;
    private BluetoothLink(BluetoothLEDevice d,GattDeviceService s,GattCharacteristic c,DeviceKind profile)
        => (device,service,color,kind)=(d,s,c,profile);

    public static async Task<IReadOnlyList<Strip>> Scan(CancellationToken token,bool expanded=false)
    {
        var found=new ConcurrentDictionary<ulong,(string Name,bool Lotus,bool Uart,BluetoothAddressType Type,short Signal)>();
        var watcher=new BluetoothLEAdvertisementWatcher{ScanningMode=BluetoothLEScanningMode.Active};
        var failure=new TaskCompletionSource<BluetoothError>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Received(BluetoothLEAdvertisementWatcher _,BluetoothLEAdvertisementReceivedEventArgs a)
        {
            if(a.BluetoothAddress==0) return;
            var next=(Name:a.Advertisement.LocalName.Trim(),
                Lotus:a.Advertisement.ServiceUuids.Contains(ServiceId),Uart:a.Advertisement.ServiceUuids.Contains(UartId),
                Type:a.BluetoothAddressType,Signal:a.RawSignalStrengthInDBm);
            found.AddOrUpdate(a.BluetoothAddress,next,(_,old)=>
            {
                var merged=Discovery.Merge((old.Name,old.Lotus,old.Uart),(next.Name,next.Lotus,next.Uart));
                return (merged.Name,merged.Lotus,merged.Uart,next.Type,Math.Max(old.Signal,next.Signal));
            });
        }
        void Stopped(BluetoothLEAdvertisementWatcher _,BluetoothLEAdvertisementWatcherStoppedEventArgs a)
        { if(a.Error!=BluetoothError.Success) failure.TrySetResult(a.Error); }
        watcher.Received+=Received;
        watcher.Stopped+=Stopped;
        try
        {
            watcher.Start();
            var wait=Task.Delay(TimeSpan.FromSeconds(expanded?12:8),token);
            if(await Task.WhenAny(wait,failure.Task)==failure.Task)
                throw new IOException($"Bluetooth scan failed ({await failure.Task}). Check that Bluetooth is on.");
            await wait;
            if(watcher.Status==BluetoothLEAdvertisementWatcherStatus.Aborted)
                throw new IOException("Bluetooth scan stopped. Check that your PC supports Bluetooth LE and Bluetooth is on.");
        }
        finally
        {
            watcher.Received-=Received;
            watcher.Stopped-=Stopped;
            if(watcher.Status==BluetoothLEAdvertisementWatcherStatus.Started) watcher.Stop();
        }
        return found.Select(entry=>
        {
            var d=entry.Value;
            var kind=Discovery.Identify(d.Name,d.Lotus);
            var name=d.Name.Length>0?d.Name:kind==DeviceKind.Lotus?"Unnamed Lotus controller":"Unnamed BLE device";
            return new Strip(entry.Key,d.Type,name,d.Signal,
                kind,d.Uart);
        }).Where(d=>!d.Unverified||expanded)
          .OrderBy(d=>d.Unverified).ThenByDescending(d=>d.UartHint).ThenByDescending(d=>d.Signal)
          .ThenBy(d=>d.Name).Take(80).ToArray();
    }

    public static async Task<BluetoothLink> Connect(Strip strip,CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(14));
        var ct=deadline.Token;
        var endpoint=Endpoint(strip.Kind);
        BluetoothLEDevice? d=null;
        GattDeviceService[] services=[];
        GattDeviceService? keep=null;
        try
        {
            d=await BluetoothLEDevice.FromBluetoothAddressAsync(strip.Address,strip.AddressType).AsTask(ct);
            if(d is null) throw new IOException("Windows couldn’t open this device. Close Lotus Lantern on the iPhone, then rescan.");
            var matching=await d.GetGattServicesForUuidAsync(endpoint.Service,BluetoothCacheMode.Uncached).AsTask(ct);
            services=matching.Services.ToArray();
            if(matching.Status!=GattCommunicationStatus.Success)
                throw new IOException($"Bluetooth service lookup: {matching.Status}. Close the iPhone app and retry.");
            foreach(var s in services)
            {
                var chars=await s.GetCharacteristicsForUuidAsync(endpoint.Color,BluetoothCacheMode.Uncached).AsTask(ct);
                if(chars.Status!=GattCommunicationStatus.Success)
                    throw new IOException($"Bluetooth color endpoint lookup: {chars.Status}.");
                var c=chars.Characteristics.FirstOrDefault(x=>
                    (x.CharacteristicProperties & (GattCharacteristicProperties.Write|GattCharacteristicProperties.WriteWithoutResponse))!=0);
                if(c is null) continue;
                keep=s;
                return new(d,s,c,strip.Kind);
            }
            throw new UnsupportedLightException($"No writable RGB endpoint for {strip.Kind}. Check the controller profile.");
        }
        catch(OperationCanceledException) when(!token.IsCancellationRequested)
        { throw new TimeoutException("Bluetooth connection timed out. Close Lotus Lantern on the iPhone and rescan."); }
        finally
        {
            foreach(var s in services) if(s!=keep) s.Dispose();
            if(keep is null) d?.Dispose();
        }
    }

    public async Task Send(Rgb rgb,bool legacy,CancellationToken token)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        using var data=new DataWriter();
        data.WriteBytes(kind switch
        {
            DeviceKind.HiLighting=>rgb.HiLightingFrame(),
            DeviceKind.Triones or DeviceKind.LedBlue=>rgb.TrionesFrame(),
            _=>rgb.LotusFrame(legacy)
        });
        var p=color.CharacteristicProperties;
        var option=kind==DeviceKind.HiLighting&&p.HasFlag(GattCharacteristicProperties.WriteWithoutResponse)
                   ? GattWriteOption.WriteWithoutResponse
                   : (p.HasFlag(GattCharacteristicProperties.Write)
                      ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse);
        try
        {
            var result=await color.WriteValueWithResultAsync(data.DetachBuffer(),option).AsTask(deadline.Token);
            if(result.Status!=GattCommunicationStatus.Success)
                throw new IOException($"Bluetooth write failed ({result.Status}). Rescan and try again.");
        }
        catch(OperationCanceledException) when(!token.IsCancellationRequested)
        { throw new TimeoutException("The strip stopped responding. Move it closer or close the iPhone app and retry."); }
    }

    public void Dispose(){try{service.Dispose();}finally{device.Dispose();}}
}
