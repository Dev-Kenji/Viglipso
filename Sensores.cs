using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
public class DesktopMetrics {
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int l,uint flags);
 [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int i);
 [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h,int i,int v);
 [StructLayout(LayoutKind.Sequential)] struct Mem {public uint Size,Load;public ulong Total,Free,Page,PageFree,Virtual,VirtualFree,Extended;}
 [DllImport("kernel32")]static extern bool GlobalMemoryStatusEx(ref Mem m);
 [DllImport("kernel32")]static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
 static long previousIdle,previousTotal;
 public static double[] SystemValues(){
  double cpu=0;
  long idle,kernel,user;
  if(GetSystemTimes(out idle,out kernel,out user)){
   long total=kernel+user;
   if(previousTotal>0&&total>previousTotal)cpu=100.0*(1.0-(double)(idle-previousIdle)/(total-previousTotal));
   previousTotal=total;previousIdle=idle;
  }
  var mem=new Mem();mem.Size=(uint)Marshal.SizeOf(mem);
  if(!GlobalMemoryStatusEx(ref mem))return new[]{cpu,0.0,0.0};
  double used=mem.Total-mem.Free;
  return new[]{cpu,100.0*used/mem.Total,used/1073741824.0};
 }
 [DllImport("kernel32",CharSet=CharSet.Unicode)]static extern IntPtr OpenFileMapping(uint a,bool b,string n);
 [DllImport("kernel32")]static extern IntPtr MapViewOfFile(IntPtr h,uint a,uint b,uint c,UIntPtr size);
 [DllImport("kernel32")]static extern bool UnmapViewOfFile(IntPtr p);
 [DllImport("kernel32")]static extern bool CloseHandle(IntPtr p);
 static byte[]? Bytes(IntPtr h,int n){var p=MapViewOfFile(h,4,0,0,(UIntPtr)n);if(p==IntPtr.Zero)return null;try{var b=new byte[n];Marshal.Copy(p,b,0,n);return b;}finally{UnmapViewOfFile(p);}}
 static string Name(byte[] b,int i){return System.Text.Encoding.UTF8.GetString(b,i,128).Split('\0')[0];}
 // o: 0 CPU, 1 uso GPU, 2 temp GPU, 3 hot spot, 4 disco, 5 PCH, 6 GPU em branco no HWiNFO
 static readonly GpuMemory gpuMemory=new();
 public static double?[] Sensors(){
 var readings=SharedSensors();
 if(readings.Take(6).Any(v=>v==null)){
     var gadget=new double?[7];
     GadgetSensors.Fill(gadget);
     for(int i=0;i<6;i++)readings[i]??=gadget[i];
 }
 return readings;
 }
 static double?[] SharedSensors(){
 var o=new double?[7];var h=OpenFileMapping(4,false,@"Global\HWiNFO_SENS_SM2");if(h==IntPtr.Zero)return o;
 try{
 var a=Bytes(h,44);if(a==null||System.Text.Encoding.ASCII.GetString(a,0,4)!="HWiS"||Math.Abs((DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds-BitConverter.ToInt64(a,12))>30)return o;
 int s=BitConverter.ToInt32(a,20),ss=BitConverter.ToInt32(a,24),sn=BitConverter.ToInt32(a,28),r=BitConverter.ToInt32(a,32),rs=BitConverter.ToInt32(a,36),rn=BitConverter.ToInt32(a,40);
 long end=Math.Max(s+(long)ss*sn,r+(long)rs*rn);if(s<44||r<44||ss<136||rs<292||sn<0||rn<0||end>8388608)return o;
 var b=Bytes(h,(int)end);if(b==null)return o;
 for(int i=0;i<44;i++)if(a[i]!=b[i])return o;
 var gpus=new Dictionary<(int Rank,int Index),double?[]>();
 var blank=new HashSet<(int Rank,int Index)>();
 for(int i=0;i<rn;i++){
 int p=r+i*rs,k=BitConverter.ToInt32(b,p+4);if(k<0||k>=sn)continue;
 string group=Name(b,s+k*ss+8),name=Name(b,p+12);
 double v=BitConverter.ToDouble(b,p+284);if(!(v>=0&&v<=150))continue;
 if(group.StartsWith("CPU [#0]")&&(name=="CPU Package"||name=="CPU (Tctl/Tdie)")&&!o[0].HasValue)o[0]=v;
 if(group.StartsWith("S.M.A.R.T.") && group.Contains("["+Environment.GetEnvironmentVariable("SystemDrive")+"]") && name=="Drive Temperature")o[4]=v;
 if(group.Contains("(Intel PCH)") && name=="PCH Temperature")o[5]=v;
 // Em placas AMD não há "(Intel PCH)": o chipset vem do sensor da placa-mãe (tipo 1 = temperatura).
 if((name=="Chipset Temperature"||name=="Chipset")&&BitConverter.ToInt32(b,p)==1&&!o[5].HasValue)o[5]=v;
 if(!TryGpuGroup(group,out var gpuKey))continue;
 // De tempos em tempos o HWiNFO mantém o grupo, mas apaga nomes e valores das leituras.
 if(name.Length==0){blank.Add(gpuKey);continue;}
 int metric=name switch {
   "GPU Core Load" when v<=100=>0,
   "GPU Temperature"=>1,
   "GPU Hot Spot Temperature" or "GPU Hotspot Temperature"=>2,
   _=>-1
 };
 if(metric<0)continue;
 if(!gpus.TryGetValue(gpuKey,out var readings))gpus.Add(gpuKey,readings=new double?[3]);
 readings[metric]??=v;
 }
 if(gpuMemory.Apply(gpus,blank,Environment.TickCount64))o[6]=1;
 // Dedicada antes da integrada; entre iguais, a que tiver mais leituras.
 var gpu=gpus.OrderBy(pair=>pair.Key.Rank).ThenByDescending(pair=>pair.Value.Count(value=>value.HasValue)).ThenBy(pair=>pair.Key.Index).FirstOrDefault().Value;
 if(gpu!=null)Array.Copy(gpu,0,o,1,3);
 }finally{CloseHandle(h);}return o;
 }
 // Até o HWiNFO 8.45 o grupo é "GPU [#n]"; a partir do 8.46 é "dGPU [#n]" ou "iGPU [#n]".
 // O rank separa placas com o mesmo índice e põe a dedicada na frente.
 internal static bool TryGpuGroup(string group,out (int Rank,int Index) key){
 key=default;
 int rank=group.StartsWith("dGPU [#",StringComparison.OrdinalIgnoreCase)?0:
   group.StartsWith("GPU [#",StringComparison.OrdinalIgnoreCase)?1:
   group.StartsWith("iGPU [#",StringComparison.OrdinalIgnoreCase)?2:-1;
 if(rank<0)return false;
 int start=group.IndexOf('#')+1,end=group.IndexOf(']',start);
 if(end<0||!int.TryParse(group.AsSpan(start,end-start),out int index))return false;
 key=(rank,index);return true;
 }
}

// O HWiNFO Gadget publica valores por usuário, sem depender da memória compartilhada.
internal static class GadgetSensors {
    [DllImport("advapi32.dll",EntryPoint="RegQueryInfoKeyW")]
    static extern int QueryInfo(Microsoft.Win32.SafeHandles.SafeRegistryHandle key,
        nint cls,nint clsLen,nint reserved,nint subkeys,nint maxSubkey,nint maxClass,
        nint values,nint maxValueName,nint maxValueData,nint security,out long lastWrite);

    internal static void Fill(double?[] output){
        try {
            using var key=Registry.CurrentUser.OpenSubKey(@"Software\HWiNFO64\VSB");
            if(key==null || QueryInfo(key.Handle,0,0,0,0,0,0,0,0,0,0,out long stamp)!=0 ||
               Math.Abs((DateTime.UtcNow.ToFileTimeUtc()-stamp)/(double)TimeSpan.TicksPerSecond)>30) return;
            Read(key,output);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) {
            // O HWiNFO pode remover a chave ao fechar os sensores.
        }
    }

    internal static void Read(RegistryKey key,double?[] output){
        var gpus=new Dictionary<(int Rank,int Index),double?[]>();
        string drive="["+Environment.GetEnvironmentVariable("SystemDrive")+"]";
        foreach(string field in key.GetValueNames()){
            if(!field.StartsWith("Sensor",StringComparison.OrdinalIgnoreCase) ||
               !int.TryParse(field.AsSpan(6),out int index))continue;
            if(key.GetValue(field) is not string group || key.GetValue("Label"+index) is not string label ||
               key.GetValue("ValueRaw"+index) is not string raw ||
               !double.TryParse(raw.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out double v) ||
               !(v>=0 && v<=150))continue;
            if(label is "Chipset" or "Chipset Temperature" or "Temperatura do chipset" or "PCH Temperature" or "Temperatura do PCH")output[5]??=v;
            if(group.StartsWith("CPU [#0]") && label is "CPU (Tctl/Tdie)" or "CPU Package")output[0]??=v;
            if(group.StartsWith("S.M.A.R.T.") && group.Contains(drive,StringComparison.OrdinalIgnoreCase) &&
               label is "Temperatura do disco" or "Drive Temperature")output[4]=v;
            if(!DesktopMetrics.TryGpuGroup(group,out var gpu))continue;
            int metric=label switch {
                "Carga do núcleo da GPU" or "GPU Core Load" when v<=100=>0,
                "Temperatura GPU" or "GPU Temperature"=>1,
                "Temperatura de ponto quente da GPU" or "GPU Hot Spot Temperature" or "GPU Hotspot Temperature"=>2,
                _=>-1
            };
            if(metric<0)continue;
            if(!gpus.TryGetValue(gpu,out var values))gpus.Add(gpu,values=new double?[3]);
            values[metric]??=v;
        }
        var selected=gpus.OrderBy(p=>p.Key.Rank).ThenByDescending(p=>p.Value.Count(v=>v.HasValue))
            .ThenBy(p=>p.Key.Index).FirstOrDefault().Value;
        if(selected!=null)Array.Copy(selected,0,output,1,3);
    }
}

// Segura a última leitura de uma GPU enquanto o HWiNFO a mostra em branco, para o bloco não piscar.
internal sealed class GpuMemory {
 internal const long KeepMs=5*60*1000;
 readonly Dictionary<(int Rank,int Index),(double?[] Values,long At)> last=[];
 // Devolve true se alguma GPU está em branco nesta leitura.
 public bool Apply(Dictionary<(int Rank,int Index),double?[]> gpus,IReadOnlySet<(int Rank,int Index)> blank,long now){
 foreach(var pair in gpus)last[pair.Key]=(pair.Value,now);
 bool any=false;
 foreach(var key in blank){
   if(gpus.ContainsKey(key))continue;
   any=true;
   gpus[key]=last.TryGetValue(key,out var seen)&&now-seen.At<=KeepMs?seen.Values:new double?[3];
 }
 return any;
 }
}

