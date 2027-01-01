using System.Runtime.InteropServices;

internal sealed record SoundDevice(string Id,string Name);
internal sealed record SoundState(int Volume,bool Muted,string? Device,string? OutputName=null);
internal sealed partial class SystemAudio : IDisposable {
    static readonly Guid EnumeratorClass=new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    static readonly Guid VolumeInterface=new("5CDF2C82-841E-4546-9722-0CF74078229A");
    static readonly Guid PolicyClass=new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
    IDeviceEnumerator? enumerator;
    IEndpointVolume? endpoint;
    string? current,outputName;
    IDeviceEnumerator Enumerator=>enumerator??=(IDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(EnumeratorClass,true)!)!;
    static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    static void Release(object? obj){if(obj!=null && Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
    IEndpointVolume Volume(){
        Check(Enumerator.GetDefaultAudioEndpoint(0,1,out var device));
        try{
            Check(device.GetId(out var id));
            if(endpoint!=null && id==current)return endpoint;
            DisconnectMeter();Release(endpoint);endpoint=null;current=null;
            Check(device.Activate(VolumeInterface,23,0,out var obj));
            endpoint=(IEndpointVolume)obj;current=id;
            try{outputName=DeviceName(device,id);}catch(COMException){outputName=null;}
            return endpoint;
        }finally{Release(device);}
    }
    internal static bool IsHeadset(string? name)=>name!=null &&
        new[]{"JBL","fone","headset","headphone"}.Any(word=>name.Contains(word,StringComparison.OrdinalIgnoreCase));
    public SoundState Read(){
        try{
            var volume=Volume();
            Check(volume.GetMasterVolumeLevelScalar(out var scalar));
            Check(volume.GetMute(out bool muted));
            return new((int)Math.Round(scalar*100),muted,current,outputName);
        }catch(COMException){return new(0,false,null);}
    }
    // Aumentar o volume também tira do mudo, como as teclas do Windows.
    public void SetVolume(int value){
        var device=Volume();
        Check(device.GetMasterVolumeLevelScalar(out float before));
        Check(device.SetMasterVolumeLevelScalar(Math.Clamp(value,0,100)/100f,Guid.Empty));
        if(value>Math.Round(before*100))Check(device.SetMute(false,Guid.Empty));
    }
    public void ToggleMute(){
        var device=Volume();Check(device.GetMute(out bool old));Check(device.SetMute(!old,Guid.Empty));
    }
    public List<SoundDevice> Outputs(){
        var result=new List<SoundDevice>();
        Check(Enumerator.EnumAudioEndpoints(0,1,out var devices));
        try{
            Check(devices.GetCount(out uint count));
            for(uint i=0;i<count;i++){
                Check(devices.Item(i,out var dev));
                try{
                    Check(dev.GetId(out var id));
                    result.Add(new(id,DeviceName(dev,id)));
                }finally{Release(dev);}
            }
        }finally{Release(devices);}
        return result;
    }
    static string DeviceName(IDevice device,string id){
        Check(device.OpenPropertyStore(0,out var props));
        try{
            var key=new Key{Format=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Id=14};
            Check(props.GetValue(ref key,out var name));
            try{return name.Kind==31?Marshal.PtrToStringUni(name.Pointer)??id:id;}
            finally{PropVariantClear(ref name);}
        }finally{Release(props);}
    }
    public void Select(string id){
        var policy=(IPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(PolicyClass,true)!)!;
        try{
            Check(policy.SetDefaultEndpoint(id,1));
            Check(policy.SetDefaultEndpoint(id,0));
            Check(policy.SetDefaultEndpoint(id,2));
        }finally{Release(policy);}
    }
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions {
        void Slot0();void Slot1();
        void GetSessionEnumerator(out IListSessions list);
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IListSessions {
        void GetCount(out int count);
        void GetSession(int index,out ISession session);
    }
    [ComImport,Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession {
        void Slot0();void Slot1();void Slot2();void Slot3();void Slot4();void Slot5();void Slot6();void Slot7();void Slot8();void Slot9();void Slot10();
        void GetProcessId(out int pid);
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPeak { void GetPeakValue(out float peak); }
    IPeak? outputMeter;
    public void DisconnectMeter(){Release(outputMeter);outputMeter=null;}
    public float OutputLevel(){
        try{
            if(outputMeter==null){
                Check(Enumerator.GetDefaultAudioEndpoint(0,1,out var device));
                try{Check(device.Activate(typeof(IPeak).GUID,23,0,out var obj));outputMeter=(IPeak)obj;}
                finally{Release(device);}
            }
            outputMeter.GetPeakValue(out float peak);return Math.Clamp(peak,0,1);
        }catch(COMException){DisconnectMeter();return 0;}
    }
    readonly List<IPeak> meters=[];
    void ClearMeters(){
        foreach(var meter in meters)Release(meter);
        meters.Clear();
    }
    public void FindSpotify(){
        ClearMeters();
        IDevice? device=null;
        object? manager=null;
        IListSessions? list=null;
        try{
            Check(Enumerator.GetDefaultAudioEndpoint(0,1,out device));
            Check(device.Activate(typeof(ISessions).GUID,23,0,out manager));
            if(manager is not ISessions sessions)return; sessions.GetSessionEnumerator(out list);if(list==null)return;
            list.GetCount(out int count);
            for(int i=0;i<count;i++){
                list.GetSession(i,out var entry);if(entry==null)continue;
                try{
                    entry.GetProcessId(out int pid);
                    using var process=System.Diagnostics.Process.GetProcessById(pid);
                    if(process.ProcessName.Equals("Spotify",StringComparison.OrdinalIgnoreCase)&&entry is IPeak peak){
                        meters.Add(peak);
                        continue;
                    }
                }catch(ArgumentException){}catch(InvalidOperationException){}
                Release(entry);
            }
        }catch(COMException){}finally{Release(list);Release(manager);Release(device);}
    }
    public float SpotifyPeak(){
        float value=0;
        foreach(var meter in meters){
            try{meter.GetPeakValue(out float peak);value=Math.Max(value,peak);}
            catch(COMException){}
        }
        return value;
    }
    public void Dispose(){ClearMeters();DisconnectMeter();Release(endpoint);endpoint=null;Release(enumerator);enumerator=null;}
    [DllImport("ole32")]static extern int PropVariantClear(ref Variant value);
    [StructLayout(LayoutKind.Sequential)] struct Key{public Guid Format;public int Id;}
    [StructLayout(LayoutKind.Explicit,Size=24)] struct Variant{[FieldOffset(0)]public ushort Kind;[FieldOffset(8)]public nint Pointer;}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnumerator{
        [PreserveSig]int EnumAudioEndpoints(int flow,uint mask,out IDevices devices);
        [PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
    }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices{
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int Item(uint i,out IDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice{
        [PreserveSig]int Activate(in Guid id,uint context,nint activation,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
        [PreserveSig]int OpenPropertyStore(uint access,out IProperties store);
        [PreserveSig]int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProperties{
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int GetAt(uint index,out Key key);
        [PreserveSig]int GetValue(ref Key key,out Variant value);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpointVolume{
        void Register();void Unregister();void ChannelCount();void SetMasterVolumeLevel();
        [PreserveSig]int SetMasterVolumeLevelScalar(float value,in Guid context);
        void GetMasterVolumeLevel();
        [PreserveSig]int GetMasterVolumeLevelScalar(out float value);
        void SetChannelVolumeLevel();void SetChannelVolumeLevelScalar();void GetChannelVolumeLevel();void GetChannelVolumeLevelScalar();
        [PreserveSig]int SetMute([MarshalAs(UnmanagedType.Bool)]bool muted,in Guid context);
        [PreserveSig]int GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
    }
    [ComImport,Guid("F8679F50-850A-41CF-9C72-430F290290C8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicy{
        void Slot0();void Slot1();void Slot2();void Slot3();void Slot4();
        void Slot5();void Slot6();void Slot7();void Slot8();void Slot9();
        [PreserveSig]int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)]string id,int role);
    }
}

internal sealed class SoundPanel : Form {
    readonly SystemAudio audio;
    readonly Action changed;
    readonly VolumeSlider slider=new(){Dock=DockStyle.Fill};
    readonly Label percent=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleRight};
    readonly RoundedButton mute=new(){Dock=DockStyle.Fill};
    readonly SoundOutputList outputs=new(){Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,DisplayMember="Name"};
    readonly Label notice=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
    readonly System.Windows.Forms.Timer pointerTimer=new(){Interval=25};
    int hoveredOutput=-1;
    bool syncing, pointerEntered, clickedOutside;
    int outsideTicks;
    long openedAt;
    const double targetOpacity=1;
    Bitmap? surface;
    int finish;
    readonly TableLayoutPanel layout;
    public SoundPanel(SystemAudio system, Rectangle anchor, Action onChanged){
        audio=system;changed=onChanged;
        Text="Som";Font=new Font("Segoe UI",10F);BackColor=Color.FromArgb(24,39,59);ForeColor=Color.FromArgb(240,245,252);
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;KeyPreview=true;
        int frame=0;
        pointerTimer.Tick+=(_,_)=>{
            slider.EaseVolume();
            if(++frame%2==0)slider.UpdateMeter(audio.OutputLevel());
            if(frame%20==0&&!slider.Capture)RefreshSound(false);
            if(Opacity<targetOpacity){
                double t=Math.Clamp(System.Diagnostics.Stopwatch.GetElapsedTime(openedAt).TotalMilliseconds/140,0,1);
                Opacity=targetOpacity*(1-.24*Math.Pow(1-t,3));
            }
            var pointer=Cursor.Position;
            if(Bounds.Contains(pointer)){
                pointerEntered=true;
                outsideTicks=0;clickedOutside=false;
            }else if(MouseButtons!=MouseButtons.None){
                // Fecha só depois de soltar o botão: fechar no meio do clique atrapalhava o play e pause da barra.
                if(!anchor.Contains(pointer) && !slider.Capture)clickedOutside=true;
            }else if(clickedOutside || pointerEntered && ++outsideTicks>=20)Close();
        };
        Shown+=(_,_)=>pointerTimer.Start();
        FormClosed+=(_,_)=>{pointerTimer.Dispose();audio.DisconnectMeter();};
        Deactivate+=(_,_)=>Close();
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;Close();}};
        StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
        int D(int n)=>(int)Math.Round(n*DeviceDpi/96f);
        ClientSize=new(D(420),D(424));
        layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(D(14))};
        layout.RowStyles.Add(new(SizeType.Absolute,D(58)));layout.RowStyles.Add(new(SizeType.Absolute,D(50)));layout.RowStyles.Add(new(SizeType.Absolute,D(44)));
        layout.RowStyles.Add(new(SizeType.Percent,100));layout.RowStyles.Add(new(SizeType.Absolute,D(22)));
        layout.Paint+=(_,e)=>{
            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var border=RoundedButton.Rounded(Rectangle.Inflate(layout.ClientRectangle,-1,-1),D(20));
            using var rim=new Pen(Color.FromArgb(finish switch{2=>174,1=>102,_=>40},210,232,255),1.5f);
            e.Graphics.DrawPath(rim,border);
        };
        var header=new Panel{BackColor=Color.Transparent,Dock=DockStyle.Fill,Margin=Padding.Empty};
        header.Paint+=(_,e)=>{
            float k=header.DeviceDpi/96f;
            using var title=new Font("Segoe UI",17,FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics,"Volume",title,new Rectangle((int)(3*k),0,(int)(140*k),header.Height),ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            e.Graphics.ScaleTransform(k,k);
            MenuArt.Ribbon(e.Graphics,145,28,header.Width/k-150);
        };
        layout.Controls.Add(header,0,0);
        percent.Font=new Font("Segoe UI",12,FontStyle.Bold);
        percent.ForeColor=Color.FromArgb(157,232,227);
        var volume=new VolumeStrip{Dock=DockStyle.Fill,ColumnCount=3,Margin=new Padding(0)};
        volume.RowCount=1;volume.RowStyles.Add(new(SizeType.Percent,100));
        volume.ColumnStyles.Add(new(SizeType.Absolute,D(46)));volume.ColumnStyles.Add(new(SizeType.Percent,100));volume.ColumnStyles.Add(new(SizeType.Absolute,D(67)));
        slider.BackColor=BackColor;slider.AccessibleName="Volume do sistema";
        slider.WheelEnabled=true;
        slider.MouseEnter+=(_,_)=>{if(ContainsFocus)slider.Focus();};
        mute.AccessibleName="Silenciar ou reativar o som";
        mute.BackColor=VolumeStrip.Fill;mute.ForeColor=ForeColor;mute.Margin=new Padding(D(5),D(7),0,D(7));
        mute.Font=new Font("Segoe MDL2 Assets",13F);
        percent.Margin=new Padding(0,0,D(14),0);
        slider.BackColor=percent.BackColor=VolumeStrip.Fill;
        slider.Margin=Padding.Empty;
        volume.Controls.Add(mute,0,0);volume.Controls.Add(slider,1,0);volume.Controls.Add(percent,2,0);layout.Controls.Add(volume,0,1);
        layout.Controls.Add(new Label{BackColor=Color.Transparent,Text="Dispositivo de saída",Dock=DockStyle.Fill,Margin=new Padding(4,0,4,0),TextAlign=ContentAlignment.MiddleLeft,Font=new Font(Font,FontStyle.Bold)},0,2);
        outputs.BackColor=BackColor;outputs.IntegralHeight=false;outputs.ForeColor=ForeColor;outputs.AccessibleName="Dispositivo de saída";
        notice.BackColor=Color.Transparent;
        layout.Controls.Add(outputs,0,3);layout.Controls.Add(notice,0,4);Controls.Add(layout);
        slider.Scroll+=(_,_)=>Change(()=>audio.SetVolume(slider.Value));
        mute.Click+=(_,_)=>Change(audio.ToggleMute);
        outputs.SelectedIndexChanged+=(_,_)=>{if(!syncing&&outputs.SelectedItem is SoundDevice item)Change(()=>audio.Select(item.Id));};
        outputs.DrawMode=DrawMode.OwnerDrawFixed;
        outputs.ItemHeight=D(52);
        outputs.Cursor=Cursors.Hand;
        outputs.MouseMove+=(_,e)=>HighlightOutput(outputs.IndexFromPoint(e.Location));
        outputs.MouseLeave+=(_,_)=>HighlightOutput(-1);
        outputs.PaintGlass=(g,clip)=>{
            if(surface==null){
                using var fill=new SolidBrush(BackColor);
                g.FillRectangle(fill,clip);
                return;
            }
            var source=clip;
            source.Offset(layout.Left+outputs.Left,layout.Top+outputs.Top);
            g.DrawImage(surface,clip,source,GraphicsUnit.Pixel);
        };
        outputs.DrawItem+=(_,e)=>{
            if(e.Index<0)return;
            bool active=(e.State&DrawItemState.Selected)!=0;
            var g=e.Graphics;
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int Px(int n)=>D(n);
            var rect=Rectangle.Inflate(e.Bounds,-2,-2);
            using var row=RoundedButton.Rounded(rect,Px(14));
            using var fill=new System.Drawing.Drawing2D.LinearGradientBrush(rect,active?Color.FromArgb(33,80,94):Color.FromArgb(40,62,88),active?Color.FromArgb(37,55,86):Color.FromArgb(33,51,73),0f);
            if(active||e.Index==hoveredOutput)g.FillPath(fill,row);
            string name=((SoundDevice)outputs.Items[e.Index]).Name;
            int split=name.IndexOf(" (",StringComparison.Ordinal);
            string device=split>0 && name.EndsWith(')')?name[(split+2)..^1]:name;
            string kind=device==name?"":name[..split];
            bool headset=SystemAudio.IsHeadset(name);
            var accent=active?Pulso.Mint:Color.FromArgb(157,192,235);
            using var glyph=new Font("Segoe MDL2 Assets",14);
            using var strong=new Font("Segoe UI",10,FontStyle.Bold);
            using var sub=new Font("Segoe UI",9);
            const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g,headset?"\uE7F6":name.Contains("Digital Output")?"\uE7F4":name.Contains("HDMI")?"\uE7F4":"\uE767",glyph,new Rectangle(rect.X,rect.Y,Px(48),rect.Height),accent,flags|TextFormatFlags.HorizontalCenter);
            var label=new Rectangle(rect.Left+Px(49),rect.Top,rect.Width-Px(91),rect.Height);
            if(kind.Length>0){
                label.Y+=Px(3);label.Height=Px(22);
                TextRenderer.DrawText(g,kind,sub,new Rectangle(label.X,label.Bottom,label.Width,Px(18)),Color.FromArgb(176,199,220),flags);
            }
            TextRenderer.DrawText(g,device,strong,label,ForeColor,flags);
            if(active)TextRenderer.DrawText(g,"\uE73E",glyph,new Rectangle(rect.Right-Px(40),rect.Y,Px(35),rect.Height),accent,flags|TextFormatFlags.HorizontalCenter);
            e.DrawFocusRectangle();
        };

        RefreshSound(true);
        int visible=Math.Clamp(outputs.Items.Count,1,7);
        ClientSize=new Size(D(420),D(208)+visible*D(52));
        SizeChanged+=(_,_)=>{
            using var frame=RoundedButton.Rounded(ClientRectangle,D(20));
            var old=Region;Region=new Region(frame);old?.Dispose();
        };
        using var initial=RoundedButton.Rounded(ClientRectangle,D(20));
        Region=new Region(initial);
    }
    void HighlightOutput(int index){
        if(index==hoveredOutput)return;
        int previous=hoveredOutput;
        hoveredOutput=index;
        if(previous>=0&&previous<outputs.Items.Count)outputs.Invalidate(outputs.GetItemRectangle(previous));
        if(index>=0&&index<outputs.Items.Count)outputs.Invalidate(outputs.GetItemRectangle(index));
    }
    internal void SetGlass(int style,double transparency){
        finish=style;
        surface=MenuSurface.Create(Bounds,BackColor,style,transparency);
        layout.BackgroundImageLayout=ImageLayout.None;
        layout.BackgroundImage=surface;
        outputs.Invalidate();
        Disposed+=(_,_)=>surface?.Dispose();
    }
    internal void PrepareOpening(){
        if(!SystemInformation.IsMenuAnimationEnabled)return;
        openedAt=System.Diagnostics.Stopwatch.GetTimestamp();
        Opacity=targetOpacity*.76;
    }
    void Change(Action action){
        try{action();notice.Text="";changed();}
        catch(COMException){notice.Text="O Windows não aplicou a alteração.";notice.ForeColor=Color.Salmon;}
        RefreshSound(false);
    }
    void RefreshSound(bool loadDevices){
        syncing=true;
        try{
            var state=audio.Read();
            slider.Enabled=mute.Enabled=state.Device!=null;
            slider.Value=state.Volume;percent.Text=state.Volume+"%";mute.Text=state.Muted?"\uE74F":"\uE767";
            mute.AccessibleName=state.Muted?"Ativar som":"Silenciar";
            if(loadDevices || state.Device!=null && !outputs.Items.Cast<SoundDevice>().Any(d=>d.Id==state.Device)){
                try{
                    var devices=audio.Outputs();
                    outputs.BeginUpdate();
                    try{outputs.Items.Clear();outputs.Items.AddRange(devices.ToArray());hoveredOutput=-1;}
                    finally{outputs.EndUpdate();}
                }
                catch(COMException){notice.Text="Não foi possível listar as saídas.";}
            }
            if(outputs.SelectedItem is SoundDevice selected&&selected.Id==state.Device)return;
            outputs.SelectedIndex=-1;
            for(int i=0;i<outputs.Items.Count;i++){
                if(((SoundDevice)outputs.Items[i]).Id!=state.Device)continue;
                outputs.SelectedIndex=i;break;
            }
        }finally{syncing=false;}
    }
}

internal sealed class SoundOutputList : ListBox {
    internal Action<Graphics,Rectangle>? PaintGlass;

    public SoundOutputList(){
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        SelectedIndexChanged+=(_,_)=>Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e){
        if(PaintGlass is {} paint)paint(e.Graphics,e.ClipRectangle);
        else base.OnPaintBackground(e);
    }

    protected override void OnPaint(PaintEventArgs e){
        for(int i=TopIndex;i>=0&&i<Items.Count;i++){
            var bounds=GetItemRectangle(i);
            if(bounds.Top>=e.ClipRectangle.Bottom)break;
            if(!bounds.IntersectsWith(e.ClipRectangle))continue;
            var state=GetSelected(i)?DrawItemState.Selected:DrawItemState.None;
            if(Focused&&ShowFocusCues&&i==SelectedIndex)state|=DrawItemState.Focus;
            base.OnDrawItem(new DrawItemEventArgs(e.Graphics,Font,bounds,i,state,ForeColor,BackColor));
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e){
        // Native selection messages can request an immediate, unbuffered repaint.
        Invalidate(e.Bounds);
    }

    protected override void WndProc(ref Message message){
        const int verticalScroll=0x115,updateUiState=0x128,mouseWheel=0x20A;
        base.WndProc(ref message);
        if(message.Msg is verticalScroll or updateUiState or mouseWheel)Invalidate();
    }
}

internal struct VolumeWheel {
    int remainder;
    internal int Consume(int delta){
        remainder+=delta;
        int unit=SystemInformation.MouseWheelScrollDelta;
        int steps=remainder/unit;
        remainder%=unit;
        return 2*steps;
    }
}

internal sealed class VolumeSlider : Control {
    float level;
    float? shown;
    internal void EaseVolume(){
        float old=shown??value;
        float next=Capture||Math.Abs(old-value)<.5f||!SystemInformation.IsMenuAnimationEnabled?value:old+(value-old)*.5f;
        shown=next;if(old!=next)Invalidate();
    }
    internal void UpdateMeter(float peak){float next=Math.Max(peak,level*.77f);if(next<.002f)next=0;if(next==level)return;level=next;Invalidate();}
    int value;
    internal int Minimum=0, Maximum=100;
    internal bool WheelEnabled;
    VolumeWheel wheel;
    protected override void OnMouseWheel(MouseEventArgs e){
        if(!WheelEnabled){base.OnMouseWheel(e);return;}
        SetVolume(value+wheel.Consume(e.Delta));
        if(e is HandledMouseEventArgs handled)handled.Handled=true;
    }
    internal Color RailColor=Color.FromArgb(54,75,99), AccentColor=Pulso.Cyan;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int Value{
        get=>value;
        set{int v=Math.Clamp(value,Minimum,Maximum);if(v==this.value)return;this.value=v;Invalidate();}
    }
    public event EventHandler? Scroll;
    public VolumeSlider(){
        TabStop=true;
        AccessibleRole=AccessibleRole.Slider;
        Cursor=Cursors.Hand;
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.Selectable,true);
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var track=new Rectangle(10,Height/2-6,Math.Max(1,Width-20),12);
        using var rail=RoundedButton.Rounded(track,6);
        using var background=new SolidBrush(RailColor);
        using var accent=new SolidBrush(Enabled?AccentColor:Color.FromArgb(123,141,161));
        e.Graphics.FillPath(background,rail);
        int end=track.Left+(int)Math.Round(track.Width*((Capture?value:shown??value)-Minimum)/Math.Max(1,Maximum-Minimum));
        var state=e.Graphics.Save();
        e.Graphics.SetClip(rail);
        using var gradient=new System.Drawing.Drawing2D.LinearGradientBrush(track,Pulso.Cyan,Pulso.Mint,0f);
        e.Graphics.FillRectangle(gradient,track.Left,track.Top,end-track.Left,track.Height);
        e.Graphics.Restore(state);
        e.Graphics.FillEllipse(Brushes.White,end-8,Height/2-8,16,16);
        if(level>0){
            using var signal=new Pen(Color.FromArgb(126,241,209),3){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
            e.Graphics.DrawLine(signal,track.Left,track.Bottom+8,track.Left+track.Width*MathF.Sqrt(level),track.Bottom+8);
        }
        if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,new Rectangle(1,1,Width-2,Height-2));
    }
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left)return;
        Focus();Capture=true;SetFromPointer(e.X);
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(Capture&&e.Button==MouseButtons.Left)SetFromPointer(e.X);
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        if(e.Button==MouseButtons.Left)Capture=false;
    }
    protected override bool IsInputKey(Keys keyData)=>keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e){
        base.OnKeyDown(e);
        int next=e.KeyCode switch{
            Keys.Left or Keys.Down=>value-1,Keys.Right or Keys.Up=>value+1,
            Keys.Home=>Minimum,Keys.End=>Maximum,_=>value
        };
        SetVolume(next);
    }
    void SetFromPointer(int x)=>SetVolume((int)Math.Round(Minimum+(double)(Maximum-Minimum)*(x-10)/Math.Max(1,Width-20)));
    void SetVolume(int next){
        next=Math.Clamp(next,Minimum,Maximum);
        if(next==value)return;
        Value=next;Scroll?.Invoke(this,EventArgs.Empty);
    }
}
internal sealed class VolumeStrip : TableLayoutPanel {
    internal static readonly Color Fill=Color.FromArgb(29,47,69);
    public VolumeStrip(){
        BackColor=Fill;
        Padding=new Padding(6,0,4,0);
    }
    protected override void OnSizeChanged(EventArgs e){
        base.OnSizeChanged(e);
        if(ClientSize.Width<2||ClientSize.Height<2)return;
        using var shape=RoundedButton.Rounded(ClientRectangle,ClientSize.Height/2);
        var previous=Region;
        Region=new Region(shape);
        previous?.Dispose();
    }
}
