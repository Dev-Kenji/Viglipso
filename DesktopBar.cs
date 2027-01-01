using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Timer=System.Windows.Forms.Timer;

internal sealed partial class DesktopBar : Form {
    record Hit(RectangleF Area,string Hint,Action? Action,bool IsShortcut=false,bool IsMedia=false,bool IsSound=false,string? Sensor=null);
    record Card(string Key,float Width,Shortcut[] Items,Reading? Reading);
    readonly EventWaitHandle configureEvent;
    readonly Sampler sampler=new();
    readonly Spotify spotify=new();
    readonly SystemAudio audio=new();
    VolumeWheel soundWheel;
    SoundPanel? soundPanel;
    SoundState sound=new(0,false,null);
    readonly Timer samples=new(){Interval=1000}, motion=new(){Interval=110}, pointerWatch=new(){Interval=80}, shortcutMotion=new(){Interval=16};
    readonly Dictionary<string,float> shortcutLift=[];
    string activeShortcut="";
    long lastShortcutFrame;
    readonly ToolTip tips=new(){InitialDelay=380,ReshowDelay=90};
    readonly NotifyIcon tray;
    readonly ContextMenuStrip menu=new();
    readonly Dictionary<string,Bitmap?> icons=new(StringComparer.OrdinalIgnoreCase);
    readonly List<Hit> hits=[];
    readonly ShadowCache shadows=new();
    readonly Layer layer=new();
    readonly Font bold=new("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font body=new("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font small=new("Segoe UI",11,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font coverTitle=new("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel);
    Dictionary<string,Reading> values=[];
    readonly Dictionary<string,Queue<int>> usageHistory=new(){{"CPU",new(40)},{"GPU",new(40)}};
    void RememberUsage(){
        foreach(var (name,history) in usageHistory){
            if(!current.Visiveis[name] || !values.TryGetValue(name,out var reading)
                || reading.Text.Length==0 || !int.TryParse(reading.Text[0].AsSpan().TrimEnd('%'),out int n)){
                history.Clear();continue;
            }
            if(history.Count==40)history.Dequeue();
            history.Enqueue(Math.Clamp(n,0,100));
        }
    }
    Settings saved,current;
    readonly Queue<string> mediaCommands=new();
    bool reading,mediaBusy,cover,initialPosition=true;
    string hovered="",pressed="";
    long hoverStart,coverStart,coverExit;
    readonly float[] peaks=new float[8];
    float ratio=1;
    DateTime nextMedia=DateTime.MinValue;
    SettingsForm? settingsWindow;
    static readonly Color blue=ColorTranslator.FromHtml("#319BFF"),
      green=ColorTranslator.FromHtml("#A9DFC8"), orange=ColorTranslator.FromHtml("#FFAA52"),
      violet=ColorTranslator.FromHtml("#B5AFFA"), pale=ColorTranslator.FromHtml("#9DD6F6");
    public DesktopBar(Settings config,EventWaitHandle signal){
        configureEvent=signal;
        spotify.PlaybackChanged+=()=>{
            if(!IsHandleCreated||IsDisposed)return;
            try{BeginInvoke((Action)(()=>{
                if(IsDisposed)return;
                if(spotify.UpdatePlayback()){if(spotify.State.Playing)audio.FindSpotify();UpdateMotion();Render();}
                nextMedia=DateTime.MinValue;
                if(current?.Visiveis["Spotify"]==true&&!mediaBusy)_=RefreshMedia();
            }));}catch(InvalidOperationException) when(IsDisposed||Disposing||!IsHandleCreated){}
        };
        saved=config.Clone();current=config;
        Text="Viglipso";FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;Location=new Point(-32000,-32000);Size=new Size(1,1);
        menu.Items.Add("Personalizar painéis",null,(_,_)=>Configure());
        menu.Items.Add("Fechar painel",null,(_,_)=>Close());menu.Closed+=(_,_)=>ReleaseFocus();
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;
        tray=new NotifyIcon{Icon=Icon,Text="Viglipso",ContextMenuStrip=menu,Visible=true};
        tray.DoubleClick+=(_,_)=>Configure();
        MouseWheel+=AdjustSound;
        MouseMove+=(_,e)=>MovePointer(e.Location);
        MouseLeave+=(_,_)=>{if(!Capture)MovePointer(new Point(-1,-1));};
        MouseDown+=(_,e)=>{if(e.Button!=MouseButtons.Left)return;pressed=At(e.Location)?.Hint??"";Capture=pressed.Length>0;Render();};
        MouseUp+=(_,e)=>{
            if(e.Button==MouseButtons.Right){menu.Show(Cursor.Position);return;}
            if(e.Button!=MouseButtons.Left)return;
            var target=At(e.Location);
            var activates=target?.Hint==pressed;
            pressed="";Capture=false;Render();
            var openGames=games;
            if(quotaOpen&&target?.Action!=(Action)ToggleQuotas)ToggleQuotas();
            if(activates)target?.Action?.Invoke();
            // Clique em outra parte da barra: a biblioteca de jogos fecha depois de o clique valer.
            if(openGames!=null&&games==openGames)openGames.Close();
        };
        Shown+=(_,_)=>{Render();samples.Start();pointerWatch.Start();PinToDesktop();_=Sample();};
        quotaTimer.Tick+=(_,_)=>AnimateQuotas();
        pointerWatch.Tick+=(_,_)=>{
            var point=Cursor.Position;
            if(quotaOpen&&!Capture&&MouseButtons==MouseButtons.Left&&WindowFromPoint(point)!=Handle)ToggleQuotas();
            if(WindowFromPoint(point)==Handle)MovePointer(PointToClient(point));
            else if((hovered.Length!=0||cover)&&!Capture)MovePointer(new Point(-1,-1));
        };
        samples.Tick+=(_,_)=>{ScanGames();if(quotaOpen&&Environment.TickCount64-quotaChecked>60000)RefreshQuotas();WeatherTick();if(configureEvent.WaitOne(0))Configure();if(current.Visiveis["Som"])sound=audio.Read();_=Sample();};
        sensorTimer.Tick+=(_,_)=>AnimateSensor();
        shortcutMotion.Tick+=(_,_)=>AnimateShortcuts();
        motion.Tick+=(_,_)=>{
            if(IsDisposed)return;
            if(hoverStart!=0&&!cover&&spotify.State.Ready&&Stopwatch.GetElapsedTime(hoverStart).TotalMilliseconds>=200)
            {
                ShowAlbum();
            }
            Array.Copy(peaks,1,peaks,0,peaks.Length-1);
            peaks[^1]=spotify.State.Playing?audio.SpotifyPeak():0;
            RenderPeaks();UpdateMotion();
        };
    }
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point point);
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {
        get{
            var p=base.CreateParams;
            p.ExStyle|=0x00080000|0x08000000|0x00000080;
            return p;
        }
    }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint hwnd,int command);
    static void PresentSettings(SettingsForm window){
        if(window.WindowState==FormWindowState.Minimized)window.WindowState=FormWindowState.Normal;
        window.Show();
        // Windows can suppress the first show when the panel starts hidden.
        if(!IsWindowVisible(window.Handle))ShowWindow(window.Handle,9);
        window.BringToFront();
        window.Activate();
    }
    public void Configure(){
        if(settingsWindow is {IsDisposed:false} window){
            PresentSettings(window);return;
        }
        var dialog=new SettingsForm(saved,Apply,s=>{
            Store.Save(s);saved=s;Apply(s);
        });
        settingsWindow=dialog;
        dialog.FormClosed+=(_,_)=>{
            settingsWindow=null;
            if(!dialog.Saved && !IsDisposed)Apply(saved);
            dialog.Dispose();ReleaseFocus();
        };
        PresentSettings(dialog);
    }
    void Apply(Settings config){
        current=config.Clone();current.Normalize();if(IsHandleCreated)PinToDesktop();
        games?.Close();
        soundPanel?.Close();
        var paths=current.Atalhos.Select(s=>s.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var path in icons.Keys.Where(p=>!paths.Contains(p)).ToArray()){icons[path]?.Dispose();icons.Remove(path);}
        if(!current.Visiveis["Spotify"]){cover=false;hoverStart=coverExit=0;}
        UpdateMotion();Render();
    }
    async Task Sample(){
        if(reading||IsDisposed)return;
        reading=true;
        try{
            var visible=current.Visiveis;
            var result=await Task.Run(()=>sampler.Read(visible));
            if(!IsDisposed){values=result;if(current.GraficosAoPassar)RememberUsage();else foreach(var q in usageHistory.Values)q.Clear();Render();}
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Net.NetworkInformation.NetworkInformationException){}
        finally{reading=false;}
        if(!IsDisposed && current.Visiveis["Spotify"] && DateTime.UtcNow>=nextMedia && !mediaBusy)await RefreshMedia();
    }
    bool startingPlayback,transportBusy;
    async Task SendMedia(string action){
        mediaCommands.Enqueue(action);
        if(transportBusy)return;
        transportBusy=true;
        try{
            while(!IsDisposed && mediaCommands.TryDequeue(out var command)){
                if(command!="Reproduzir ou pausar"){
                    if(!await spotify.Command(command) && !IsDisposed)
                        tips.Show("O Spotify não confirmou a troca de faixa.",this,PointToClient(Cursor.Position),1800);
                    nextMedia=DateTime.MinValue;
                    continue;
                }
                spotify.UpdatePlayback();
                bool play=!spotify.State.Playing;
                startingPlayback=play;
                if(!spotify.State.Ready)Render();
                bool sent=await spotify.Command(command,play);
                if(IsDisposed)return;
                async Task<bool> Confirm(int attempts){
                    for(int i=0;i<attempts && !IsDisposed;i++){
                        if(spotify.ConfirmPlayback(play))return true;
                        await Task.Delay(i<3?25:65);
                    }
                    return !IsDisposed && spotify.ConfirmPlayback(play);
                }
                if(!await Confirm(sent?11:2) && !IsDisposed){
                    await SpotifyLibrary.Transport(play);
                    if(IsDisposed)return;
                    nextMedia=DateTime.MinValue;
                    if(!mediaBusy && !spotify.HasSession)_=RefreshMedia();
                    if(!await Confirm(18) && !IsDisposed)
                        tips.Show("O Spotify não confirmou o comando. Confira a fila e a saída de áudio.",this,PointToClient(Cursor.Position)+new Size(0,22),3000);
                }
                if(IsDisposed)return;
                startingPlayback=false;
                if(spotify.State.Playing)audio.FindSpotify();
                UpdateMotion();Render();
            }
        }catch(Exception ex) when(ex is NullReferenceException or COMException or InvalidOperationException or ArgumentException){
            mediaCommands.Clear();LogMediaError(ex);
        }finally{
            transportBusy=startingPlayback=false;
            nextMedia=DateTime.MinValue;
        }
    }
    async Task RefreshMedia(string? action=null){
        if(action!=null){await SendMedia(action);return;}
        if(mediaBusy)return;
        mediaBusy=true;
        var before=spotify.State;
        var previousCover=spotify.Cover;
        nextMedia=DateTime.UtcNow.AddSeconds(spotify.HasSession && spotify.Cover!=null ? 5 : 2);
        try{
            await spotify.Refresh();
            if(!IsDisposed && spotify.State.Playing)audio.FindSpotify();
        }catch(Exception ex) when(ex is NullReferenceException or COMException or InvalidOperationException or ArgumentException){
            LogMediaError(ex);
        }finally{mediaBusy=false;}
        if(!IsDisposed&&previousCover!=spotify.Cover&&spotify.Cover!=null)StartMediaEffect(ref artStart);
        if(!IsDisposed && (before!=spotify.State || previousCover!=spotify.Cover)){UpdateMotion();Render();}
    }
    static void LogMediaError(Exception ex){Support.Record(Support.Area.Spotify,ex);
        try{File.WriteAllText(Path.Combine(Store.DirectoryPath,"Spotify-erro.log"),DateTime.Now+Environment.NewLine+ex);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
    }
    void UpdateMotion(){

        bool active=current.Visiveis["Spotify"] &&
            (spotify.State.Playing || (hoverStart!=0&&!cover&&spotify.State.Ready));
        if(active&&!motion.Enabled)motion.Start();
        if(!active&&motion.Enabled)motion.Stop();
    }
    Hit? At(Point location)=>hits.LastOrDefault(hit=>hit.Area.Contains(location.X/ratio,location.Y/ratio));
    void AdjustSound(object? sender,MouseEventArgs e){
        if(SeekFromCover(e))return;
        if(AdjustSpotify(e))return;
        if(At(e.Location)?.IsSound!=true)return;
        if(e is HandledMouseEventArgs handled)handled.Handled=true;
        int change=soundWheel.Consume(e.Delta);
        if(change==0)return;
        sound=audio.Read();
        if(sound.Device!=null){
            try{audio.SetVolume(sound.Volume+change);}
            catch(COMException){/* A saída pode ter sido desconectada. */}
            sound=audio.Read();
        }
        Render();
    }
    void MovePointer(Point location){
        var hit=At(location);
        TrackSensor(hit?.Sensor);
        if(hit?.IsSound!=true)soundWheel=default;
        var text=hit?.Hint??"";
        SetActiveShortcut(hit?.IsShortcut==true?text:"");
        Cursor=hit?.Action!=null?Cursors.Hand:Cursors.Default;
        bool insideMedia=hit?.IsMedia==true;
        bool previewClosed=false;
        if(insideMedia)coverExit=0;
        else if(cover){
            if(coverExit==0)coverExit=Stopwatch.GetTimestamp();
            if(Stopwatch.GetElapsedTime(coverExit).TotalMilliseconds>=160){
                cover=false;
                coverExit=0;
                previewClosed=true;
            }
        }
        if(!previewClosed && text==hovered && insideMedia==(hoverStart!=0))return;

        tips.Hide(this);
        hovered=text;
        if(!insideMedia)hoverStart=0;
        else if(hoverStart==0)hoverStart=Stopwatch.GetTimestamp();

        if(hit!=null && hit.Sensor==null && text.Length>0 && text!="Spotify" && text!="CPU" && text!="GPU" && !hit.IsShortcut && (!hit.IsMedia || !cover)){
            var offset=new Point((int)(hit.Area.Left*ratio),(int)((hit.Area.Bottom+5)*ratio));
            tips.Show(text,this,offset,3000);
        }
        UpdateMotion();Render();
    }
    void SetActiveShortcut(string name){
        if(activeShortcut==name)return;
        activeShortcut=name;
        if(!SystemInformation.IsMenuAnimationEnabled){
            shortcutLift.Clear();
            if(name.Length!=0)shortcutLift[name]=1;
            return;
        }
        if(name.Length!=0)shortcutLift.TryAdd(name,0);
        if(shortcutLift.Count!=0&&!shortcutMotion.Enabled){
            lastShortcutFrame=Stopwatch.GetTimestamp();
            shortcutMotion.Start();
        }
    }

    void AnimateShortcuts(){
        long timestamp=Stopwatch.GetTimestamp();
        float elapsed=(float)Stopwatch.GetElapsedTime(lastShortcutFrame,timestamp).TotalMilliseconds;
        lastShortcutFrame=timestamp;
        bool moving=false;
        foreach(string name in shortcutLift.Keys.ToArray()){
            float target=name==activeShortcut?1:0;
            float remaining=target-shortcutLift[name];
            float position=shortcutLift[name]+remaining*(1-MathF.Exp(-elapsed/(target==1?28:37)));
            if(Math.Abs(target-position)<.025f){
                if(target==0)shortcutLift.Remove(name);
                else shortcutLift[name]=1;
            }else{
                shortcutLift[name]=position;
                moving=true;
            }
        }
        Render();
        if(!moving&&MediaProgress(artStart)>=1&&(!cover||CoverProgress()>=1))shortcutMotion.Stop();
    }
    void ShowAlbum(){
        if(cover)return;
        cover=true;coverExit=0;tips.Hide(this);
        coverStart=Stopwatch.GetTimestamp();
        if(SystemInformation.IsMenuAnimationEnabled&&!shortcutMotion.Enabled){
            lastShortcutFrame=coverStart;
            shortcutMotion.Start();
        }
        Render();
    }
    float CoverProgress(){
        if(!SystemInformation.IsMenuAnimationEnabled)return 1;
        float t=Math.Clamp((float)Stopwatch.GetElapsedTime(coverStart).TotalMilliseconds/160,0,1);
        return 1-MathF.Pow(1-t,3);
    }
    static GraphicsPath Rounded(RectangleF r,float radius){
        var path=new GraphicsPath();
        float size=Math.Min(radius*2,Math.Min(r.Width,r.Height));
        path.AddArc(r.Left,r.Top,size,size,180,90);path.AddArc(r.Right-size,r.Top,size,size,270,90);
        path.AddArc(r.Right-size,r.Bottom-size,size,size,0,90);path.AddArc(r.Left,r.Bottom-size,size,size,90,90);
        path.CloseFigure();return path;
    }
    static Color Alpha(Color color,int alpha)=>Color.FromArgb(Math.Clamp(alpha,0,255),color);
    static void Fill(Graphics g,RectangleF rect,float radius,Color ink){
        using var path=Rounded(rect,radius);using var brush=new SolidBrush(ink);g.FillPath(brush,path);
    }
    static void Stroke(Graphics g,RectangleF rect,float radius,Color ink){
        using var path=Rounded(rect,radius);using var pen=new Pen(ink);g.DrawPath(pen,path);
    }
    static readonly StringFormat left=new(StringFormat.GenericTypographic){Alignment=StringAlignment.Near,LineAlignment=StringAlignment.Center,
        Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap};
    static readonly StringFormat center=new(left){Alignment=StringAlignment.Center};
    static readonly StringFormat right=new(left){Alignment=StringAlignment.Far};
    static void DrawText(Graphics g,string text,Font font,Color color,RectangleF rect,bool centered=false,bool rightAligned=false){
        // Compensate for the font baseline so the visible glyphs are centered in the pill.
        rect.Offset(0,-2);
        using var brush=new SolidBrush(color);g.DrawString(text,font,brush,rect,rightAligned?right:centered?center:left);
    }
    internal static Color Legible(Color bg,Color preferred){
        if(bg.GetBrightness()>.68f)return preferred.GetBrightness()<.4f?preferred:Color.FromArgb(19,33,49);
        return preferred.GetBrightness()<.4f?Color.FromArgb(240,245,252):preferred;
    }
    static Color SafeColor(string hex,Color fallback){
        try{return ColorTranslator.FromHtml(hex);}catch(ArgumentException){return fallback;}
    }
    const float SpotifyArtworkGap=5;
    bool IsPulso(string key)=>Pulso.Active(current,current.Overrides.GetValueOrDefault(key));
    List<Card> Cards(){
        var cards=new List<Card>();
        foreach(string id in current.Ordem){
            if(!current.Visiveis[id])continue;
            if(id=="Jogos"){
                cards.Add(new(id,110,[],null));
            }else if(id=="Spotify"){
                // Tamanho normal parado; tocando cresce para um valor fixo, igual em todas as músicas.
                cards.Add(new(id,ExpandedPlayer?277:256,[],null));
            }
            else if(id=="Clima")cards.Add(new(id,171,[],null));
            else if(id=="Som")cards.Add(new(id,98,[],null));
            else{
                var data=values.GetValueOrDefault(id);
                if(id=="Bateria" && data?.Devices is not {Length:>0})data=LocalBatteries.Pending;
                float width=SensorWidth(id)>0 ? 42+(id==expandedSensor?sensorExtra:0) : id switch{"Rede"=>205,
                    "Codex"=>162,"Bateria"=>12+76*data!.Devices!.Length+(HasPods(data.Devices)?36:0),_=>140};
                cards.Add(new(id,width,[],data));
            }
        }
        return cards;
    }
    void Render(){
        if(IsDisposed||!IsHandleCreated)return;
        var list=Cards();
        var area=(Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==current.Monitor)??Screen.PrimaryScreen!).WorkingArea;
        float dpi=DeviceDpi/96f;
        const float height=42;
        float pad=Math.Max(28,(float)(current.Alcance+Math.Max(Math.Abs(current.SombraHorizontal),Math.Abs(current.Distancia))+3));
        float total=(float)(list.Sum(c=>c.Width)+Math.Max(0,list.Count-1)*current.Espaco);
        float extra=list.Any(c=>c.Key==expandedSensor)?sensorExtra:0;
        float compact=total-extra;
        float reserve=Math.Max(0,list.Select(c=>SensorWidth(c.Key)).DefaultIfEmpty().Max()-42);
        ratio=Math.Min((float)current.Tamanho*dpi,area.Width/Math.Max(1,compact+reserve+2*pad));
        if(ratio<=0)return;
        quotaAnchor=RectangleF.Empty;
        float hoverHeight=Math.Max(cover?126:0,quotaOpen||quotaProgress>0?QuotaHeight+8:0);
        int width=Math.Max(1,(int)Math.Ceiling((total+2*pad)*ratio));
        int layerHeight=Math.Max(1,(int)Math.Ceiling((height+2*pad+hoverHeight)*ratio));
        // Reserve room to the right so expanding a sensor never moves its icon.
        int restingWidth=(int)Math.Ceiling((compact+2*pad)*ratio);
        int maxWidth=(int)Math.Ceiling((compact+reserve+2*pad)*ratio);
        var x=current.Posicao switch{"Esquerda"=>area.Left-18*ratio,"Direita"=>area.Right-maxWidth+18*ratio,_=>area.Left+(area.Width-restingWidth)/2f};
        x+=(float)current.Deslocamento*dpi;
        x=Math.Clamp(x,area.Left-24*ratio,Math.Max(area.Left-24*ratio,area.Right-maxWidth+24*ratio));
        int top=area.Top+(int)Math.Round(current.Topo*dpi-pad*ratio);
        using(var g=layer.Begin(width,layerHeight)){    
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(ratio,ratio);
            hits.Clear();waveBox=RectangleF.Empty;marqueeArea=RectangleF.Empty;coverArea=previewCoverArea=previewRailArea=RectangleF.Empty;
            Color fill=SafeColor(current.Fundo,Color.FromArgb(26,42,63)), preferred=SafeColor(current.Texto,Color.WhiteSmoke);
            float leftEdge=pad;
            foreach(var card in list){
                var box=new RectangleF(leftEdge,pad,card.Width,height);
                var look=current.Overrides.GetValueOrDefault(card.Key);
                var background=look==null?fill:SafeColor(look.Color,fill);
                var ink=Legible(background,preferred);
                DrawSurface(g,box,background,current,shadows,look);
                if(card.Key=="Jogos")DrawGamesButton(g,box,ink);
                else if(card.Items.Length>0)DrawShortcuts(g,box,card.Items,ink);
                else if(card.Key=="Spotify")DrawSpotify(g,box,ink);
                else if(card.Key=="Clima")DrawWeather(g,box,ink);
                else if(card.Key=="Som")DrawSound(g,box,ink);
                else if(SensorWidth(card.Key)>0)DrawSensor(g,box,card,ink);
                else DrawReading(g,box,card.Key,card.Reading,ink);
                leftEdge+=card.Width+(float)current.Espaco;
            }
            DrawQuotas(g,width/ratio,fill,Legible(fill,preferred));
        }
        layerPosition=new((int)Math.Round(x),top);

        if(!waveBox.IsEmpty){
            layer.CaptureWave(waveBox,ratio);
            PaintWave();
        }
        StartMarquee();
        layer.Present(Handle,layerPosition.X,top);
        if(initialPosition){Layer.ToBottom(Handle);initialPosition=false;}
    }
    void DrawSurface(Graphics g,RectangleF box,Color fill)=>DrawSurface(g,box,fill,current,shadows);
    internal static void DrawSurface(Graphics g,RectangleF box,Color fill,Settings current,ShadowCache shadows,Finish? look=null){
        shadows.Draw(g,box,current);
        var opacity=look?.Opacity??current.Opacidade;
        if(Pulso.Active(current,look)){
            int alpha=(int)(opacity*255);
            using var shape=Rounded(box,box.Height/2);
            using var gradient=new LinearGradientBrush(box,Color.FromArgb(alpha,11,33,62),Color.FromArgb(alpha,4,17,38),90f);
            g.FillPath(gradient,shape);
            Stroke(g,RectangleF.Inflate(box,-.5f,-.5f),box.Height/2,Color.FromArgb(40,80,107));
            return;
        }
        if(look==null?current.ModoVidro:look.Style!=0){
            DrawGlass(g,box,box.Height/2,fill,(float)opacity,0,look==null?current.Cristal:look.Style==2,current.Reflexo);
            return;
        }
        Fill(g,box,box.Height/2,Alpha(fill,(int)(opacity*255)));
        Stroke(g,RectangleF.Inflate(box,-.5f,-.5f),box.Height/2,Color.FromArgb(75,118,155,196));
    }

    void DrawGlass(Graphics g,RectangleF box,float radius,Color tint,float opacity,int minimumAlpha)=>DrawGlass(g,box,radius,tint,opacity,minimumAlpha,current.Cristal);
    static void DrawGlass(Graphics g,RectangleF box,float radius,Color tint,float opacity,int minimumAlpha,bool crystal,double reflection=100){
        bool light=tint.GetBrightness()>.68f;
        int alpha=Math.Clamp((int)(80+(light?145:125)*opacity),minimumAlpha,225);
        if(crystal)alpha=Math.Max(minimumAlpha,alpha-(light?12:48));
        using var shape=Rounded(box,radius);
        using var body=new LinearGradientBrush(box,Color.Transparent,Color.Transparent,90f){
            InterpolationColors=new ColorBlend{
                Positions=[0f,.27f,.65f,.88f,1f],
                Colors=[
                    Color.FromArgb(alpha-10,Math.Min(255,tint.R+35),Math.Min(255,tint.G+41),Math.Min(255,tint.B+53)),
                    Color.FromArgb(alpha,tint),
                    Color.FromArgb(alpha+12,tint),
                    Color.FromArgb(alpha,tint),
                    Color.FromArgb(alpha-30,Math.Min(255,tint.R+30),Math.Min(255,tint.G+38),Math.Min(255,tint.B+52))
                ]
            }
        };
        g.FillPath(body,shape);

        if(crystal){
            using var sheen=new LinearGradientBrush(box,Color.White,Color.Transparent,90f){
                InterpolationColors=new ColorBlend{
                    Positions=[0f,.07f,.22f,.48f,.76f,.94f,1f],
                    Colors=[Color.FromArgb(92,Color.White),Color.FromArgb(38,Color.White),
                        Color.FromArgb(12,Color.White),Color.Transparent,Color.FromArgb(12,Color.SkyBlue),
                        Color.FromArgb(34,Color.LightSkyBlue),Color.FromArgb(70,Color.White)]
                }
            };
            var blend=sheen.InterpolationColors; blend.Colors=blend.Colors.Select(c=>Alpha(c,(int)(c.A*Math.Clamp(reflection,0,150)/100))).ToArray(); sheen.InterpolationColors=blend; g.FillPath(sheen,shape);
        }
        var rim=RectangleF.Inflate(box,-.65f,-.65f);
        using var rimPath=Rounded(rim,radius-.65f);
        using var edge=new LinearGradientBrush(box,Color.FromArgb(205,235,247,255),Color.FromArgb(145,174,211,242),62f){
            InterpolationColors=new ColorBlend{
                Positions=[0f,.3f,.58f,1f],
                Colors=[Color.FromArgb(210,232,246,255),Color.FromArgb(105,223,240,255),
                    Color.FromArgb(42,161,197,230),Color.FromArgb(165,194,223,249)]
            }
        };
        using var rimPen=new Pen(edge,crystal?.65f:1.15f);
        g.DrawPath(rimPen,rimPath);

        if(crystal)return;
        var inner=RectangleF.Inflate(box,-1.85f,-1.85f);
        using var innerPath=Rounded(inner,radius-1.85f);
        using var bevel=new LinearGradientBrush(box,Color.FromArgb(51,230,247,255),Color.FromArgb(21,129,179,232),90f);
        using var bevelPen=new Pen(bevel,.85f);
        g.DrawPath(bevelPen,innerPath);
    }
    readonly Timer sensorTimer=new(){Interval=16};
    string? expandedSensor,sensorTarget;
    long sensorStart;
    float sensorExtra,sensorFrom;

    float SensorWidth(string key)=>key switch{
        "CPU"=>250+(current.GraficosAoPassar?76:0),
        "GPU"=>254+(current.GraficosAoPassar?76:0),
        "Memoria"=>176,"Disco"=>298,_=>0
    };
    void TrackSensor(string? key){
        if(key==sensorTarget)return;
        sensorTarget=key;
        sensorFrom=sensorExtra;
        sensorStart=Stopwatch.GetTimestamp();
        sensorTimer.Start();
    }
    void AnimateSensor(){
        var elapsed=Stopwatch.GetElapsedTime(sensorStart).TotalMilliseconds;
        if(elapsed<(sensorTarget==null?110:140))return;
        if(sensorTarget!=null)expandedSensor=sensorTarget;
        float target=sensorTarget==null?0:SensorWidth(sensorTarget)-42;
        float t=SystemInformation.IsMenuAnimationEnabled
            ?Math.Clamp((float)((elapsed-(sensorTarget==null?110:140))/220),0,1):1;
        sensorExtra=target+(sensorFrom-target)*MathF.Pow(1-t,3);
        if(t>=1){sensorTimer.Stop();expandedSensor=sensorTarget;}
        Render();
    }
    static int HeatLevel(string key,double? temp,double? secondary){
        static int Level(double? value,int warm,int hot)=>value>=hot?2:value>=warm?1:0;
        return key switch{
            "CPU"=>Math.Max(Level(temp,80,90),Level(secondary,80,90)),
            "GPU"=>Math.Max(Level(temp,75,85),Level(secondary,90,100)),
            "Disco"=>Level(temp,60,70),_=>0
        };
    }
    void DrawSensor(Graphics g,RectangleF box,Card card,Color ink){
        string key=card.Key;
        var data=card.Reading;
        hits.Add(new(box,key,null,Sensor:key));
        int heat=HeatLevel(key,data?.Temperature,data?.Secondary);
        bool light=ink.GetBrightness()<.4f;
        bool pulse=IsPulso(key);
        Color accent=pulse?heat switch{2=>Pulso.Critical,1=>Pulso.Warning,_=>Pulso.Cyan}:heat switch{
            2=>light?Color.DarkRed:Color.FromArgb(255,81,85),
            1=>light?Color.FromArgb(173,72,0):orange,
            _=>key switch{
                "CPU"=>light?Color.DarkBlue:blue,"GPU"=>light?Color.DarkGreen:green,
                "Memoria"=>light?Color.DarkGoldenrod:Color.FromArgb(255,227,88),
                _=>light?Color.Teal:pale
            }
        };
        var state=g.Save();
        if(pulse)Stroke(g,RectangleF.Inflate(box,-.6f,-.6f),21,Alpha(accent,heat>0||box.Width>42?255:106));
        g.TranslateTransform(box.X+21,box.Y+21);
        using var p=new Pen(accent,1.65f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
        if(!pulse && heat>0)g.DrawEllipse(p,-18,-18,36,36);
        switch(key){
            case "CPU":
                g.DrawRectangle(p,-7,-7,14,14);g.DrawRectangle(p,-3,-3,6,6);
                for(int i=-4;i<=4;i+=4){
                    g.DrawLine(p,i,-10,i,-7);g.DrawLine(p,i,7,i,10);
                    g.DrawLine(p,-10,i,-7,i);g.DrawLine(p,7,i,10,i);
                }
                break;
            case "GPU":
                g.DrawRectangle(p,-10,-6,20,12);g.DrawEllipse(p,-7,-3,6,6);
                g.DrawLine(p,3,-2,7,-2);g.DrawLine(p,3,2,7,2);g.DrawLine(p,-6,9,3,9);
                break;
            case "Memoria":
                g.DrawRectangle(p,-10,-6,20,11);
                for(int i=-6;i<=6;i+=4){g.DrawLine(p,i,-2,i,1);g.DrawLine(p,i,5,i,8);}
                break;
            case "Disco":
                g.DrawLines(p,new PointF[]{new(-10,1),new(-7,-7),new(7,-7),new(10,1)});
                g.DrawRectangle(p,-10,1,20,6);g.DrawLine(p,-6,4,-5,4);g.DrawLine(p,-2,4,-1,4);
                break;
        }
        g.Restore(state);
        if(box.Width<=48)return;
        state=g.Save();
        g.SetClip(new RectangleF(box.X+42,box.Y,box.Width-48,box.Height),CombineMode.Intersect);
        float detailWidth=SensorWidth(key)-34-(current.GraficosAoPassar && key is "CPU" or "GPU"?76:0);
        DrawReading(g,new(box.X+34,box.Y,detailWidth,box.Height),key,data,ink,pulse?accent:null);
        g.Restore(state);
    }
    void DrawReading(Graphics g,RectangleF box,string key,Reading? reading,Color ink,Color? sensorColor=null){
        bool light=ink.GetBrightness()<.4f;
        var blue=light?Color.FromArgb(15,76,151):DesktopBar.blue;
        var green=light?Color.FromArgb(9,89,61):DesktopBar.green;
        var pale=light?Color.FromArgb(27,67,100):DesktopBar.pale;
        var orange=light?Color.FromArgb(145,57,5):DesktopBar.orange;
        var violet=light?Color.FromArgb(87,55,166):DesktopBar.violet;
        bool pulse=IsPulso(key);
        if(pulse){
            blue=green=pale=violet=sensorColor??Pulso.Cyan;
            orange=Pulso.Mint;
        }
        var text=reading?.Text??[];
        var area=RectangleF.Inflate(box,-13,-1);
        switch(key){
            case "CPU":
            case "GPU":

                if(current.GraficosAoPassar && usageHistory[key].Count>1){
                    var history=usageHistory[key];
                    var color=key=="CPU"?blue:green;
                    var left=area.Right+6;
                    const float width=65;
                    using var pen=new Pen(color,1.6f){LineJoin=LineJoin.Round};
                    using var grid=new Pen(Color.FromArgb(55,ink));
                    g.DrawLine(grid,left,area.Y+20,left+width,area.Y+20);
                    int index=0;
                    PointF last=default;
                    foreach(int value in history){
                        var point=new PointF(left+index*width/(history.Count-1),area.Y+32-value*.24f);
                        if(index++>0)g.DrawLine(pen,last,point);
                        last=point;
                    }
                    using var dot=new SolidBrush(color);
                    g.FillEllipse(dot,last.X-2,last.Y-2,4,4);

                }
                DrawText(g,key,bold,key=="CPU"?blue:green,new(area.X,area.Y,33,area.Height));
                Write(0,34,37,ink);
                Write(1,74,47,ink);
                using(var divider=new Pen(Color.FromArgb(90,127,166,204)))g.DrawLine(divider,area.X+115,area.Y+14,area.X+115,area.Bottom-14);
                if(text.Length>2){
                    var label=key=="CPU"?"PCH":"HS";
                    DrawText(g,label,bold,orange,new(area.X+122,area.Y,27,area.Height));
                    DrawText(g,text[2][(label.Length+1)..],bold,ink,new(area.Right-47,area.Y,47,area.Height),rightAligned:true);
                }
                return;
            case "Memoria":
                Ring(g,new(area.X,area.Y+8,24,24),reading?.Ring,pulse?green:light?Color.DarkGoldenrod:Color.Yellow,null,ink);
                Write(0,32,39,ink);Write(1,73,58,light?pale:Color.FromArgb(200,212,228),body);
                return;
            case "Disco":
                Ring(g,new(area.X,area.Y+7,26,26),reading?.Ring,blue,"C:\\",ink);
                Write(0,33,52,ink);Write(1,85,74,pale);Write(2,160,77,pale);
                return;
            case "Rede":
                Write(0,0,88,ink);Write(1,94,86,ink);return;
            case "Codex":
                if(pulse)Pulso.Mark(g,new(area.X,area.Y+12,26,16));
                else Ring(g,new(area.X,area.Y+7,26,26),reading?.Ring,violet,"C",ink);
                quotaAnchor=box;
                Write(0,34,102,ink);
                using(var pen=new Pen(ink,1.6f)){
                    float cy=box.Top+21, cx=box.Right-10, sign=quotaOpen?-1:1;
                    g.DrawLines(pen,new PointF[]{new(cx-4,cy-2*sign),new(cx,cy+2*sign),new(cx+4,cy-2*sign)});
                }
                hits.Add(new(box,(text.Length>1?text[1]:"Aguardando dados da cota de 5h do Codex.")+" Clique para ver os limites do T3 Code.",ToggleQuotas));return;
            case "Bateria":
                if(reading?.Devices is {} devices)DrawBatteries(g,box,devices,ink);
                return;
        }
        void Write(int index,float offset,float width,Color color,Font? font=null){
            var value=index<text.Length?text[index]:"—";
            if(key is "Rede" or "Disco" && value.Length>1 && "↓↑LG".Contains(value[0])){
                DrawText(g,value[..1],bold,key=="Rede"?blue:pale,new(area.X+offset,area.Y,11,area.Height));
                DrawText(g,value[2..],font??bold,ink,new(area.X+offset+12,area.Y,width-12,area.Height));
            }else DrawText(g,value,font??bold,color,new(area.X+offset,area.Y,width,area.Height));
        }
    }
    void Ring(Graphics g,RectangleF area,int? pct,Color accent,string? label,Color text){
        using var track=new Pen(Color.FromArgb(105,127,166,204),2);
        g.DrawEllipse(track,area);
        if(pct is >0){
            using var stroke=new Pen(accent,2.2f){StartCap=LineCap.Round,EndCap=LineCap.Round};
            g.DrawArc(stroke,area,-90,Math.Min(100,pct.Value)*3.6f);
        }
        if(label!=null){DrawText(g,label,small,text,area,true);return;}
        var chip=new RectangleF(area.X+6,area.Y+8,12,7);
        using var pin=new Pen(text,1);
        g.DrawRectangle(pin,chip.X,chip.Y,chip.Width,chip.Height);
        g.DrawLine(pin,chip.X+3,chip.Y+3,chip.Right-3,chip.Y+3);
        for(int i=0;i<4;i++)g.DrawLine(pin,chip.X+2+i*2.5f,chip.Bottom,chip.X+2+i*2.5f,chip.Bottom+2);
    }
    void DrawShortcuts(Graphics g,RectangleF box,IReadOnlyList<Shortcut> entries,Color ink){
        for(int i=0;i<entries.Count;i++){
            var item=entries[i];var hit=new RectangleF(box.X+6+i*38,box.Y+4,38,34);
            hits.Add(new(hit,item.Name,()=>Launch(item.File),true));
            bool down=pressed==item.Name;
            float lift=down?0:shortcutLift.GetValueOrDefault(item.Name);
            float size=down?24:28+6*lift;
            var rect=new RectangleF(hit.X+(hit.Width-size)/2,hit.Y+(hit.Height-size)/2+(down?1.5f:-1.8f*lift),size,size);
            if(lift>.01f){
                var glowBounds=RectangleF.Inflate(rect,3.5f,3.5f);
                using var outline=Rounded(glowBounds,11);
                using var glow=new PathGradientBrush(outline){
                    CenterColor=Color.FromArgb((int)(160*lift),171,214,255),
                    SurroundColors=[Color.FromArgb(0,184,220,255)],
                    Blend=new Blend{Positions=[0f,.38f,.75f,1f],Factors=[0f,.7f,.96f,1f]}
                };
                g.FillPath(glow,outline);
            }
            var icon=LoadIcon(item.File);
            if(icon!=null){
                if(lift>.01f){
                    using var light=new ImageAttributes();
                    light.SetColorMatrix(new ColorMatrix{Matrix00=1.13f,Matrix11=1.13f,Matrix22=1.13f});
                    g.DrawImage(icon,[rect.Location,new PointF(rect.Right,rect.Top),new PointF(rect.Left,rect.Bottom)],
                        new RectangleF(0,0,icon.Width,icon.Height),GraphicsUnit.Pixel,light);
                }else g.DrawImage(icon,rect);
            }
            else DrawText(g,item.Name[..1],bold,ink,rect,true);
        }
    }
    static Bitmap? ReadLargeIcon(string path){
        using var file=File.OpenRead(path);
        using var reader=new BinaryReader(file);
        if(reader.ReadUInt32()!=65536)return null;
        int count=reader.ReadUInt16();
        for(int i=0;i<count && file.Length>=22+16*i;i++){
            file.Position=6+16*i;
            if(reader.ReadUInt16()!=0)continue;
            file.Position+=6;
            uint length=reader.ReadUInt32(), offset=reader.ReadUInt32();
            if(length<24 || length>4194304 || (long)offset+length>file.Length)continue;
            file.Position=offset;
            if(reader.ReadUInt32()!=0x474e5089)continue;
            file.Position=offset;
            using var png=new MemoryStream(reader.ReadBytes((int)length));
            using var image=new Bitmap(png);
            return new Bitmap(image);
        }
        return null;
    }
    Bitmap? LoadIcon(string path){
        if(icons.TryGetValue(path,out var cached))return cached;
        Bitmap? bitmap=null;
        try{
            var ico=Path.ChangeExtension(path,".ico");
            if(File.Exists(ico)){
                try{bitmap=ReadLargeIcon(ico);}
                catch(Exception e) when(e is ArgumentException or IOException or ExternalException){}
            }
            if(bitmap==null){
                using var icon=File.Exists(ico)?new Icon(ico,128,128):Icon.ExtractAssociatedIcon(path);
                if(icon!=null)bitmap=icon.ToBitmap();
            }
        }catch(Exception e) when(e is IOException or ArgumentException or UnauthorizedAccessException or ExternalException){}
        icons[path]=bitmap;return bitmap;
    }
    static bool Launch(string path){
        try{
                        var options=new ProcessStartInfo(path){UseShellExecute=true};
            if(Path.GetExtension(path).Equals(".lnk",StringComparison.OrdinalIgnoreCase)){
                var shellType=Type.GetTypeFromProgID("WScript.Shell");
                if(shellType!=null){
                    dynamic? shell=null, shortcut=null;
                    try{
                        shell=Activator.CreateInstance(shellType);
                        shortcut=shell!.CreateShortcut(path);
                        string folder=shortcut.WorkingDirectory;
                        if(Directory.Exists(folder))options.WorkingDirectory=folder;
                    }finally{
                        if(shortcut!=null)Marshal.ReleaseComObject(shortcut);
                        if(shell!=null)Marshal.ReleaseComObject(shell);
                    }
                }
            }else if(Path.IsPathFullyQualified(path))options.WorkingDirectory=Path.GetDirectoryName(path)??"";
            Process.Start(options)?.Dispose();return true;
        }catch(Exception e) when(e is System.ComponentModel.Win32Exception or InvalidOperationException){
            MessageBox.Show(e.Message,"Abrir atalho");return false;
        }
    }
    void DrawSound(Graphics g,RectangleF box,Color ink){
        var pale=IsPulso("Som")?Pulso.Cyan:ink.GetBrightness()<.4f?Color.FromArgb(27,67,100):DesktopBar.pale;
        var icon=new RectangleF(box.X+12,box.Y+13,15,16);
        using var speaker=new Pen(pale,1.55f){LineJoin=LineJoin.Round};
        g.DrawPolygon(speaker,(PointF[])[new(icon.X,icon.Y+5),new(icon.X+4,icon.Y+5),new(icon.X+9,icon.Y+1),
            new(icon.X+9,icon.Y+15),new(icon.X+4,icon.Y+11),new(icon.X,icon.Y+11)]);
        if(sound.Muted){g.DrawLine(speaker,icon.X+11,icon.Y+6,icon.X+16,icon.Y+11);g.DrawLine(speaker,icon.X+11,icon.Y+11,icon.X+16,icon.Y+6);}
        else if(sound.Volume>0){
            g.DrawArc(speaker,icon.X+9,icon.Y+4,6,8,-65,130);
            if(sound.Volume>50)g.DrawArc(speaker,icon.X+7,icon.Y+1,12,14,-55,110);
        }
        DrawText(g,sound.Device==null?"—":sound.Muted?"Mudo":sound.Volume+"%",sound.Muted?small:bold,ink,new(box.X+38,box.Y,36,box.Height));
        if(sound.Device!=null){
            var level=new RectangleF(box.X+37,box.Bottom-6,31,2);
            Fill(g,level,1,Alpha(ink,55));
            if(!sound.Muted&&sound.Volume>0)
                Fill(g,new(level.X,level.Y,Math.Max(1,level.Width*sound.Volume/100),2),1,pale);
            float x=box.Right-21,y=box.Y+15;
            if(SystemAudio.IsHeadset(sound.OutputName)){
                g.DrawArc(speaker,x,y,12,12,180,180);
                g.DrawRectangle(speaker,x-1,y+5,3,6);
                g.DrawRectangle(speaker,x+10,y+5,3,6);
            }else{
                g.DrawRectangle(speaker,x+1,y-1,10,14);
                g.DrawEllipse(speaker,x+3.5f,y+5,5,5);
                g.DrawEllipse(speaker,x+5.4f,y+1,1.2f,1.2f);
            }
        }
        hits.Add(new(box,sound.OutputName??"Volume e dispositivo de saída",()=>OpenSound(box),IsSound:true));
    }
    void OpenSound(RectangleF box){
        if(soundPanel!=null){soundPanel.Close();return;}
        var anchor=RectangleToScreen(Rectangle.Ceiling(new RectangleF(box.X*ratio,box.Y*ratio,box.Width*ratio,box.Height*ratio)));
        var panel=new SoundPanel(audio,anchor,()=>{sound=audio.Read();Render();});
        soundPanel=panel;
        var area=Screen.FromRectangle(anchor).WorkingArea;
        int gap=Math.Max(8,(int)Math.Round(8*ratio));
        int left=Math.Clamp(anchor.Right-panel.Width,area.Left,Math.Max(area.Left,area.Right-panel.Width));
        int top=anchor.Bottom+gap;
        if(top+panel.Height>area.Bottom)top=Math.Max(area.Top,anchor.Top-panel.Height-gap);
        panel.Location=new Point(left,top);
        panel.FormClosed+=(_,_)=>{soundPanel=null;ReleaseFocus();};
        panel.SetGlass(current.VidroSom,current.TransparenciaSom);
        panel.PrepareOpening();
        MenuSpring.Play(panel,anchor);
        panel.Show();
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            games?.Close();quotaTimer.Dispose();samples.Dispose();motion.Dispose();pointerWatch.Dispose();
            if(!podStop.IsCancellationRequested){podStop.Cancel();podStop.Dispose();}
            podView?.Dispose();sensorTimer.Dispose();shortcutMotion.Dispose();tray.Visible=false;tray.Dispose();menu.Dispose();tips.Dispose();
            foreach(var b in icons.Values)b?.Dispose();
            soundPanel?.Close();audio.Dispose();spotify.Dispose();sampler.Dispose();shadows.Dispose();layer.Dispose();
            foreach(var halo in batteryHalos.Values)halo.Dispose();batteryHalos.Clear();
            bold.Dispose();body.Dispose();small.Dispose();coverTitle.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed partial class Layer : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct P{public int X,Y;public P(int x,int y){X=x;Y=y;}}
    [StructLayout(LayoutKind.Sequential)] struct Blend{public byte Op,Flags,Alpha,Format;}
    [StructLayout(LayoutKind.Sequential)] struct BitmapHeader{
        public uint Size;
        public int Width,Height;
        public ushort Planes,BitCount;
        public uint Compression,ImageSize;
        public int XPelsPerMeter,YPelsPerMeter;
        public uint ColorsUsed,ColorsImportant;
    }
    [DllImport("gdi32")]static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")]static extern bool DeleteDC(nint dc);
    [DllImport("gdi32")]static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32")]static extern bool DeleteObject(nint obj);
    [DllImport("gdi32")]static extern nint CreateDIBSection(nint dc,ref BitmapHeader info,uint usage,out nint bits,nint section,uint offset);
    [DllImport("user32",SetLastError=true)]static extern bool UpdateLayeredWindow(nint h,nint screen,ref P at,ref P size,nint dc,ref P source,uint key,ref Blend blend,uint flags);
    [DllImport("user32")]static extern bool SetWindowPos(nint h,nint after,int x,int y,int w,int height,uint flags);
    [DllImport("user32",EntryPoint="FindWindowW",CharSet=CharSet.Unicode)]static extern nint FindWindow(string type,string? title);
    [DllImport("user32")]static extern nint GetWindow(nint h,uint command);
    [DllImport("user32",EntryPoint="GetWindowLongPtrW")]static extern nint GetWindowLongPtr(nint h,int index);
    nint dc,handle,previous;
    Bitmap? bitmap;
    // Só quando a barra pertence à área de trabalho é preciso não mexer na dona.
    public static bool KeepOwner;
    // "Para o fundo" quer dizer logo acima da área de trabalho. No Win+D o Windows traz a área de
    // trabalho para a frente, e o fundo absoluto deixava a barra escondida atrás dela.
    public static void ToBottom(nint h){
        var desktop=KeepOwner?FindWindow("Progman",null):0;
        if(desktop==0){SetWindowPos(h,1,0,0,0,0,19);return;}
        var above=GetWindow(desktop,3);
        // Entre as janelas "sempre na frente" não se entra: aí a barra vai para o topo das comuns (-2).
        nint after=above==0||above==h||(GetWindowLongPtr(above,-20)&8)!=0?-2:above;
        SetWindowPos(h,after,0,0,0,0,0x213);
    }
    public Graphics Begin(int width,int height){
        if(bitmap==null || bitmap.Width!=width || bitmap.Height!=height){
            ReleaseBitmap();
            if(dc==0)dc=CreateCompatibleDC(0);
            var info=new BitmapHeader{Size=(uint)Marshal.SizeOf<BitmapHeader>(),Width=width,Height=-height,Planes=1,BitCount=32};
            handle=CreateDIBSection(dc,ref info,0,out var pixels,0,0);
            if(dc==0||handle==0)throw new InvalidOperationException("Não foi possível criar a superfície do painel.");
            previous=SelectObject(dc,handle);
            bitmap=new Bitmap(width,height,width*4,PixelFormat.Format32bppPArgb,pixels);
        }
        var graphics=Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        return graphics;
    }
    Bitmap? waveBackground;
    Rectangle wavePixels;
    public void CaptureWave(RectangleF box,float scale){
        wavePixels=Rectangle.FromLTRB((int)Math.Floor(box.Left*scale),(int)Math.Floor(box.Top*scale),
            (int)Math.Ceiling(box.Right*scale),(int)Math.Ceiling(box.Bottom*scale));
        if(waveBackground?.Size!=wavePixels.Size){
            waveBackground?.Dispose();
            waveBackground=new Bitmap(wavePixels.Width,wavePixels.Height,PixelFormat.Format32bppPArgb);
        }
        using var g=Graphics.FromImage(waveBackground);
        g.CompositingMode=CompositingMode.SourceCopy;
        g.DrawImage(bitmap!,new Rectangle(Point.Empty,wavePixels.Size),wavePixels,GraphicsUnit.Pixel);
    }
    public Graphics RestoreWave(float scale){
        var g=Graphics.FromImage(bitmap!);
        g.CompositingMode=CompositingMode.SourceCopy;
        g.DrawImageUnscaled(waveBackground!,wavePixels.Location);
        g.CompositingMode=CompositingMode.SourceOver;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.ScaleTransform(scale,scale);
        return g;
    }
    public void Present(nint h,int x,int y){
        var size=new P(bitmap!.Width,bitmap.Height);
        var at=new P(x,y);
        var point=new P(0,0);
        var blend=new Blend{Alpha=255,Format=1};
        UpdateLayeredWindow(h,0,ref at,ref size,dc,ref point,0,ref blend,2);
    }
    void ReleaseBitmap(){
        bitmap?.Dispose();bitmap=null;
        if(handle==0)return;
        if(previous!=0)SelectObject(dc,previous);
        DeleteObject(handle);handle=previous=0;
    }
    public void Dispose(){
        ReleaseBitmap();
        waveBackground?.Dispose();if(dc!=0){DeleteDC(dc);dc=0;}
    }
}








