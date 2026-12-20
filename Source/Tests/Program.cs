using LotusAmbient;
var tests=0;
void Check(bool ok,string message){if(!ok)throw new Exception(message); tests++;}
const int W=80,H=48;
byte[] Image(Func<int,int,Rgb> pixel)
{
    var f=new byte[W*H*4];
    for(int y=0;y<H;y++) for(int x=0;x<W;x++){
        var (r,g,b)=pixel(x,y); int i=(y*W+x)*4;
        f[i]=b; f[i+1]=g; f[i+2]=r;
    }
    return f;
}
var orange=new Rgb(240,80,20);
Check(ColorEngine.Choose(Image((_,_)=>orange),W,H,true,100)==orange,"RGB ordering");
Check(ColorEngine.Choose(Image((_,_)=>orange),W,H,false,50)==new Rgb(120,40,10),"brightness cap");
Check(ColorEngine.Choose(Image((_,_)=>default),W,H,true,100)==default,"black stays dark");
Check(ColorEngine.Choose(Image((x,y)=>x==40&&y==20?orange:default),W,H,false,100)==default,"tiny highlights ignored");
Check(ColorEngine.Choose(Image((_,y)=>y<8||y>=H-8?default:orange),W,H,true,100)==orange,"letterbox removed");
var edge=new Rgb(0,0,240);
var mixed=Image((x,y)=>x<W/5||x>=W-W/5||y<10||y>=H-10?edge:orange);
Check(ColorEngine.Choose(mixed,W,H,true,100)==edge,"edge preference");
Check(ColorEngine.Choose(mixed,W,H,false,100).R>30,"whole scene includes center");
Check(orange.LotusFrame().SequenceEqual(new byte[]{0x7e,7,5,3,240,80,20,16,0xef}),"Lotus frame");
Check(orange.LotusFrame(true).SequenceEqual(new byte[]{0x7e,0,5,3,240,80,20,0,0xef}),"legacy ELK frame");
var fade=new Fade();
Check(fade.Apply(edge,.1,450)==edge,"first preview immediate");
var mid=fade.Apply(orange,.1,450);
Check(mid.R>0&&mid.R<orange.R&&mid.B<edge.B,"smooth transition");
Check(fade.Apply(orange,5,450)==orange,"converges");
Check(fade.Apply(edge,.1,0)==edge,"immediate mode");
Check(new Rgb(2,5,2).Difference(new Rgb(2,2,2))==3,"write deadband");
Console.WriteLine($"{tests} tests passed");
var saved=new StartupProfile("DISPLAY2",new(0xAABBCCDDEEFFUL,1,"ELK-BLEDOM",false),new(0xAABBCCDDEE00UL,0,"L7161",true),true,true,true,60,450);
Check(StartupProfile.Read(saved.Encode())==saved,"startup profile round trip");
Check(StartupProfile.Read((saved with {First=saved.First with {Address=0}}).Encode()) is null,"invalid Bluetooth target rejected");
Check(StartupProfile.Read((saved with {FadeMs=-10}).Encode()) is null,"invalid fade rejected");
Check(StartupProfile.Read("{") is null,"bad startup profile rejected");
Check(StartupProfile.BuildRunCommand(@"C:\Lotus Ambient\LotusAmbient.exe")==@"""C:\Lotus Ambient\LotusAmbient.exe"" --startup","sign-in command quotes");
bool tooLong=false;
try {StartupProfile.BuildRunCommand(new string('x',261));}catch(ArgumentException){tooLong=true;}
Check(tooLong,"Windows run entry length");
Console.WriteLine($"{tests} total checks passed (including startup)");
Check(StartupProfile.Read((saved with {Second=saved.First}).Encode()) is null,"duplicate accessory rejected");
Check(StartupProfile.Read((saved with {Second=null}).Encode())?.Second is null,"second accessory optional");
Check(orange.HiLightingFrame().SequenceEqual(new byte[]{0x55,7,1,240,80,20}),"HiLighting frame");
var halves=Image((x,_)=>x<W/2?orange:edge);
Check(ColorEngine.Choose(halves,W,H,true,100,ScreenZone.Left)==orange,"left zone isolated");
Check(ColorEngine.Choose(halves,W,H,true,100,ScreenZone.Right)==edge,"right zone isolated");
Console.WriteLine($"{tests} checks passed");
Check(Discovery.Identify(" l7161-LED ",false)==DeviceKind.HiLighting,"known HiLighting names");
Check(Discovery.Identify("Living room",false)==DeviceKind.Other,"unknown is never trusted automatically");
Check(Discovery.Identify("",true)==DeviceKind.Lotus,"name-free service match");
var advertisement=Discovery.Merge(("Room strip",false,false),("",false,true));
Check(advertisement==("Room strip",false,true),"name and service survive separate advertisements");
Console.WriteLine($"{tests} checks passed including discovery");

var recovery=new CaptureRecovery();
var reads=0;
Rgb ReadGood(){reads++;return orange;}
Rgb ReadFail(){reads++;throw new IOException("StretchBlt unavailable");}
var ct=CancellationToken.None;
Check(recovery.Poll(false,ReadGood,ct)==(CaptureState.Fresh,orange),"initial frame is fresh");
Check(recovery.Poll(true,ReadGood,ct)==(CaptureState.Paused,default(Rgb))&&reads==1,"screen saver pauses without reading");
Check(recovery.Poll(true,ReadGood,ct).State==CaptureState.Waiting&&reads==1,"waiting does not sample the screen saver");
Check(recovery.Poll(false,ReadFail,ct).State==CaptureState.Waiting&&reads==2,"dismissal alone doesn't resume while Windows is unreadable");
Check(recovery.Poll(false,ReadGood,ct)==(CaptureState.Resumed,orange)&&!recovery.IsPaused,"first readable frame automatically resumes");
Check(recovery.Poll(false,ReadGood,ct).State==CaptureState.Fresh,"resume signal is emitted only once");
Check(recovery.Poll(false,ReadFail,ct).State==CaptureState.Paused,"capture failure alone starts a second pause");
Check(recovery.Poll<Rgb>(false,()=>throw new System.Runtime.InteropServices.ExternalException("GDI unavailable"),ct).State==CaptureState.Waiting,"GDI native error is retried");
Check(recovery.Poll(false,()=>default(Rgb),ct)==(CaptureState.Resumed,default(Rgb)),"valid black frame is not confused with failure");
var propagated=false;
try {recovery.Poll<Rgb>(false,()=>throw new InvalidOperationException(),ct);} catch(InvalidOperationException){propagated=true;}
Check(propagated,"unexpected application errors are not hidden");
using var stop=new CancellationTokenSource();
recovery.Poll(true,ReadGood,stop.Token);
stop.Cancel();
int before=reads;
var canceled=false;
try{recovery.Poll(false,ReadGood,stop.Token);}catch(OperationCanceledException){canceled=true;}
Check(canceled&&reads==before,"stop cancels while paused without another capture");
Check(CaptureRecovery.RetryInterval==TimeSpan.FromMilliseconds(500),"recover at two probes per second");
Console.WriteLine($"{tests} checks passed including screen saver and capture recovery");

Check(Discovery.Identify("Triones:36",false)==DeviceKind.Triones,"Triones is recognized");
Check(Discovery.Identify("LEDBlue-1947",true)==DeviceKind.LedBlue,"specific LEDBlue wins over generic service");
Check(orange.TrionesFrame().SequenceEqual(new byte[]{0x56,240,80,20,0,0xf0,0xaa}),"Triones / LEDBlue RGB frame");
Check(StartupProfile.Read("""{"Display":"DISPLAY1","First":{"Address":55,"AddressType":1,"Name":"Old HiLighting","HiLighting":true},"Second":null,"Legacy":false,"Edges":true,"Split":false,"Brightness":60,"FadeMs":450}""")?.First.Protocol==DeviceKind.HiLighting,"legacy saved device profile migrates");
Check(StartupProfile.Read((saved with {First=saved.First with {Kind=DeviceKind.Triones}}).Encode())?.First.Protocol==DeviceKind.Triones,"new profile survives round trip");
Check(StartupProfile.Read((saved with {First=saved.First with {Kind=DeviceKind.Other}}).Encode()) is null,"unknown profile can't be used at startup");
Check(Enumerable.Range(1,7).Select(n=>RecoveringLight<FakeLink>.RetryAfter(n).TotalSeconds)
    .SequenceEqual(new double[]{1,2,4,8,15,15,15}),"reconnect delay caps at 15 seconds");

using(var quit=new CancellationTokenSource())
{
    var light=new RecoveringLight<FakeLink>();
    var links=new List<FakeLink>();
    var sentFrames=new List<Rgb>();
    var phases=new List<LightPhase>();
    var delays=new List<double>();
    var blue=new Rgb(0,0,180);
    var green=new Rgb(0,160,0);
    int connects=0;
    light.Frame(orange);
    try
    {
        await light.Run(_=>{
            var n=++connects;
            if(n==2)throw new IOException("Bluetooth unreachable");
            if(n==3)
            {
                // The display paused before the new connection becomes usable.
                light.Frame(null);
            }
            var link=new FakeLink(n);
            links.Add(link);
            return Task.FromResult(link);
        },(link,color,_)=>{
            if(link.Id==1)throw new ObjectDisposedException("Cannot access a disposed object");
            sentFrames.Add(color);
            quit.Cancel();
            return Task.CompletedTask;
        },s=>phases.Add(s.Phase),quit.Token,(duration,t)=>{
            delays.Add(duration.TotalSeconds);
            if(duration.TotalSeconds==1)light.Frame(blue);
            if(duration.TotalSeconds<1&&connects==3)light.Frame(green);
            t.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });
    }
    catch(OperationCanceledException) when(quit.IsCancellationRequested){}
    Check(connects==3&&links.Count==2,"disposed WinRT handle is replaced after temporary connect error");
    Check(links.All(x=>x.Disposed),"old and recovered connections both disposed at the right lifecycle end");
    Check(delays.SequenceEqual(new[]{1d,2d,.125d,.125d}),"recovery backs off, and pauses without retry spin");
    Check(sentFrames.SequenceEqual(new[]{green}),"no stale, errored, or queued frame is sent after reconnect");
    Check(phases.SequenceEqual(new[]{LightPhase.Connecting,LightPhase.Retrying,LightPhase.Connecting,
        LightPhase.Retrying,LightPhase.Connecting,LightPhase.Waiting,LightPhase.Active}),"UI state walks through retry and recovery");
}
{
    var output=new RecoveringLight<FakeLink>();
    output.Frame(orange);
    var attempts=0;
    var states=new List<LightPhase>();
    await output.Run(_=>{attempts++;throw new UnsupportedLightException("Unknown endpoint");},
        (_,_,_)=>throw new Exception("Must not write"),x=>states.Add(x.Phase),CancellationToken.None);
    Check(attempts==1&&states[^1]==LightPhase.Unsupported,"wrong profile is reported without guessing or sending");
}
{
    using var stopBoth=new CancellationTokenSource(TimeSpan.FromSeconds(2));
    var one=new RecoveringLight<FakeLink>();
    var other=new RecoveringLight<FakeLink>();
    var retryEntered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var secondWrote=new TaskCompletionSource<Rgb>(TaskCreationOptions.RunContinuationsAsynchronously);
    var delayed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    one.Frame(orange);other.Frame(edge);
    var a=one.Run(_=>throw new IOException("Light 1 temporarily unplugged"),
        (_,_,_)=>throw new Exception("Disconnected light must not write"),
        state=>{if(state.Phase==LightPhase.Retrying)retryEntered.TrySetResult();},
        stopBoth.Token,(_,ct)=>delayed.Task.WaitAsync(ct));
    await retryEntered.Task.WaitAsync(stopBoth.Token);
    var b=other.Run(_=>Task.FromResult(new FakeLink(5)),(_,color,_)=>{
        secondWrote.TrySetResult(color);
        return Task.CompletedTask;
    },_=>{},stopBoth.Token);
    Check(await secondWrote.Task.WaitAsync(stopBoth.Token)==edge&&!a.IsCompleted,
        "a healthy light receives frames while another light is in retry backoff");
    stopBoth.Cancel();
    try{await Task.WhenAll(a,b);}catch(OperationCanceledException) when(stopBoth.IsCancellationRequested){}
    Check(a.IsCanceled&&b.IsCanceled,"stop promptly cancels independent active and retrying lights");
}
Console.WriteLine($"{tests} checks passed including Bluetooth recovery and saved profile migration");

var tl=new Rgb(230,30,10); var tr=new Rgb(0,180,0);
var bl=new Rgb(15,30,210); var br=new Rgb(180,0,130);
var quadrants=Image((x,y)=>y<H/2?(x<W/2?tl:tr):(x<W/2?bl:br));
var expected=new FrameColors(tl,tr,bl,br);
Check(ColorEngine.ChooseFrame(quadrants,W,H,false,100,LightLayout.Corners)==expected,
    "four slots get top left, top right, bottom left, bottom right");
Check(ColorEngine.ChooseFrame(quadrants,W,H,true,100,LightLayout.Corners)==expected,
    "edge sampling stays inside each corner");
var sideFrame=ColorEngine.ChooseFrame(halves,W,H,true,100,LightLayout.Sides);
Check(sideFrame==new FrameColors(orange,edge,orange,edge),"slots 1 and 3 left, 2 and 4 right");
Check(ColorEngine.ChooseFrame(halves,W,H,true,100,LightLayout.Sides)[1]==edge,"old second light stays right");
Check(ColorEngine.ChooseFrame(Image((_,_)=>orange),W,H,true,100,LightLayout.Same)==new FrameColors(orange,orange,orange,orange),
    "same color available for all four outputs");
var four=saved with
{
    Third=new SavedStrip(3,1,"Third light",false,DeviceKind.Triones),
    Fourth=new SavedStrip(4,1,"Fourth light",false,DeviceKind.LedBlue),
    Layout=LightLayout.Corners
};
var fourLoaded=StartupProfile.Read(four.Encode());
Check(fourLoaded==four&&fourLoaded?.GetSlots()[3]?.Protocol==DeviceKind.LedBlue,"four lights saved and restored");
Check(StartupProfile.Read((four with {Fourth=four.First}).Encode()) is null,"duplicate first/fourth address rejected");
Check(StartupProfile.Read((four with {Third=four.Second}).Encode()) is null,"duplicate optional addresses rejected");
Check(StartupProfile.Read((four with {Third=four.Fourth}).Encode()) is null,"duplicate third/fourth address rejected");
Check(StartupProfile.Read((four with {Layout=(LightLayout)99}).Encode()) is null,"invalid four-light layout rejected");
Check(StartupProfile.Read((four with {Second=null,Third=null}).Encode())?.GetSlots()[3]?.Address==4,
    "optional holes do not shift the fourth light's zone");
Check(StartupProfile.Read(saved.Encode())?.Mapping==LightLayout.Sides,"v0.7 split profile loads as left/right");

using(var stopFour=new CancellationTokenSource(TimeSpan.FromSeconds(2)))
{
    var outputs=Enumerable.Range(0,4).Select(_=>new RecoveringLight<FakeLink>()).ToArray();
    var sent=outputs.Select(_=>new TaskCompletionSource<Rgb>(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
    var retrying=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var attempts=0;
    var runningFour=outputs.Select((output,i)=>{
        output.Frame(expected[i]);
        return output.Run(_=>{
            if(i==2&&++attempts==1)throw new IOException("third device removed");
            return Task.FromResult(new FakeLink(i));
        },(_,color,_)=>{sent[i].TrySetResult(color);return Task.CompletedTask;},
        state=>{if(i==2&&state.Phase==LightPhase.Retrying)retrying.TrySetResult();},stopFour.Token,
        (delay,t)=>i==2&&delay>=TimeSpan.FromSeconds(1)?gate.Task.WaitAsync(t):Task.Delay(delay,t));
    }).ToArray();
    await retrying.Task.WaitAsync(stopFour.Token);
    var working=await Task.WhenAll(sent[0].Task,sent[1].Task,sent[3].Task).WaitAsync(stopFour.Token);
    Check(working.SequenceEqual(new[]{tl,tr,br})&&!sent[2].Task.IsCompleted,"three lights keep output while the fourth is offline");
    outputs[2].Frame(orange);
    gate.SetResult();
    Check(await sent[2].Task.WaitAsync(stopFour.Token)==orange,"reconnected fourth output takes latest color");
    stopFour.Cancel();
    try{await Task.WhenAll(runningFour);}catch(OperationCanceledException) when(stopFour.IsCancellationRequested){}
    Check(runningFour.All(t=>t.IsCanceled),"stop cancels four independent workers");
}
Console.WriteLine($"{tests} checks passed including four outputs and zone mapping");

sealed class FakeLink(int id):IDisposable
{
    public int Id=>id;
    public bool Disposed { get; private set; }
    public void Dispose(){if(Disposed)throw new Exception("double dispose");Disposed=true;}
}
