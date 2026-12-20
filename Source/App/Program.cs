using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LotusAmbient;
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        const string reopenName=@"Local\LotusAmbient.ShowWindow.v1";
        bool autoStart=args.Contains("--startup",StringComparer.Ordinal);
        using var single=new Mutex(true,@"Local\LotusAmbient.ScreenSync",out bool first);
        if(!first)
        {
            if(autoStart)return;
            // The window may still be initializing; an auto-reset event keeps a
            // request pending until its UI thread is ready to consume it.
            for(int i=0;i<20;i++)
            {
                if(EventWaitHandle.TryOpenExisting(reopenName,out var target))
                {
                    using(target) target.Set();
                    return;
                }
                Thread.Sleep(50);
            }
            MessageBox.Show("An older Lotus Ambient is still running. Exit it before opening AmbienTooth.","AmbienTooth");
            return;
        }
        try
        {
            using var reopen=new EventWaitHandle(false,EventResetMode.AutoReset,reopenName);
            ApplicationConfiguration.Initialize();
            using var form=new AmbientForm(autoStart);
            using var requests=new System.Windows.Forms.Timer{Interval=200};
            requests.Tick+=(_,_)=>{if(reopen.WaitOne(0))form.QueueRestore();};
            requests.Start();
            Application.Run(form);
        }
        finally {single.ReleaseMutex();}
    }
}

internal sealed record MonitorChoice(string Device, string Label)
{
    public override string ToString()=>Label;
}
internal sealed class AmbientForm : Form
{
    private static readonly Color Background=Color.FromArgb(15,19,35);
    private static readonly Color Surface=Color.FromArgb(32,41,66);
    private static readonly Color Ink=Color.FromArgb(237,239,245);
    private static readonly Color Muted=Color.FromArgb(172,182,201);
    private static readonly Color Accent=Color.FromArgb(95,232,210);

    private readonly ComboBox monitors=new(), devices=new(), second=new(), zone=new(), mode=new(), protocol=new();
    private readonly Button scan=new(), findMore=new(), refresh=new(), test=new(), test2=new(), start=new(), preview=new(), stop=new();
    private readonly NumericUpDown light=new(), fade=new();
    private readonly Button enableBoot=new(), disableBoot=new();
    private readonly Label bootLabel=new();
    private bool registered;
    private readonly Dictionary<ulong,DeviceKind> verifiedProfiles=new();
    private readonly Panel swatch=new(),swatchRight=new();
    private readonly Label swatchText=new(), status=new(), connectionStatus=new();
    private readonly ToolTip diagnostics=new();
    private string lastLightError="";
    private CancellationTokenSource? running;
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip trayMenu=new();
    private readonly ToolStripMenuItem trayStop=new("Stop");
    private readonly Icon trayIcon;
    private bool closing;

    public AmbientForm(bool autoStart)
    {
        Text="AmbienTooth | Screen lighting";
        BackColor=Background; ForeColor=Ink;
        Font=new("Segoe UI",10f);
        ClientSize=new(728,632); MinimumSize=new(744,670);
        AutoScaleMode=AutoScaleMode.Dpi;
        StartPosition=FormStartPosition.CenterScreen;
        using(var iconFile=typeof(AmbientForm).Assembly.GetManifestResourceStream("LotusAmbient.TrayIcon")
            ?? throw new InvalidOperationException("Tray icon resource is missing."))
        using(var icon=new Icon(iconFile))
            trayIcon=(Icon)icon.Clone();
        Icon=trayIcon;
        var open=new ToolStripMenuItem("Open AmbienTooth");
        var exit=new ToolStripMenuItem("Exit");
        trayMenu.Items.AddRange(new ToolStripItem[]{open,trayStop,new ToolStripSeparator(),exit});
        tray=new NotifyIcon{Icon=trayIcon,Text="AmbienTooth",ContextMenuStrip=trayMenu,Visible=true};
        open.Click+=(_,_)=>QueueRestore();
        tray.MouseClick+=(_,e)=>{if(e.Button==MouseButtons.Left)QueueRestore();};
        trayStop.Click+=(_,_)=>running?.Cancel();
        exit.Click+=(_,_)=>Close();
        // Some shell actions can minimize without sending SC_MINIMIZE. Handle
        // those after Windows finishes its original window-state transition.
        Resize+=(_,_)=>{
            if(Visible&&IsHandleCreated&&WindowState==FormWindowState.Minimized)
                BeginInvoke((Action)(()=>{
                    if(!IsDisposed&&Visible&&WindowState==FormWindowState.Minimized)Hide();
                }));
        };
        FormClosed+=(_,_)=>{
            tray.Visible=false; tray.Dispose(); trayMenu.Dispose(); trayIcon.Dispose(); diagnostics.Dispose();
        };
        var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new(22,15,22,14),ColumnCount=3,RowCount=13};
        root.ColumnStyles.Add(new(SizeType.Absolute,145));
        root.ColumnStyles.Add(new(SizeType.Percent,100));
        root.ColumnStyles.Add(new(SizeType.Absolute,100));
        foreach(int h in new[]{76,30,41,41,41,39,39,39,46,48,46,76,24})
            root.RowStyles.Add(new(SizeType.Absolute,h));
        Controls.Add(root);
        var hero=new Panel{Dock=DockStyle.Fill,Margin=new(0,0,0,8)};
        hero.Paint+=(_,e)=>{
            if(hero.ClientSize.Width<=0||hero.ClientSize.Height<=0)return;
            using var gradient=new System.Drawing.Drawing2D.LinearGradientBrush(hero.ClientRectangle,
                Color.FromArgb(28,46,72),Color.FromArgb(38,29,64),0f);
            e.Graphics.FillRectangle(gradient,hero.ClientRectangle);
            int size=LogicalToDeviceUnits(46);
            e.Graphics.DrawIcon(trayIcon,new Rectangle(LogicalToDeviceUnits(12),LogicalToDeviceUnits(9),size,size));
        };
        hero.Controls.Add(new Label{Text="AmbienTooth",Font=new("Segoe UI Semibold",22),Location=new(72,4),
            AutoSize=true,ForeColor=Ink,BackColor=Color.Transparent});
        hero.Controls.Add(new Label{Text="SCREEN LIGHTING  /  BLUETOOTH LE",Font=new("Segoe UI",8,FontStyle.Bold),
            Location=new(74,42),AutoSize=true,ForeColor=Accent,BackColor=Color.Transparent});
        AddFull(hero,0);
        AddFull(new Label{Text="Match your display to up to two RGB strips or bulbs.",
            ForeColor=Muted,Dock=DockStyle.Fill},1);
        SetCombo(monitors,"Display"); SetCombo(devices,"Light 1");
        SetCombo(second,"Light 2"); second.Items.Add("No second light");second.SelectedIndex=0;
        SetCombo(zone,"Color mapping");zone.Items.AddRange(["Same color on both","Light 1 left · light 2 right"]);zone.SelectedIndex=0;
        SetCombo(mode,"Sample"); mode.Items.AddRange(["Screen edges","Whole scene"]); mode.SelectedIndex=0;
        SetCombo(protocol,"Bluetooth protocol"); protocol.Items.AddRange(["Lotus Lantern (standard)","ELK compatible (legacy)"]); protocol.SelectedIndex=0;

        Row("Display",monitors,2,refresh);
        Row("Light 1",devices,3,scan);
        Row("Light 2 (optional)",second,4,findMore);
        Row("Color mapping",zone,5);
        Row("Sample region",mode,6);
        Row("Lotus command",protocol,7);

        var settings=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,Margin=new(0),Padding=new(0,5,0,0)};
        settings.Controls.Add(new Label{Text="Output %",AutoSize=true,Margin=new(0,7,8,0)});
        SetNumber(light,"Brightness percentage",0,100,60,5); settings.Controls.Add(light);
        settings.Controls.Add(new Label{Text="Fade ms",AutoSize=true,Margin=new(20,7,8,0)});
        SetNumber(fade,"Fade in milliseconds",100,1500,450,50); settings.Controls.Add(fade);
        settings.Controls.Add(swatch);
        swatch.BackColor=Color.Black; swatch.Width=36; swatch.Height=26; swatch.Margin=new(18,3,0,0);
        swatchRight.BackColor=Color.Black; swatchRight.Width=36; swatchRight.Height=26;
        swatchRight.Margin=new(4,3,0,0);swatchRight.Visible=false;
        settings.Controls.Add(swatchRight);
        swatchText.Text="#000000"; swatchText.ForeColor=Muted; swatchText.AutoSize=true; swatchText.Margin=new(6,7,0,0);
        settings.Controls.Add(swatchText);
        AddFull(settings,8);
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new(0,2,0,0)};
        foreach(var b in new[]{preview,test,test2,start,stop}){b.Width=105;actions.Controls.Add(b);}
        AddFull(actions,9);
        status.Text="Turn on the strip, then scan. Preview works without Bluetooth.";
        status.ForeColor=Ink; status.Dock=DockStyle.Fill;
        status.TextAlign=ContentAlignment.MiddleLeft; status.Padding=new(10,0,10,0);
        connectionStatus.ForeColor=Accent; connectionStatus.Dock=DockStyle.Bottom;
        connectionStatus.Height=31; connectionStatus.Padding=new(10,0,10,0);
        connectionStatus.TextAlign=ContentAlignment.MiddleLeft;
        var health=new Panel{Dock=DockStyle.Fill,Margin=new(0,3,0,3),BackColor=Surface};
        health.Controls.Add(status);
        health.Controls.Add(connectionStatus);
        var boot=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Margin=new(0,2,0,0)};
        enableBoot.Width=178; disableBoot.Width=122;
        bootLabel.ForeColor=Muted; bootLabel.AutoSize=true;bootLabel.Margin=new(8,10,0,0);
        foreach(var c in new Control[]{enableBoot,disableBoot,bootLabel})boot.Controls.Add(c);
        AddFull(boot,10);
        AddFull(health,11);
        AddFull(new Label{Text="LOCAL ONLY  ·  ONE COLOR PER LIGHT  ·  MINIMIZE TO TRAY", ForeColor=Muted,Dock=DockStyle.Fill,Font=new("Segoe UI",8.5f)},12);

        SetButton(refresh,"Refresh");
        SetButton(scan,"Scan");
        SetButton(findMore,"Find more");
        SetButton(preview,"Preview only");
        SetButton(test,"Test light 1");
        SetButton(test2,"Test light 2");
        SetButton(start,"Start sync",true);
        SetButton(stop,"Stop");
        SetButton(enableBoot,"Save & enable startup");
        SetButton(disableBoot,"Disable startup");
        enableBoot.Click+=(_,_)=>ChangeStartup(true);
        disableBoot.Click+=(_,_)=>ChangeStartup(false);
        refresh.Click+=(_,_)=>RefreshMonitors();
        scan.Click+=async (_,_)=>await Run(ct=>Scan(ct,false));
        findMore.Click+=async (_,_)=>await Run(ct=>Scan(ct,true));
        preview.Click+=async (_,_)=>await Run(ct=>Stream(false,ct));
        test.Click+=async (_,_)=>await Run(ct=>Test(devices.SelectedItem as Strip,ct));
        test2.Click+=async (_,_)=>await Run(ct=>Test(second.SelectedItem as Strip,ct));
        start.Click+=async (_,_)=>await Run(ct=>Stream(true,ct));
        stop.Click+=(_,_)=>running?.Cancel();
        devices.SelectedIndexChanged+=(_,_)=>UpdateButtons();
        second.SelectedIndexChanged+=(_,_)=>UpdateButtons();
        monitors.SelectedIndexChanged+=(_,_)=>UpdateButtons();
        FormClosing+=(_,e)=>{if(running is not null){e.Cancel=true;closing=true;running.Cancel();}};
        RefreshMonitors();
        try{registered=StartupSettings.Registered();}
        catch(Exception ex){Say($"Couldn't read Windows startup settings: {ex.Message}");}
        bool loaded=LoadProfile();
        if(autoStart&&registered&&loaded)
        {
            WindowState=FormWindowState.Minimized;
            Shown+=async (_,_)=>{
                Hide();
                await Run(ct=>Stream(true,ct,boot:true));
            };
        }
        else if(autoStart)
            Say("Startup sync is not configured. Select the strip and display, then save startup settings.");
        UpdateButtons();

        void AddFull(Control c,int row){root.Controls.Add(c,0,row);root.SetColumnSpan(c,3);}
        void Row(string label,Control control,int row, Control? extra=null)
        {
            root.Controls.Add(new Label{Text=label,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Muted},0,row);
            root.Controls.Add(control,1,row);
            if(extra!=null)root.Controls.Add(extra,2,row);else root.SetColumnSpan(control,2);
        }
    }

    private static void SetCombo(ComboBox c,string name)
    {
        c.AccessibleName=name;c.DropDownStyle=ComboBoxStyle.DropDownList;c.Dock=DockStyle.Fill;
        c.Margin=new(0,7,6,0);c.BackColor=Surface;c.ForeColor=Ink;
    }
    private static void SetNumber(NumericUpDown n,string name,int min,int max,int value,int step)
    {
        n.AccessibleName=name;n.Minimum=min;n.Maximum=max;n.Value=value;n.Increment=step;
        n.Width=65;n.BackColor=Surface;n.ForeColor=Ink;
    }
    private static void SetButton(Button b,string text,bool primary=false)
    {
        b.Text=text;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Surface;
        b.BackColor=primary?Accent:Surface;b.ForeColor=primary?Background:Ink;
        b.Height=33;b.Margin=new(0,4,7,4);
    }
    private void RefreshMonitors()
    {
        var selected=(monitors.SelectedItem as MonitorChoice)?.Device;
        var screens=Screen.AllScreens.OrderByDescending(s=>s.Primary).ThenBy(s=>s.DeviceName).ToArray();
        monitors.Items.Clear();
        foreach(var s in screens)
        {
            var label=s.DeviceName.Replace(@"\\.\","") + (s.Primary?" (main)":"")+$"  ·  {s.Bounds.Width} × {s.Bounds.Height}";
            monitors.Items.Add(new MonitorChoice(s.DeviceName,label));
        }
        if(monitors.Items.Count>0)
          monitors.SelectedIndex=Math.Max(0,Array.FindIndex(screens,s=>s.DeviceName==selected));
    }
    private bool LoadProfile()
    {
        var p=StartupSettings.Read();
        if(p is null) return false;
        static Strip Restore(SavedStrip p)=>new(p.Address,(Windows.Devices.Bluetooth.BluetoothAddressType)p.AddressType,p.Name,0,p.Protocol);
        var d=Restore(p.First);
        devices.Items.Add(d);
        devices.SelectedItem=d;
        second.Items.Add(d);
        if(p.Second is not null)
        {
            var extra=Restore(p.Second);
            devices.Items.Add(extra);second.Items.Add(extra);second.SelectedItem=extra;
        }
        zone.SelectedIndex=p.Split?1:0;
        mode.SelectedIndex=p.Edges?0:1;
        protocol.SelectedIndex=p.Legacy?1:0;
        light.Value=p.Brightness;
        fade.Value=p.FadeMs;
        var screen=monitors.Items.OfType<MonitorChoice>().FirstOrDefault(x=>x.Device==p.Display);
        if(screen is not null){monitors.SelectedItem=screen;return true;}
        monitors.SelectedIndex=-1;
        Say("Saved display is unavailable. Choose a display and save startup settings again.");
        return false;
    }
    private void ChangeStartup(bool enable)
    {
        if(running is not null) return;
        try
        {
            if(enable)
            {
                if(devices.SelectedItem is not Strip d || monitors.SelectedItem is not MonitorChoice m)
                    throw new ArgumentException("Choose your strip and display first.");
                static SavedStrip Save(Strip x)=>new(x.Address,(int)x.AddressType,x.Name,x.Kind==DeviceKind.HiLighting,x.Kind);
                var extra=second.SelectedItem as Strip;
                d=ForSync(d);
                if(extra is not null)extra=ForSync(extra);
                if(extra?.Address==d.Address) throw new ArgumentException("Select different devices for strip 1 and strip 2.");
                StartupSettings.Enable(new(m.Device,Save(d),extra is null?null:Save(extra),
                    protocol.SelectedIndex==1,mode.SelectedIndex==0,zone.SelectedIndex==1,(int)light.Value,(int)fade.Value));
                registered=true;
                Say("Saved. Sync starts minimized at your next Windows sign-in.");
            }
            else
            {
                StartupSettings.Disable();
                registered=false;
                Say("Automatic sign-in sync is off.");
            }
        }
        catch(Exception ex){Say(ex.Message);}
        UpdateButtons();
    }
    private const int WmSysCommand=0x0112, ScMinimize=0xF020, SwRestore=9;

    protected override void WndProc(ref Message m)
    {
        if(m.Msg==WmSysCommand&&(m.WParam.ToInt64()&0xFFF0)==ScMinimize)
        {
            // Hide instead of letting the native window enter the iconic state.
            // Sync lives in the UI message loop, which is still running.
            Hide();
            m.Result=IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }

    internal void QueueRestore()
    {
        if(!closing&&!IsDisposed&&IsHandleCreated)
            BeginInvoke((Action)RestoreFromTray);
    }

    private void RestoreFromTray()
    {
        if(closing||IsDisposed)return;
        Show();
        // Sign-in or a shell action may have left the HWND genuinely minimized.
        if(IsIconic(Handle)||WindowState==FormWindowState.Minimized)
        {
            ShowWindow(Handle,SwRestore);
            if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        }
        if(WindowState==FormWindowState.Normal)
        {
            var titleBar=new Rectangle(Left,Top,Width,Math.Min(32,Height));
            var screens=Screen.AllScreens;
            if(!screens.Any(screen=>Rectangle.Intersect(titleBar,screen.WorkingArea) is {Width:>=80,Height:>=16}))
            {
                var area=Screen.FromPoint(Cursor.Position).WorkingArea;
                Location=new Point(area.Left+Math.Max(0,(area.Width-Width)/2),
                                   area.Top+Math.Max(0,(area.Height-Height)/2));
            }
        }
        BringToFront();
        Activate();
    }

    [DllImport("user32.dll")]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hwnd,int command);

    private void UpdateButtons()
    {
        bool busy=running is not null;
        scan.Enabled=findMore.Enabled=refresh.Enabled=monitors.Enabled=devices.Enabled=second.Enabled=zone.Enabled=protocol.Enabled=!busy;
        preview.Enabled=!busy&&monitors.SelectedItem is not null;
        test.Enabled=!busy&&devices.SelectedItem is Strip;
        test2.Enabled=!busy&&second.SelectedItem is Strip;
        start.Enabled=test.Enabled&&preview.Enabled;
        stop.Enabled=busy;
        trayStop.Enabled=busy;
        tray.Text=busy?"AmbienTooth • active":"AmbienTooth • idle";
        enableBoot.Enabled=start.Enabled;
        disableBoot.Enabled=!busy&&registered;
        bootLabel.Text=registered?"Starts at sign-in":"Startup off";
    }
    private void Say(string s)
    {
        if(status.Text!=s){status.Text=s;diagnostics.SetToolTip(status,s);}
    }
    private void ShowRgb(Rgb c)
    {
        swatch.BackColor=Color.FromArgb(c.R,c.G,c.B);
        swatchRight.Visible=false;
        swatchText.Text=$"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }
    private async Task Run(Func<CancellationToken,Task> step)
    {
        if(running is not null) return;
        using var cancel=new CancellationTokenSource();
        running=cancel;
        connectionStatus.Text="";
        UpdateButtons();
        try {await step(cancel.Token);}
        catch(OperationCanceledException) when(cancel.IsCancellationRequested)
        { Say("Stopped. Lights keep their last color."); connectionStatus.Text=""; }
        catch(Exception ex)
        { Say(ex.Message); }
        finally
        {
            running=null;
            UpdateButtons();
            if(closing) Close();
        }
    }
    private async Task Scan(CancellationToken ct,bool expanded)
    {
        var before=devices.SelectedItem as Strip;
        var before2=second.SelectedItem as Strip;
        devices.Items.Clear(); second.Items.Clear();second.Items.Add("No second light");second.SelectedIndex=0;
        Say(expanded?"Looking for all nearby BLE devices for 12 seconds…":"Scanning for known lighting controllers…");
        foreach(var d in await BluetoothLink.Scan(ct,expanded))
        {
            devices.Items.Add(d);second.Items.Add(d);
            if(d.Address==before?.Address) devices.SelectedItem=d;
            if(d.Address==before2?.Address) second.SelectedItem=d;
        }
        if(devices.Items.Count==0)
        {
            Say("No compatible broadcast found. Turn on the strip, close Lotus Lantern on iPhone and scan again.");
            return;
        }
        // Even one device is not picked automatically; the user selects the target.
        int count=devices.Items.OfType<Strip>().Count(d=>!d.Unverified);
        Say(expanded
            ? $"{devices.Items.Count} nearby devices ({count} recognized). Test only lights you own."
            : $"{count} recognized controllers. If a light is missing, choose Find more.");
    }
    private async Task Test(Strip? d,CancellationToken ct)
    {
        if(d is null) return;
        bool check=d.Unverified;
        if(check)
        {
            var kind=ChooseProfile(d);
            if(kind is not DeviceKind chosen)return;
            d=d with{Kind=chosen};
            verifiedProfiles.Remove(d.Address);
        }
        Say($"Testing {d.Name}…");
        using var link=await BluetoothLink.Connect(d,ct);
        var teal=new Rgb(0,110,85);
        await link.Send(teal,protocol.SelectedIndex==1,ct);
        ShowRgb(teal);
        if(check)
        {
            if(MessageBox.Show(this,"Did your selected light turn teal? Only choose Yes if you saw it change.",
                               "Verify the test color",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                verifiedProfiles[d.Address]=d.Kind;
            Say(verifiedProfiles.ContainsKey(d.Address)?"Light verified. You can start sync now.":"Not verified. Sync won't send to this device.");
        }
        else Say(d.Kind==DeviceKind.Lotus?"Teal sent. If it didn’t change, try the legacy Lotus command.":"Teal sent. If it didn’t change, check the light’s model and whether it is on.");
    }

    private DeviceKind? ChooseProfile(Strip d)
    {
        using var box=new Form{Text="Identify your RGB controller",StartPosition=FormStartPosition.CenterParent,
            ClientSize=new(455,160),FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,
            BackColor=Background,ForeColor=Ink,Font=Font};
        var text=new Label{Text=$"Only test your own light: {d.Name} · {d.Address & 0xFFFF:X4}\nSelect a documented profile for this exact controller.",
            Location=new(16,14),Size=new(420,50)};
        var choices=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Location=new(16,70),Width=420};
        var kinds=new[]{DeviceKind.Lotus,DeviceKind.HiLighting,DeviceKind.Triones,DeviceKind.LedBlue};
        choices.Items.AddRange(["Lotus / ELK — FFF0 / FFF3","HiLighting L7161 — Nordic UART",
            "Triones RGBW — FFD5 / FFD9","LEDBlue / LEDBLE — FFE5 / FFE9"]);
        var ok=new Button{Text="Test teal",DialogResult=DialogResult.OK,Location=new(243,114),Width=93,Enabled=false};
        var cancel=new Button{Text="Cancel",DialogResult=DialogResult.Cancel,Location=new(343,114),Width=93};
        choices.SelectedIndexChanged+=(_,_)=>ok.Enabled=choices.SelectedIndex>=0;
        box.Controls.AddRange([text,choices,ok,cancel]);box.AcceptButton=ok;box.CancelButton=cancel;
        return box.ShowDialog(this)==DialogResult.OK&&choices.SelectedIndex>=0?kinds[choices.SelectedIndex]:null;
    }

    private async Task Stream(bool useBluetooth,CancellationToken ct,bool boot=false)
    {
        if(monitors.SelectedItem is not MonitorChoice monitor) return;
        var selection=devices.SelectedItem as Strip;
        var extra=second.SelectedItem as Strip;
        if(useBluetooth)
        {
            if(selection is null)return;
            if(extra?.Address==selection.Address)throw new IOException("Select a different controller for each light.");
            selection=ForSync(selection);
            if(extra is not null)extra=ForSync(extra);
        }
        bool split=zone.SelectedIndex==1&&extra is not null;
        bool legacy=protocol.SelectedIndex==1;
        using var session=CancellationTokenSource.CreateLinkedTokenSource(ct);
        var token=session.Token;
        var first=useBluetooth?new RecoveringLight<BluetoothLink>():null;
        var outputRight=useBluetooth&&extra is not null?new RecoveringLight<BluetoothLink>():null;
        var firstState=new LightState(LightPhase.Waiting);
        var secondState=new LightState(LightPhase.Waiting);
        var recovery=new CaptureRecovery();
        lastLightError="";
        async Task DriveOutput(RecoveringLight<BluetoothLink> output,Strip device,bool isSecond)
        {
            try
            {
                await output.Run(t=>BluetoothLink.Connect(device,t),(link,rgb,t)=>link.Send(rgb,legacy,t),
                    update=>{
                        if(isSecond)secondState=update;else firstState=update;
                        if(update.Phase is LightPhase.Retrying or LightPhase.Unsupported)
                            lastLightError=$"{device.Name}: {update.Detail}";
                        ShowHealth();
                    },token);
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch{session.Cancel();throw;}
        }
        void ShowHealth()
        {
            if(!useBluetooth)return;
            static string LabelFor(LightState state)=>state.Phase switch
            {
                LightPhase.Waiting=>"waiting for display", LightPhase.Connecting=>"connecting",
                LightPhase.Active=>"syncing", LightPhase.Retrying=>"retrying",
                _=>"unsupported profile"
            };
            var health=$"Light 1: {LabelFor(firstState)}"+(outputRight is null?"":$"     Light 2: {LabelFor(secondState)}");
            if(connectionStatus.Text!=health)connectionStatus.Text=health;
            var detail=lastLightError.Length==0?health:lastLightError;
            if(diagnostics.GetToolTip(connectionStatus)!=detail)diagnostics.SetToolTip(connectionStatus,detail);
            tray.Text=recovery.IsPaused?"AmbienTooth • waiting for display":
                firstState.Phase==LightPhase.Retrying||(outputRight is not null&&secondState.Phase==LightPhase.Retrying)
                ?"AmbienTooth • reconnecting":"AmbienTooth • sync enabled";
        }
        ScreenGrab? capture=null;
        var output1=first is null?Task.CompletedTask:DriveOutput(first,selection!,false);
        var output2=outputRight is null?Task.CompletedTask:DriveOutput(outputRight,extra!,true);
        const string previewText="Preview only. No commands are sent to your lights.";
        const string activeText="Screen sync enabled. You can minimize to tray.";
        try
        {
            if(boot)
            {
                Say("Waiting for Windows Bluetooth at sign-in…");
                await Task.Delay(TimeSpan.FromSeconds(5),token);
            }
            Say(useBluetooth?activeText:previewText);
            var smoother=new Fade(); var smoother2=new Fade();
            var watch=Stopwatch.StartNew();
            Rectangle bounds=Rectangle.Empty;
            double now=0,last=0,lastDisplayCheck=0;
            (Rgb First,Rgb Second) ReadFrame()
            {
                if(recovery.IsPaused||bounds.IsEmpty||now-lastDisplayCheck>=2)
                {
                    var current=Screen.AllScreens.FirstOrDefault(x=>x.DeviceName==monitor.Device);
                    if(current is null||current.Bounds.IsEmpty)throw new IOException("Selected display is unavailable.");
                    bounds=current.Bounds;
                    lastDisplayCheck=now;
                }
                return (capture??=new ScreenGrab()).Read(bounds,mode.SelectedIndex==0,(int)light.Value,split);
            }
            while(true)
            {
                token.ThrowIfCancellationRequested();
                now=watch.Elapsed.TotalSeconds;
                var (state,frame)=recovery.Poll(ScreenGrab.ScreenSaverRunning(),ReadFrame,token);
                if(state is CaptureState.Paused or CaptureState.Waiting)
                {
                    first?.Frame(null);outputRight?.Frame(null);
                    capture?.Dispose();capture=null;
                    if(state==CaptureState.Paused)
                    {
                        Say("Display unavailable. Sync will resume automatically.");
                        tray.Text="AmbienTooth • waiting for display";
                    }
                    await Task.Delay(CaptureRecovery.RetryInterval,token);
                    continue;
                }
                bool resumed=state==CaptureState.Resumed;
                if(resumed){Say(useBluetooth?activeText:previewText);ShowHealth();}
                double elapsed=resumed?Math.Min(now-last,0.125):now-last;
                var c=smoother.Apply(frame.First,elapsed,(int)fade.Value);
                var c2=smoother2.Apply(frame.Second,elapsed,(int)fade.Value);
                last=now;
                if(split)
                {
                    swatch.BackColor=Color.FromArgb(c.R,c.G,c.B);
                    swatchRight.BackColor=Color.FromArgb(c2.R,c2.G,c2.B);
                    swatchRight.Visible=true;
                    swatchText.Text=$"L #{c.R:X2}{c.G:X2}{c.B:X2}  R #{c2.R:X2}{c2.G:X2}{c2.B:X2}";
                }
                else ShowRgb(c);
                first?.Frame(c);outputRight?.Frame(c2);
                await Task.Delay(125,token);
            }
        }
        finally
        {
            session.Cancel();
            capture?.Dispose();
            await Task.WhenAll(output1,output2);
        }
    }

    private Strip ForSync(Strip candidate)
    {
        if(!candidate.Unverified)return candidate;
        if(!verifiedProfiles.TryGetValue(candidate.Address,out var profile))
            throw new IOException("Test the selected controller profile and confirm the light changes before syncing or saving.");
        return candidate with{Kind=profile};
    }
}
