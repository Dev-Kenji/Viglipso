using System.IO.Pipes;
using System.Buffers.Binary;
using System.Security.Principal;

// WPods.Service/Protocol.cs: a message pipe carries one AAP channel for one Bluetooth address.
internal static class PodControl {
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern bool WaitNamedPipe(string name,uint timeout);
    internal static bool Available()=>WaitNamedPipe(@"\\.\pipe\"+Channel,1) ||
        System.Runtime.InteropServices.Marshal.GetLastWin32Error() is 121 or 231;
    internal const string Channel="WPods.Aap";
    internal static async Task<string> Exchange(string channel,ulong address,byte? mode,byte? level,CancellationToken stop,Action<byte,byte?>? observed){
        if(mode is <2 or >4 || level.HasValue && (mode!=4 || level is not (0 or 50 or 100)))
            throw new ArgumentOutOfRangeException(nameof(mode));
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(18000);
        var token=timeout.Token;
        // A leitura inicial pode chegar depois do comando. Confirme em outro canal,
        // pois o nível 0x2E nem sempre é reenviado ao mudar o modo adaptativo.
        for(int attempt=0;attempt<2;attempt++){
            using var pipe=new NamedPipeClientStream(".",channel,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification);
            try{
                await pipe.ConnectAsync(600,token);
                pipe.ReadMode=PipeTransmissionMode.Message;
                byte[] request=new byte[10];
                request[0]=65;request[1]=80;
                BinaryPrimitives.WriteUInt64LittleEndian(request.AsSpan(2),address);
                await Send(request);
                var reply=await Receive();
                if(reply.Length!=5 || reply[0]!=2)throw new IOException();
                int error=BinaryPrimitives.ReadInt32LittleEndian(reply.AsSpan(1));
                if(error!=0)return error switch{
                    170=>"Canal ocupado. Feche o aplicativo WPods e mantenha o serviço ativo.",
                    1167=>"Conecte os AirPods ao Bluetooth e tente novamente.",
                    _=>$"O serviço não conseguiu abrir os AirPods (erro {error})."
                };
                await Send([0,0,4,0,1,0,2,0,0,0,0,0,0,0,0,0]);
                await Packet();
                await Task.Delay(100,token);
                await Send([4,0,4,0,0x4D,0,255,0,0,0,0,0,0,0]);
                await Send([4,0,4,0,15,0,255,255,255,255]);
                byte? currentMode=null,currentStrength=null;
                while(currentMode==null || ((level.HasValue || currentMode==4) && currentStrength==null)){
                    var report=await Packet();
                    if(report is [4,0,4,0,9,0,13,var m,..])currentMode=m;
                    if(report is [4,0,4,0,9,0,46,var strength,..])currentStrength=strength;
                }
                bool matches=currentMode==mode && (!level.HasValue || currentStrength==level);
                if(mode==null || matches || attempt!=0)observed?.Invoke(currentMode.Value,currentStrength);
                if(mode==null || matches)return "Confirmado pelos AirPods";
                if(attempt!=0)return "Os AirPods não aplicaram o ajuste. Confira se os dois fones estão nos ouvidos.";
                await Task.Delay(1000,token);
                if(currentMode!=mode){
                    await Send([4,0,4,0,9,0,13,mode.Value,0,0,0]);
                    await Task.Delay(700,token);
                }
                if(level is byte value){
                    await Send([4,0,4,0,9,0,46,value,0,0,0]);
                    await Task.Delay(550,token);
                }
                pipe.Dispose();
                await Task.Delay(650,token);
            }catch(TimeoutException){return "O serviço WPods não está disponível.";}
            catch(OperationCanceledException){return "Sem confirmação dos AirPods. Confira o modo nos fones.";}
            catch(UnauthorizedAccessException){return "Sem acesso ao serviço WPods.";}
            catch(IOException){return "Conexão interrompida. Confira o Bluetooth e o serviço WPods.";}

            async Task Send(byte[] data)=>await pipe.WriteAsync(data.AsMemory(),token);
            async Task<byte[]> Receive(){
                var data=new byte[1692];
                int count=await pipe.ReadAsync(data.AsMemory(),token);
                if(count==0 || !pipe.IsMessageComplete)throw new IOException();
                return data[..count];
            }
            async Task<byte[]> Packet(){
                while(true){
                    var frame=await Receive();
                    if(frame[0]==1)throw new IOException();
                    if(frame[0]==0 && frame.Length>1)return frame[1..];
                }
            }
        }
        return "Sem confirmação dos AirPods.";
    }
}

internal sealed partial class DesktopBar {
    readonly CancellationTokenSource podStop=new();

    static bool HasPods(BatteryDevice[] devices)=>devices.Any(d=>d.Kind=="pod-case");
    void DrawPodButton(Graphics g,RectangleF box,Color ink){
        var rect=new RectangleF(box.Right-39,box.Top,35,42);
        float x=rect.Left+17,y=rect.Top+21;
        using var pen=new Pen(ink,1.65f);
        using var dot=new SolidBrush(ink);
        for(int i=-1;i<=1;i++){
            float cx=x+i*6,cy=y+(i==0?3:-3);
            g.DrawLine(pen,cx,y-7,cx,y+7);
            g.FillEllipse(dot,cx-2.3f,cy-2.3f,4.6f,4.6f);
        }
        hits.Add(new(rect,"AirPods · Controle de ruído",()=>OpenPods(rect)));
    }
    PodView? podView;
    void OpenPods(RectangleF rect){
        tips.Hide(this);
        if(podView is {Visible:true}){podView.Hide();return;}
        if(podView==null||podView.IsDisposed){
            podView=new PodView(podStop.Token);
            podView.VisibleChanged+=(_,_)=>{if(podView?.Visible==false&&!Disposing&&!IsDisposed)ReleaseFocus();};
        }
        var anchor=RectangleToScreen(Rectangle.Ceiling(new RectangleF(rect.X*ratio,rect.Y*ratio,rect.Width*ratio,rect.Height*ratio)));
        var area=Screen.FromRectangle(anchor).WorkingArea;
        int x=Math.Clamp(anchor.Right-podView.Width,area.Left,Math.Max(area.Left,area.Right-podView.Width));
        int y=anchor.Bottom+10;
        if(y+podView.Height>area.Bottom)y=Math.Max(area.Top,anchor.Top-podView.Height-10);
        podView.Location=new Point(x,y);
        podView.Show();
        podView.Activate();
        podView.ReadState();
    }

    sealed class PodView:Form {
        static readonly Color surface=Color.FromArgb(20,27,43), muted=Color.FromArgb(166,184,210),
            accent=Color.FromArgb(123,215,255),tile=Color.FromArgb(35,46,67);
        readonly CancellationToken stop;
        readonly List<Choice> choices=[];
        readonly Label status;
        readonly Choice refresh;
        bool busy;
        byte? mode,strength;
        readonly Font normal=new("Segoe UI",9.5f),heading=new("Segoe UI Semibold",15f),
            caption=new("Segoe UI Semibold",9.5f),symbols=new("Segoe Fluent Icons",12f);

        public PodView(CancellationToken stop){
            this.stop=stop;
            Text="AirPods Pro";BackColor=surface;ForeColor=Color.White;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;TopMost=true;KeyPreview=true;DoubleBuffered=true;
            ClientSize=new Size(422,322);

            Label Note(string text,Rectangle bounds,Font font,Color color){
                var label=new Label{Text=text,Bounds=bounds,Font=font,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft};
                Controls.Add(label);return label;
            }
            Choice Button(string text,int icon,Rectangle bounds,Action click){
                var b=new Choice{Text=text,Font=caption,IconId=icon,Bounds=bounds,AccessibleName=text};
                b.Click+=(_,_)=>click();
                Controls.Add(b);return b;
            }
            Note("AirPods Pro",new(19,11,200,34),heading,Color.White);
            Note("Controle de ruído",new(20,43,200,21),normal,muted);
            var close=Button("\uE8BB",0,new(369,18,34,34),Hide);
            close.Font=symbols;close.AccessibleName="Fechar";
            refresh=Button("\uE72C",0,new(327,18,34,34),ReadState);
            refresh.Font=symbols;refresh.AccessibleName="Atualizar estado";
            string[] names=["Cancelamento","Transparência","Adaptativo"];
            byte[] modes=[2,3,4];
            string[] levels=["Mais ambiente","Equilibrado","Mais isolamento"];
            for(int i=0;i<3;i++){
                byte target=modes[i],level=(byte)(i*50);
                var b=Button(names[i],i+1,new(19+131*i,80,122,84),()=>Change(target,target==4 && strength is 0 or 50 or 100?strength:null));
                b.Tag=target;choices.Add(b);
                var l=Button(levels[i],-1,new(19+129*i,211,126,38),()=>Change(4,level));
                l.Tag=level;choices.Add(l);
            }
            Note("Intensidade do adaptativo",new(19,176,350,27),caption,muted);
            status=Note("",new(36,266,368,48),normal,muted);
            status.AccessibleName="Estado dos AirPods";
            Deactivate+=(_,_)=>Hide();
            KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){e.Handled=true;Hide();}};
            if(DeviceDpi!=96)Scale(new SizeF(DeviceDpi/96f,DeviceDpi/96f));
            using var path=Rounded(ClientRectangle,19*DeviceDpi/96f);Region=new Region(path);
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float s=ClientSize.Width/422f;g.ScaleTransform(s,s);
            Stroke(g,new(0.5f,0.5f,421,321),19,Color.FromArgb(62,78,103));
            Fill(g,new(19,262,384,1),0.5f,tile);
            Fill(g,new(20,286,8,8),4,busy?accent:status.ForeColor==muted?Color.FromArgb(85,219,171):orange);
        }
        public void ReadState()=>Change(null,null);
        async void Change(byte? target,byte? level){
            if(busy||stop.IsCancellationRequested)return;
            bool configured=LocalBatteries.TryPodAddress(out var address);
            if(!configured||!PodControl.Available()){
                mode=strength=null;
                status.ForeColor=orange;
                status.Text=!configured?"Configure os AirPods conforme o MANUAL.md e reinicie o Viglipso.":"Serviço WPods indisponível. Consulte o MANUAL.md.";
                UpdateButtons();
                return;
            }
            busy=true;
            status.Text=target==null?"Consultando os AirPods…":"Aplicando e verificando nos fones…";
            status.ForeColor=muted;
            UpdateButtons();
            byte? actual=null,amount=null;
            string result=await PodControl.Exchange(PodControl.Channel,address,target,level,stop,
                (m,l)=>{actual=m;amount=l;});
            if(IsDisposed||stop.IsCancellationRequested)return;
            busy=false;
            mode=actual;strength=amount;
            bool ok=result=="Confirmado pelos AirPods";
            status.ForeColor=ok?muted:orange;
            status.Text=ok?mode switch{
                2=>"Cancelamento de ruído ativo",3=>"Transparência ativa",
                4=>"Adaptativo ativo · "+(strength switch{0=>"Mais ambiente",50=>"Equilibrado",100=>"Mais isolamento",_=>"Ajuste personalizado"}),
                _=>"Controle de ruído desligado"
            }:result;
            UpdateButtons();
        }
        void UpdateButtons(){
            refresh.Enabled=!busy;
            foreach(var b in choices){
                b.Enabled=!busy && mode.HasValue;
                b.Selected=b.IconId>0?mode==(byte)b.Tag!:mode==4&&strength==(byte)b.Tag!;
                b.Invalidate();
            }
            Invalidate();
        }
        protected override void Dispose(bool disposing){
            if(disposing){normal.Dispose();heading.Dispose();caption.Dispose();symbols.Dispose();}
            base.Dispose(disposing);
        }
        sealed class Choice:Button {
            public int IconId;
            public bool Selected;
            bool hover;
            public Choice(){Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);}
            protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
            protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
            protected override void OnPaint(PaintEventArgs e){
                var g=e.Graphics;g.Clear(surface);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float s=Width/(IconId>0?122f:IconId==0?34f:126f);
                var bounds=new RectangleF(1,1,Width-2,Height-2);
                var bg=Selected?accent:hover&&Enabled?Color.FromArgb(51,68,93):tile;
                var fg=Selected?surface:Enabled?Color.White:muted;
                Fill(g,bounds,13*s,bg);
                if(Focused&&ShowFocusCues)Stroke(g,bounds,13*s,Color.White);
                var label=ClientRectangle;
                if(IconId>0){
                    var state=g.Save();
                    g.TranslateTransform(Width/2f,30*s);g.ScaleTransform(s,s);
                    using var pen=new Pen(Selected?surface:accent,2.3f){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round};
                    int[] heights=IconId switch{1=>[3,7,3,2,3,7,3],2=>[3,7,12,6,10,7,3],_=>[2,5,8,12,8,5,2]};
                    for(int j=0;j<7;j++)g.DrawLine(pen,(j-3)*5,-heights[j],(j-3)*5,heights[j]);
                    if(IconId==1)g.DrawLine(pen,-11,12,11,-12);
                    if(IconId==3){g.DrawArc(pen,-23,-15,46,30,155,50);g.DrawArc(pen,-23,-15,46,30,-25,50);}
                    g.Restore(state);
                    label.Y=(int)(47*s);label.Height=(int)(28*s);
                }
                TextRenderer.DrawText(g,Text,Font,label,fg,TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
        }
    }
}
