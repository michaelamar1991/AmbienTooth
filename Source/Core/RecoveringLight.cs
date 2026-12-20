using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LotusAmbient;

public sealed class UnsupportedLightException(string message):Exception(message);
public enum LightPhase { Waiting, Connecting, Active, Retrying, Unsupported }
public readonly record struct LightState(LightPhase Phase,string Detail="");

public sealed class RecoveringLight<T> where T:class,IDisposable
{
    private Rgb? desired;
    private bool refresh;
    // The capture and output loops share the caller's synchronization context.
    public void Frame(Rgb? value)
    {
        if(desired is null&&value is not null)refresh=true;
        desired=value;
    }

    public static TimeSpan RetryAfter(int failures)=>
        TimeSpan.FromSeconds(failures>=5?15:1<<Math.Max(0,failures-1));

    public async Task Run(Func<CancellationToken,Task<T>> connect,
        Func<T,Rgb,CancellationToken,Task> send,Action<LightState> report,CancellationToken ct,
        Func<TimeSpan,CancellationToken,Task>? delay=null)
    {
        delay??=Task.Delay;
        T? link=null;
        int failures=0;
        bool previouslyConnected=false;
        Rgb? sent=null;
        var clock=Stopwatch.StartNew();
        var lastWrite=TimeSpan.Zero;
        var tick=TimeSpan.FromMilliseconds(125);
        LightState? state=null;
        void Update(LightState next){if(next!=state){state=next;report(next);}}
        void Release()
        {
            var stale=link;
            link=null;
            if(stale is not null)
                try{stale.Dispose();}catch(Exception ex) when(Transient(ex)){}
        }
        try
        {
            while(true)
            {
                ct.ThrowIfCancellationRequested();
                if(desired is not Rgb)
                {
                    Update(new(LightPhase.Waiting));
                    await delay(tick,ct);
                    continue;
                }
                try
                {
                    if(link is null)
                    {
                        Update(new(LightPhase.Connecting));
                        link=await connect(ct);
                        previouslyConnected=true;
                        sent=null;
                    }
                    ct.ThrowIfCancellationRequested();
                    // A new capture or a pause may have arrived during Connect.
                    if(desired is not Rgb current)continue;
                    if(refresh||sent is null||current.Difference(sent.Value)>=4||
                       (current==default&&sent.Value!=default)||clock.Elapsed-lastWrite>=TimeSpan.FromSeconds(5))
                    {
                        refresh=false;
                        await send(link,current,ct);
                        sent=current;
                        lastWrite=clock.Elapsed;
                        failures=0;
                    }
                    Update(new(LightPhase.Active));
                }
                catch(UnsupportedLightException ex) when(!previouslyConnected)
                {
                    Update(new(LightPhase.Unsupported,ex.Message));
                    return;
                }
                catch(Exception ex) when(Transient(ex)||ex is UnsupportedLightException)
                {
                    ct.ThrowIfCancellationRequested();
                    Release();
                    var retry=RetryAfter(failures=Math.Min(5,failures+1));
                    Update(new(LightPhase.Retrying,$"{ex.Message} Retrying in {retry.TotalSeconds:0}s."));
                    await delay(retry,ct);
                    continue;
                }
                await delay(tick,ct);
            }
        }
        finally {Release();}
    }

    private static bool Transient(Exception ex) =>
        ex is IOException or TimeoutException or ExternalException or InvalidOperationException or UnauthorizedAccessException;
}
