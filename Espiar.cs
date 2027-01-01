using System.Runtime.InteropServices;

// Atalho para espiar: Alt+B traz a barra para a frente por alguns segundos.
internal sealed partial class DesktopBar {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint hwnd,int id);
    [DllImport("user32.dll",EntryPoint="SetWindowPos")] static extern bool PlaceWindow(nint hwnd,nint after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,nuint extra);
    const int PeekId=0x5045,PeekMilliseconds=5000;
    System.Windows.Forms.Timer? peekTimer;
    long peekUntil;

    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        // 0x4000 não repete segurando, 0x1 Alt.
        if(!RegisterHotKey(Handle,PeekId,0x4001,(uint)Keys.B))
            tray.ShowBalloonTip(5000,"Viglipso","O atalho Alt+B já está em uso por outro programa.",ToolTipIcon.Info);
    }
    protected override void OnHandleDestroyed(EventArgs e){
        UnregisterHotKey(Handle,PeekId);
        NoteHandleLoss();
        peekTimer?.Dispose();peekTimer=null;
        base.OnHandleDestroyed(e);
    }
    protected override void WndProc(ref Message message){
        // Com um menu aberto, o clique na barra não a ativa: ativar fechava o menu na hora e o Windows perdia o clique.
        if(message.Msg==0x21&&(soundPanel!=null||games!=null)){message.Result=3;return;}
        if(message.Msg==0x312&&message.WParam==PeekId){
            // Uma tecla sem função entre o Alt e a soltura: sem isso o programa na frente
            // entende "Alt sozinho", vai para o menu dele e o cursor sai do texto.
            keybd_event(0xE8,0,0,0);keybd_event(0xE8,0,2,0);
            if(peekTimer?.Enabled==true)EndPeek();else StartPeek();
            return;
        }
        if(message.Msg==ExplorerBack){desktopOwner=0;PinToDesktop();}
        base.WndProc(ref message);
    }
    void StartPeek(){
        if(peekTimer==null){
            peekTimer=new System.Windows.Forms.Timer{Interval=250};
            peekTimer.Tick+=(_,_)=>{
                // Com o mouse na barra ou um menu aberto, ela continua na frente.
                if(games!=null||soundPanel!=null||WindowFromPoint(Cursor.Position)==Handle)
                    peekUntil=Environment.TickCount64+1500;
                else if(Environment.TickCount64>=peekUntil)EndPeek();
            };
        }
        peekUntil=Environment.TickCount64+PeekMilliseconds;
        // -1 = sempre na frente; sem mover, redimensionar ou roubar o foco.
        PlaceWindow(Handle,-1,0,0,0,0,Layer.KeepOwner?0x213u:0x13u);
        peekTimer.Start();
    }
    void EndPeek(){
        peekTimer?.Stop();
        Layer.ToBottom(Handle);
    }
}
