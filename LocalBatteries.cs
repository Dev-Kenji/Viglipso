using System.Runtime.InteropServices;
using System.Text.Json;
using System.Net.WebSockets;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;

internal sealed class LocalBatteries : IDisposable {
    [DllImport("winsqlite3")] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)]string path,out nint db,int flags,nint vfs);
    [DllImport("winsqlite3")] static extern int sqlite3_prepare_v2(nint db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,int length,out nint stmt,nint tail);
    [DllImport("winsqlite3")] static extern int sqlite3_step(nint stmt);
    [DllImport("winsqlite3")] static extern nint sqlite3_column_blob(nint stmt,int col);
    [DllImport("winsqlite3")] static extern int sqlite3_column_bytes(nint stmt,int col);
    [DllImport("winsqlite3")] static extern int sqlite3_finalize(nint stmt);
    [DllImport("winsqlite3")] static extern int sqlite3_close(nint db);
    static async Task<BatteryDevice?> LiveMouse(){
        using var socket=new ClientWebSocket();
        socket.Options.AddSubProtocol("json");
        socket.Options.Proxy=null;
        using var timeout=new CancellationTokenSource(1200);
        var token=timeout.Token;
        async Task<JsonElement> Get(string path){
            var request=JsonSerializer.SerializeToUtf8Bytes(new{path,verb="GET",msgId=path});
            await socket.SendAsync(request.AsMemory(),WebSocketMessageType.Text,true,token).ConfigureAwait(false);
            var buffer=new byte[65536];
            while(true){
                int count=0;
                while(true){
                    var part=await socket.ReceiveAsync(buffer.AsMemory(count),token).ConfigureAwait(false);
                    if(part.MessageType!=WebSocketMessageType.Text)throw new IOException();
                    count+=part.Count;
                    if(part.EndOfMessage)break;
                    if(count==buffer.Length)throw new IOException();
                }
                using var doc=JsonDocument.Parse(buffer.AsMemory(0,count));
                var root=doc.RootElement;
                if(root.TryGetProperty("msgId",out var id)&&id.GetString()==path)return root.GetProperty("payload").Clone();
            }
        }
        try{
            await socket.ConnectAsync(new Uri("ws://127.0.0.1:9010"),token).ConfigureAwait(false);
            var devices=await Get("/devices/list").ConfigureAwait(false);
            foreach(var device in devices.GetProperty("deviceInfos").EnumerateArray()){
                if(!device.TryGetProperty("deviceBaseModel",out var model)||model.GetString()!="g502x_plus"||
                   device.GetProperty("state").GetString()!="ACTIVE")continue;
                var id=device.GetProperty("id").GetString();
                var data=await Get($"/battery/{id}/state").ConfigureAwait(false);
                int pct=data.GetProperty("percentage").GetInt32();
                if(pct is >=0 and <=100)return new("Logitech G502 X PLUS · G HUB","Logitech","mouse",pct,
                    data.GetProperty("charging").GetBoolean()&&
                    !(data.TryGetProperty("chargingError",out var error)&&error.ValueKind==JsonValueKind.True));
            }
        }catch(Exception e) when(e is WebSocketException or OperationCanceledException or IOException or InvalidOperationException or JsonException or KeyNotFoundException or FormatException){}
        return null;
    }
    static BatteryDevice Mouse(){
        const string name="Logitech G502 X PLUS";
        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LGHUB","settings.db");
        nint db=0,stmt=0;
        try{
            if(sqlite3_open_v2(path,out db,1,0)==0 &&
               sqlite3_prepare_v2(db,"SELECT file FROM data LIMIT 1",-1,out stmt,0)==0 && sqlite3_step(stmt)==100){
                var ptr=sqlite3_column_blob(stmt,0);
                int size=sqlite3_column_bytes(stmt,0);
                if(ptr!=0 && size is >0 and <16777216){
                    byte[] bytes=new byte[size];
                    Marshal.Copy(ptr,bytes,0,size);
                    using var doc=JsonDocument.Parse(bytes);
                    var row=doc.RootElement.GetProperty("battery/g502x-plus/percentage");
                    int pct=row.GetProperty("percentage").GetInt32();
                    var at=row.GetProperty("time").GetDateTimeOffset().ToLocalTime();
                    if(pct is >=0 and <=100)return new($"{name} · G HUB {at:dd/MM HH:mm}","Logitech","mouse",pct,false);
                }
            }
        }catch(Exception e) when(e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or DllNotFoundException){}
        finally{if(stmt!=0)sqlite3_finalize(stmt);if(db!=0)sqlite3_close(db);}
        return new(name,"Logitech","mouse",-1,false);
    }

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct DeviceInfo {
        public uint Size;
        public ulong Address;
        public int Class,Connected,Remembered,Authenticated;
        public Guid Seen,Used;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=248)] public string Name;
    }
    [DllImport("BluetoothApis.dll")] static extern uint BluetoothGetDeviceInfo(nint radio,ref DeviceInfo info);
    internal static bool TryPodAddress(out ulong address){
        address=0;
        var raw=Environment.GetEnvironmentVariable("VIGLIPSO_AIRPODS_ADDRESS")?.Replace(":","").Replace("-","");
        if(raw is not {Length:12} || !ulong.TryParse(raw,System.Globalization.NumberStyles.AllowHexSpecifier,
            System.Globalization.CultureInfo.InvariantCulture,out address) || address==0 || address==0xFFFFFFFFFFFF)return false;
        return true;
    }
    static bool Connected(){
        if(!TryPodAddress(out var address))return false;
        var info=new DeviceInfo{Size=(uint)Marshal.SizeOf<DeviceInfo>(),Address=address};
        return BluetoothGetDeviceInfo(0,ref info)==0 && info.Connected!=0;
    }
    BluetoothLEAdvertisementWatcher? watcher;
    readonly object gate=new();
    readonly int[] levels=[-1,-1,-1];
    readonly long[] seen=new long[3];
    readonly bool[] charging=new bool[3];
    static bool[] ChargeFlags(byte[] b){
        bool primary=(b[7]&0x10)!=0, other=(b[7]&0x20)!=0, box=(b[7]&0x40)!=0;
        return (b[5]&0x20)!=0?[primary,other,box]:[other,primary,box];
    }
    static int[]? Decode(byte[] b){
        if(b.Length<8||b[0]!=7||b[1]!=25||b[3]!=0x27||b[4]!=0x20)return null;
        static int Percent(int n)=>n<=10?n*10:-1;
        int primary=Percent(b[6]&15),other=Percent(b[6]>>4),box=Percent(b[7]&15);
        return (b[5]&0x20)!=0?[primary,other,box]:[other,primary,box];
    }
    void Received(BluetoothLEAdvertisementWatcher sender,BluetoothLEAdvertisementReceivedEventArgs args){
        if(args.RawSignalStrengthInDBm < -80)return;
        foreach(var part in args.Advertisement.GetManufacturerDataByCompanyId(76)){
            if(part.Data.Length!=27)continue;
            using var reader=DataReader.FromBuffer(part.Data);
            byte[] data=new byte[8];reader.ReadBytes(data);
            if(Decode(data) is not {} values)continue;
            lock(gate){
                if(sender!=watcher)continue;
                var flags=ChargeFlags(data);
                for(int i=0;i<3;i++){
                    charging[i]=flags[i]&&values[i]>=0;
                    if(values[i]<0)continue;
                    levels[i]=values[i];
                    seen[i]=Environment.TickCount64;
                }
            }
        }
    }
    internal static readonly Reading Pending=new([],Devices:[
        new("Logitech G502 X PLUS","Logitech","mouse",-1,false),
        new("AirPods Pro · Fone esquerdo","Apple","pod-left",-1,false),
        new("AirPods Pro · Fone direito","Apple","pod-right",-1,false),
        new("AirPods Pro · Estojo","Apple","pod-case",-1,false)
    ]);
    public BatteryDevice[] Read(){
        bool connected=false;
        try{
            connected=Connected();
            if(!connected)Dispose();
            else if(watcher==null||watcher.Status is BluetoothLEAdvertisementWatcherStatus.Aborted or BluetoothLEAdvertisementWatcherStatus.Stopped or BluetoothLEAdvertisementWatcherStatus.Created){
                Dispose();
                watcher=new(){ScanningMode=BluetoothLEScanningMode.Passive};
                watcher.Received+=Received;
                watcher.Start();
            }
        }catch(Exception e) when(e is COMException or UnauthorizedAccessException or InvalidOperationException or DllNotFoundException){}
        BatteryDevice mouse;
        try{mouse=LiveMouse().GetAwaiter().GetResult()??Mouse();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Net.Sockets.SocketException
            or System.Net.Http.HttpRequestException or InvalidOperationException or System.Security.SecurityException or NotSupportedException){
            mouse=Pending.Devices![0];
        }
        lock(gate){
            BatteryDevice Part(int i,string name,string kind){
                int value=connected&&Environment.TickCount64-seen[i]<120000?levels[i]:-1;
                string note=value>=0?"carga aproximada":connected?"aguardando leitura":"desconectado";
                return new($"AirPods Pro · {name} · {note}","Apple",kind,value,value>=0&&charging[i]);
            }
            return [mouse,Part(0,"Fone esquerdo","pod-left"),Part(1,"Fone direito","pod-right"),Part(2,"Estojo","pod-case")];
        }
    }
    public void Dispose(){
        if(watcher!=null){
            watcher.Received-=Received;
            try{watcher.Stop();}catch(Exception e) when(e is COMException or InvalidOperationException or UnauthorizedAccessException){}
            watcher=null;
        }
        lock(gate)Array.Fill(levels,-1);
    }
}
