using System.Net.Http;
using System.Text.Json;
using System.Globalization;

internal sealed record Place(string Name,double Lat,double Lon){
    public override string ToString()=>Name;
}
internal static class Climate {
    static readonly HttpClient http=new(){Timeout=TimeSpan.FromSeconds(7)};
    public static readonly string[] States=["Todos os estados e países","AC • Acre","AL • Alagoas","AP • Amapá","AM • Amazonas","BA • Bahia","CE • Ceará","DF • Distrito Federal","ES • Espírito Santo","GO • Goiás","MA • Maranhão","MT • Mato Grosso","MS • Mato Grosso do Sul","MG • Minas Gerais","PA • Pará","PB • Paraíba","PR • Paraná","PE • Pernambuco","PI • Piauí","RJ • Rio de Janeiro","RN • Rio Grande do Norte","RS • Rio Grande do Sul","RO • Rondônia","RR • Roraima","SC • Santa Catarina","SP • São Paulo","SE • Sergipe","TO • Tocantins"];
    public static Place[] Towns(int index,out int capital){
        int[] codes=[0,12,27,16,13,29,23,53,32,52,21,51,50,31,15,25,41,26,22,33,24,43,11,14,42,35,28,17];
        string prefix=codes[index]+"|";
        using var reader=new StreamReader(typeof(Climate).Assembly.GetManifestResourceStream("Viglipso.Municipios.txt")!);
        var towns=new List<Place>();
        capital=0;
        while(reader.ReadLine() is string line){
            if(!line.StartsWith(prefix,StringComparison.Ordinal))continue;
            var fields=line.Split('|');
            if(fields[4]=="1")capital=towns.Count;
            towns.Add(new Place(fields[1]+", "+States[index][5..]+", BR",double.Parse(fields[2],CultureInfo.InvariantCulture),double.Parse(fields[3],CultureInfo.InvariantCulture)));
        }
        return towns.ToArray();
    }
    public static async Task<Place[]> Search(string query,int state=0){
        string filter=state>0?"countryCode=BR&count=100":"count=30";
        using var doc=JsonDocument.Parse(await http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?language=pt&"+filter+"&name="+Uri.EscapeDataString(query)));
        if(!doc.RootElement.TryGetProperty("results",out var results))return [];
        return results.EnumerateArray().Where(x=>state==0 || (x.TryGetProperty("admin1",out var region) &&
            CultureInfo.InvariantCulture.CompareInfo.Compare(region.GetString(),States[state][5..],CompareOptions.IgnoreNonSpace|CompareOptions.IgnoreCase)==0)).Select(x=>new Place(
            string.Join(", ",new[]{"name","admin1","country_code"}.Select(k=>x.TryGetProperty(k,out var p)?p.GetString():null).Where(s=>s!=null)),
            x.GetProperty("latitude").GetDouble(),x.GetProperty("longitude").GetDouble())).ToArray();
    }
    public static async Task<Weather> Read(Place p){
        var url=FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={p.Lat:F3}&longitude={p.Lon:F3}&current=temperature_2m,weather_code,is_day");
        using var doc=JsonDocument.Parse(await http.GetStringAsync(url));
        var data=doc.RootElement.GetProperty("current");
        return new Weather(data.GetProperty("temperature_2m").GetDouble(),data.GetProperty("weather_code").GetInt32(),data.GetProperty("is_day").GetInt32()==1);
    }
}
internal sealed record Weather(double Temperature,int Code,bool Day){
    public string Label=>Code switch{
        0=>Day?"Sol":"Céu limpo",1 or 2=>"Nuvens",3=>"Nublado",45 or 48=>"Neblina",
        >=95=>"Trovoada",71 or 73 or 75 or 77 or 85 or 86=>"Neve",>=51 and <=57=>"Garoa",_=>"Chuva"};
}
internal sealed partial class DesktopBar {
    Place? lastPlace;
    DateTime nextRead;
    bool checking;
    Weather? forecast;
    async void WeatherTick(){
        var place=current.Cidade;
        if(checking||place==null||!current.Visiveis.GetValueOrDefault("Clima"))return;
        if(place==lastPlace&&DateTime.UtcNow<nextRead)return;
        checking=true;
        if(lastPlace!=place)forecast=null; lastPlace=place;
        try{
            forecast=await Climate.Read(place);
            nextRead=DateTime.UtcNow.AddMinutes(15);
        }catch(Exception ex){Support.Record(Support.Area.Clima,ex);
            forecast=null;
            nextRead=DateTime.UtcNow.AddMinutes(5);
        }finally{checking=false;}
        if(!IsDisposed&&!Disposing&&current.Cidade==place)Render();
    }
}
