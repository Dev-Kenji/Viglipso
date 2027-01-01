using System.Diagnostics;
using System.Text.Json;

internal sealed partial class DesktopBar {
    internal record Quota(string Name,string Period,double? Left,string Reset);
    readonly System.Windows.Forms.Timer quotaTimer=new(){Interval=15};
    Quota[] quotas=[];
    bool quotaOpen,quotaLoading;
    float quotaProgress;
    long quotaFrame,quotaChecked;
    RectangleF quotaAnchor;
    string quotaMessage="Consultando o T3 Code…";
    float QuotaHeight=>48+(quotaLoading&&quotas.Length==0?3:Math.Max(1,quotas.Length))*48;

    internal static Quota[] ParseQuotas(string json,string settings){
        using var data=JsonDocument.Parse(json);
        using var config=JsonDocument.Parse(settings);
        var rows=new List<Quota>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string Str(JsonElement obj,string key)=>obj.TryGetProperty(key,out var p)&&p.ValueKind==JsonValueKind.String?p.GetString()??"":"";
        foreach(var account in data.RootElement.GetProperty("accounts").EnumerateArray()){
            string driver=Str(account,"driver"),name=Str(account,"displayName");
            if(!account.TryGetProperty("limits",out var limits)||limits.ValueKind!=JsonValueKind.Object||
               !limits.TryGetProperty("windows",out var windows)||windows.ValueKind!=JsonValueKind.Array)continue;
            foreach(var w in windows.EnumerateArray()){
                if(driver=="codex" && (Str(w,"id")=="primary"||w.TryGetProperty("windowDurationMins",out var minutes)&&minutes.ToString()=="300"))continue;
                string period=Str(w,"label") switch{"Weekly"=>"Semanal","Daily"=>"Diário","Session"=>"Sessão",var other=>other};
                double? left=w.TryGetProperty("remainingPercent",out var pct)&&pct.ValueKind==JsonValueKind.Number?Math.Clamp(pct.GetDouble(),0,100):null;
                string reset="";
                if(DateTimeOffset.TryParse(Str(w,"resetsAt"),out var when)){
                    if(when<=DateTimeOffset.UtcNow){left=null;reset="Aguardando atualização";}
                    else reset="Renova "+when.ToLocalTime().ToString("dd/MM 'às' HH:mm");
                }
                seen.Add(driver);
                rows.Add(new(name.Length>0?name:driver,period,left,reset));
            }
        }
        if(config.RootElement.TryGetProperty("providerInstances",out var providers))
            foreach(var entry in providers.EnumerateObject()){
                var v=entry.Value;
                var driver=Str(v,"driver");
                if(driver=="codex"||seen.Contains(driver)||!v.TryGetProperty("enabled",out var enabled)||enabled.ValueKind!=JsonValueKind.True)continue;
                var label=Str(v,"displayName");
                rows.Add(new(label.Length>0?label:entry.Name,"",null,"Limite não informado pelo T3"));
            }
        return rows.ToArray();
    }
    static async Task<Quota[]> LoadQuotas(){
        var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".t3");
        var cli=Path.Combine(home,"bin","t3.cmd");
        if(!File.Exists(cli))throw new FileNotFoundException();
        using var process=new Process{StartInfo=new(Path.Combine(Environment.SystemDirectory,"cmd.exe"),$"/d /s /c \"\"{cli}\" usage limits\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=System.Text.Encoding.UTF8}};
        using var timeout=new CancellationTokenSource(8000);
        process.Start();
        try{
            process.BeginErrorReadLine();
            var output=process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if(process.ExitCode!=0)throw new IOException();
            return ParseQuotas(await output.ConfigureAwait(false),File.ReadAllText(Path.Combine(home,"userdata","settings.json")));
        }finally{if(!process.HasExited)process.Kill(true);}
    }
    async void RefreshQuotas(){
        if(quotaLoading)return;
        quotaLoading=true;
        try{
            quotas=await Task.Run(LoadQuotas);
            quotaMessage="Nenhum outro limite disponível";
        }catch(Exception e) when(e is IOException or JsonException or InvalidOperationException or OperationCanceledException or KeyNotFoundException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){
            quotas=[];quotaMessage="T3 Code indisponível · reabra para atualizar";
        }finally{quotaLoading=false;quotaChecked=Environment.TickCount64;}
        if(!IsDisposed&&quotaOpen)Render();
    }
    void ToggleQuotas(){
        quotaOpen=!quotaOpen;
        if(quotaOpen){
            if(quotas.Length==0)quotaMessage="Consultando o T3 Code…";
            RefreshQuotas();
        }
        quotaFrame=Stopwatch.GetTimestamp();
        quotaTimer.Start();
    }
    void AnimateQuotas(){
        float step=(float)Stopwatch.GetElapsedTime(quotaFrame).TotalMilliseconds/220;
        quotaFrame=Stopwatch.GetTimestamp();
        quotaProgress=Math.Clamp(quotaProgress+(quotaOpen?step:-step),0,1);
        if(quotaProgress is 0 or 1)quotaTimer.Stop();
        Render();
    }
    void DrawQuotas(Graphics g,float available,Color background,Color ink){
        if(quotaAnchor.IsEmpty||quotaProgress<=0)return;
        float t=quotaProgress*quotaProgress*(3-2*quotaProgress);
        float w=Math.Min(326,available-8),h=QuotaHeight;
        float x=Math.Clamp(quotaAnchor.Left,4,available-w-4),y=quotaAnchor.Bottom+7;
        var state=g.Save();
        g.TranslateTransform(x,y);
        g.SetClip(new RectangleF(0,0,w,h*t));
        g.TranslateTransform(0,-10*(1-t));
        bool light=ink.GetBrightness()<.4f;
        Color accent=IsPulso("Codex")?Pulso.Cyan:light?Color.FromArgb(91,66,180):violet;
        Fill(g,new(0,0,w,h),14,Alpha(background,252));
        Stroke(g,new(1,1,w-2,h-2),14,Alpha(ink,50));
        DrawText(g,"Limites do T3 Code",bold,ink,new(16,6,w-112,32));
        DrawText(g,"Restante",small,Alpha(ink,200),new(w-102,6,86,32),rightAligned:true);
        if(quotas.Length==0)DrawText(g,quotaMessage,small,ink,new(16,39,w-32,40));
        float row=40;
        foreach(var q in quotas){
            Fill(g,new(16,row,w-32,1),.5f,Alpha(ink,35));
            var title=q.Period.Length==0?q.Name:q.Name+" · "+q.Period;
            DrawText(g,title,bold,ink,new(16,row+3,w-113,24));
            DrawText(g,q.Reset,small,Alpha(ink,194),new(16,row+23,w-95,22));
            Color color=q.Left switch{<=10=>light?Color.Firebrick:orange, _=>accent};
            DrawText(g,q.Left is double p?$"{p:0.#}%":"Sem dados",bold,q.Left==null?Alpha(ink,165):color,new(w-107,row+3,91,24),rightAligned:true);
            if(q.Left is double balance){
                Fill(g,new(w-86,row+31,70,4),2,Alpha(ink,45));
                if(balance>0)Fill(g,new(w-86,row+31,Math.Max(4,(float)balance*.7f),4),2,color);
            }
            row+=48;
        }
        g.Restore(state);
        hits.Add(new(new(x,y,w,h*t),"Clique para fechar",ToggleQuotas));
    }
}
