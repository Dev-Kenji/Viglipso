using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Buffers;
using System.Text.Json;

internal sealed record Reading(string[] Text, int? Ring=null,BatteryDevice[]? Devices=null,long SampleTime=0,long ResetTime=0,double? Temperature=null,double? Secondary=null);
internal sealed class Sampler : IDisposable {
    static readonly double[] EmptySystem=new double[3];
    static readonly double?[] EmptySensors=new double?[7];
    readonly string disk=Path.GetPathRoot(Environment.SystemDirectory)!;
    readonly string battery=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WirelessBattery","status.json");
    readonly string sessions=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex","sessions");
    readonly TimeProvider clock=TimeProvider.System;
    readonly Dictionary<string,(long rx,long tx)> previous=[];
    long sampled;
    DateTime nextCapacity=DateTime.MinValue,nextCodex=DateTime.MinValue,nextBattery=DateTime.MinValue;
    int? capacity;
    Reading codex=new(["Codex 5h —"]), batteries=new([]);
    readonly DiskCounters io;
    readonly GpuCounters gpuCounters=new();
    public Sampler(){io=new(disk.TrimEnd('\\'));}
    static string F(double? x,string unit,string format="0")=>x.HasValue?x.Value.ToString(format)+unit:"—";
    public Dictionary<string,Reading> Read(IReadOnlyDictionary<string,bool>? visible=null){
        bool Enabled(string key)=>visible==null||visible.TryGetValue(key,out bool enabled)&&enabled;
        var os=Enabled("CPU")||Enabled("Memoria")?DesktopMetrics.SystemValues():EmptySystem;
        var t=Enabled("CPU")||Enabled("GPU")||Enabled("Disco")?DesktopMetrics.Sensors():EmptySensors;
        double? gpuLoad=t[1];
        // Em algumas placas o HWiNFO dá as temperaturas mas não o uso; aí o uso vem do Windows.
        if(Enabled("GPU") && t[6]==null && t[1]==null)
            gpuLoad=gpuCounters.Read();
        else gpuCounters.Dispose();
        var now=DateTime.UtcNow;
        if(Enabled("Disco")&&now>=nextCapacity){
            nextCapacity=now.AddSeconds(30);
            try{
                var d=new DriveInfo(disk);
                capacity=(int)Math.Round(100*(1-d.TotalFreeSpace/(double)d.TotalSize));
            }catch(IOException){capacity=null;}
        }
        if(Enabled("Bateria")&&now>=nextBattery){nextBattery=now.AddSeconds(5);batteries=ReadBatteries(now);}
        if(Enabled("Codex")&&now>=nextCodex){nextCodex=now.AddSeconds(12);codex=ReadCodex();}
        if(!Enabled("Rede")){previous.Clear();sampled=0;}
        var (rx,tx)=Enabled("Rede")?Network():(null,null);
        var (read,write)=Enabled("Disco")?io.Read():(null,null);
        return new(){
            ["CPU"]=new([F(os[0],"%"),F(t[0]," °C"),"PCH "+F(t[5]," °C")],Temperature:t[0],Secondary:t[5]),
            ["GPU"]=new([F(gpuLoad,"%"),F(t[2]," °C"),"HS "+F(t[3]," °C")],Temperature:t[2],Secondary:t[3]),
            ["Memoria"]=new([F(os[1],"%"),F(os[2]," GB","0.0")],(int)Math.Round(os[1])),
            ["Disco"]=new([F(t[4]," °C"),"L "+F(read/1e6," MB/s","0.0"),"G "+F(write/1e6," MB/s","0.0")],capacity,Temperature:t[4]),
            ["Rede"]=new(["↓ "+F(rx*8/1e6," Mb/s","0.00"),"↑ "+F(tx*8/1e6," Mb/s","0.00")]),
            ["Codex"]=codex,["Bateria"]=batteries
        };
    }
    (double?,double?) Network(){
        long now=clock.GetTimestamp(), rx=0,tx=0;
        var elapsed=sampled==0?0:clock.GetElapsedTime(sampled,now).TotalSeconds;
        sampled=now;
        var live=new HashSet<string>();
        foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
            if(n.OperationalStatus!=OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)continue;
            if(n.Description.Contains("Virtual",StringComparison.OrdinalIgnoreCase) || n.Description.Contains("VPN",StringComparison.OrdinalIgnoreCase))continue;
            try{
                var stat=n.GetIPStatistics();
                if(previous.TryGetValue(n.Id,out var p)){
                    rx+=Math.Max(0,stat.BytesReceived-p.rx);
                    tx+=Math.Max(0,stat.BytesSent-p.tx);
                }
                previous[n.Id]=(stat.BytesReceived,stat.BytesSent);
                live.Add(n.Id);
            }catch(NetworkInformationException){}
        }
        foreach(var id in previous.Keys.Where(id=>!live.Contains(id)).ToArray())previous.Remove(id);
        return elapsed>0?(rx/elapsed,tx/elapsed):(null,null);
    }
    readonly LocalBatteries localBatteries=new();
    Reading ReadBatteries(DateTime now){
        var devices=localBatteries.Read();
        var hub=ReadHub(now).Devices??[];
        return new([],Devices:[..devices,..hub.Where(d=>!d.Name.Contains("AirPods",StringComparison.OrdinalIgnoreCase)&&!d.Name.Contains("G502",StringComparison.OrdinalIgnoreCase))]);
    }
    Reading ReadHub(DateTime now){
        try{
            using var doc=JsonDocument.Parse(File.ReadAllText(battery));
            var root=doc.RootElement;
            var age=(now-root.GetProperty("updated").GetDateTime().ToUniversalTime()).TotalSeconds;
            if(age is < -10 or >= 180)return new([]);
            var devices=new List<BatteryDevice>();
            foreach(var item in root.GetProperty("devices").EnumerateArray()){
                if(!item.GetProperty("connected").GetBoolean() || !item.GetProperty("live").GetBoolean())continue;
                if(!item.GetProperty("percent").TryGetInt32(out int pct)||pct is <0 or >100)continue;
                var name=item.GetProperty("name").GetString();
                if(!string.IsNullOrWhiteSpace(name))devices.Add(BatteryDevice.From(item,name,pct));
            }
            return new([],Devices:devices.ToArray());
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException){return new([]);}
    }
    Task<Reading?>? refresh;
    DateTime nextRefresh;
    Reading? live;
    long liveAt;
    static Reading Balance(int balance,long reset,long stamp){
        var local=DateTimeOffset.FromUnixTimeSeconds(reset).ToLocalTime();
        return new([$"Codex 5h {balance}%",$"Saldo de 5h do Codex. Renova às {local:HH:mm}."],balance,SampleTime:stamp,ResetTime:reset);
    }
    static async Task<Reading?> RefreshQuota(){
        var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"npm\node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe");
        if(!File.Exists(exe))return null;
        using var proc=new System.Diagnostics.Process{StartInfo=new(exe,"app-server"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true}};
        using var timeout=new CancellationTokenSource(10000);
        try{
            proc.Start();
            proc.BeginErrorReadLine();
            await proc.StandardInput.WriteLineAsync("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"viglipso","version":"1.4.0"}}}""");
            while(await proc.StandardOutput.ReadLineAsync(timeout.Token) is string line){
                using var doc=JsonDocument.Parse(line);
                var root=doc.RootElement;
                if(!root.TryGetProperty("id",out var id)||!root.TryGetProperty("result",out var result))continue;
                if(id.GetInt32()==1){
                    await proc.StandardInput.WriteLineAsync("""{"id":2,"method":"account/rateLimits/read","params":{}}""");
                    continue;
                }
                if(id.GetInt32()!=2)continue;
                var w=result.GetProperty("rateLimits").GetProperty("primary");
                long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(), reset=w.GetProperty("resetsAt").GetInt64();
                if(w.GetProperty("windowDurationMins").GetInt32()!=300||reset<=now)return null;
                return Balance((int)Math.Round(100-Math.Clamp(w.GetProperty("usedPercent").GetDouble(),0,100)),reset,now);
            }
        }catch(Exception e) when(e is IOException or InvalidOperationException or OperationCanceledException or JsonException or KeyNotFoundException or FormatException or ArgumentException or System.ComponentModel.Win32Exception){}
        finally{
            try{proc.StandardInput.Close();if(!proc.WaitForExit(1000))proc.Kill();}
            catch(Exception e) when(e is InvalidOperationException or IOException or System.ComponentModel.Win32Exception){}
        }
        return null;
    }
    Reading ReadCodex(){
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var log=ReadLogs();
        if(refresh?.IsCompleted==true){
            if(refresh.IsCompletedSuccessfully&&refresh.Result is {} data){live=data;liveAt=data.SampleTime;}
            refresh=null;
        }
        long stamp=log?.SampleTime??0;
        if((nextRefresh==default||now-stamp>60) && refresh==null && DateTime.UtcNow>=nextRefresh){
            nextRefresh=DateTime.UtcNow.AddMinutes(3);
            refresh=Task.Run(RefreshQuota);
        }
        if(live!=null&&liveAt>stamp&&live.ResetTime>now)return live;
        return log??new(["Codex 5h —"]);
    }
    Reading? ReadLogs(){
        var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        try{
            var logs=Enumerable.Range(0,14).Select(day=>Path.Combine(sessions,DateTime.UtcNow.AddDays(-day).ToString("yyyy/MM/dd",System.Globalization.CultureInfo.InvariantCulture)))
                .Where(Directory.Exists).SelectMany(path=>new DirectoryInfo(path).EnumerateFiles("*.jsonl"))
                .OrderByDescending(file=>file.LastWriteTimeUtc).Take(4);

            foreach(var log in logs){
                var current=ReadCodexLog(log,now);
                if(current!=null)return current;
            }
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidOperationException){}
        return null;
    }
    static Reading? ReadCodexLog(FileInfo log,long now){
        using var stream=log.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        int length=(int)Math.Min(stream.Length,2097152);
        if(length==0)return null;
        stream.Seek(-length,SeekOrigin.End);
        var buffer=ArrayPool<byte>.Shared.Rent(length);
        try{
            int end=stream.ReadAtLeast(buffer.AsSpan(0,length),length,false);
            while(end>0){
                int start=buffer.AsSpan(0,end).LastIndexOf((byte)'\n')+1;
                var line=buffer.AsMemory(start,end-start);
                end=start-1;
                if(line.Span.IndexOf("\"rate_limits\""u8)<0)continue;
                try{
                    using var parsed=JsonDocument.Parse(line);
                    if(!parsed.RootElement.TryGetProperty("payload",out var payload)||
                        !payload.TryGetProperty("rate_limits",out var limits)||limits.ValueKind!=JsonValueKind.Object)continue;
                    if(limits.TryGetProperty("limit_id",out var id)&&id.ValueKind==JsonValueKind.String&&id.GetString()!="codex")continue;
                    foreach(var key in new[]{"primary","secondary"}){
                        if(ReadBalance(limits,key,now,out long reset) is not int balance)continue;
                        if(parsed.RootElement.TryGetProperty("timestamp",out var ts)&&ts.TryGetDateTimeOffset(out var stamp))
                            return Balance(balance,reset,stamp.ToUnixTimeSeconds());
                        return Balance(balance,reset,0);
                    }
                }catch(JsonException){}
            }
            return null;
        }finally{ArrayPool<byte>.Shared.Return(buffer);}
    }
    static int? ReadBalance(JsonElement limits,string key,long now,out long epoch){
        epoch=0;
        if(!limits.TryGetProperty(key,out var window)||window.ValueKind!=JsonValueKind.Object||
            !window.TryGetProperty("window_minutes",out var minutes)||minutes.ValueKind!=JsonValueKind.Number||!minutes.TryGetInt32(out int duration)||duration!=300||
            !window.TryGetProperty("resets_at",out var reset)||reset.ValueKind!=JsonValueKind.Number||!reset.TryGetInt64(out epoch)||epoch<=now||epoch>253402300799||
            !window.TryGetProperty("used_percent",out var percent)||percent.ValueKind!=JsonValueKind.Number||!percent.TryGetDouble(out double used))return null;
        return (int)Math.Round(100-Math.Clamp(used,0,100));
    }
    public void Dispose(){localBatteries.Dispose();io.Dispose();gpuCounters.Dispose();}
}

internal sealed class DiskCounters : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Value{public uint Status;public double Number;}
    [DllImport("pdh",CharSet=CharSet.Unicode)]static extern int PdhOpenQuery(string? source,nint data,out nint query);
    [DllImport("pdh",CharSet=CharSet.Unicode)]static extern int PdhAddEnglishCounter(nint query,string path,nint data,out nint counter);
    [DllImport("pdh")]static extern int PdhCollectQueryData(nint query);
    [DllImport("pdh")]static extern int PdhGetFormattedCounterValue(nint counter,uint format,nint type,out Value value);
    [DllImport("pdh")]static extern int PdhCloseQuery(nint query);
    readonly nint query,read,write;
    public DiskCounters(string disk){
        if(PdhOpenQuery(null,0,out query)!=0)return;
        PdhAddEnglishCounter(query,$@"\LogicalDisk({disk})\Disk Read Bytes/sec",0,out read);
        PdhAddEnglishCounter(query,$@"\LogicalDisk({disk})\Disk Write Bytes/sec",0,out write);
    }
    static double? Read(nint c)=>c!=0 && PdhGetFormattedCounterValue(c,0x200,0,out var v)==0 && v.Status<=1?v.Number:null;
    public (double?,double?) Read()=>query!=0&&PdhCollectQueryData(query)==0?(Read(read),Read(write)):(null,null);
    public void Dispose(){if(query!=0)PdhCloseQuery(query);}
}

