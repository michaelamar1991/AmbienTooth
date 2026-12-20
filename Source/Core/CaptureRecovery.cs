using System.Runtime.InteropServices;

namespace LotusAmbient;

public enum CaptureState { Fresh, Paused, Waiting, Resumed }

// One step of the capture loop. No brightness/color is invented when Windows
// won't give us a frame. Bluetooth is intentionally outside this boundary.
public sealed class CaptureRecovery
{
    public static readonly TimeSpan RetryInterval=TimeSpan.FromMilliseconds(500);
    public bool IsPaused { get; private set; }

    public (CaptureState State,T Frame) Poll<T>(bool saverRunning,Func<T> read,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if(!saverRunning)
        {
            try
            {
                var frame=read();
                token.ThrowIfCancellationRequested();
                var state=IsPaused?CaptureState.Resumed:CaptureState.Fresh;
                IsPaused=false;
                return (state,frame);
            }
            catch(Exception ex) when(ex is IOException or ExternalException)
            {
                token.ThrowIfCancellationRequested();
            }
        }
        var waiting=IsPaused?CaptureState.Waiting:CaptureState.Paused;
        IsPaused=true;
        return (waiting,default!);
    }
}
