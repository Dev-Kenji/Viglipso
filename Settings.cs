using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

internal sealed record Shortcut(string Name,string File,string? Group=null);

internal sealed record GameInstall(string Link,string Marker,long MissingSince=0);
internal sealed class Settings {
    public bool LegacyImport {get;set;}=true;
    public Dictionary<string,GameInstall> GameInstalls {get;set;}=[];
    public List<Shortcut> UninstalledGames {get;set;}=[];
    public HashSet<string> ImportedGames {get;set;}=[];
    public Place? Cidade {get;set;}
    public double Reflexo {get;set;}=100;
    public int VidroJogos {get;set;}=-1;
    public int VidroSom {get;set;}=-1;
    public double TransparenciaJogos {get;set;}=25;
    public double TransparenciaSom {get;set;}=20;
    public Dictionary<string,Finish> Overrides {get;set;}=[];
    public bool IconesBatteryHub {get;set;}=true;
    public bool GraficosAoPassar {get;set;}=true;
    public bool FixarNaAreaDeTrabalho {get;set;}
    public bool LuzDaCapa {get;set;}=true;
    public bool Cristal {get;set;}
    public bool ModoVidro {get;set;}
    public double Opacidade {get;set;}=Pulso.Opacity;
    public double Sombra {get;set;}=.23;
    public double SombraHorizontal {get;set;}
    public string CorSombra {get;set;}="#000815";
    public double Distancia {get;set;}=4;
    public double Alcance {get;set;}=16;
    public double Tamanho {get;set;}=1;
    public double Espaco {get;set;}=10;
    public double Topo {get;set;}=18;
    public double Deslocamento {get;set;}
    public string Posicao {get;set;}="Centro";
    public string Monitor {get;set;}="";
    public string Fundo {get;set;}=Pulso.Base;
    public string Texto {get;set;}="#F5FAFF";
    public List<string> Ordem {get;set;}=[];
    public Dictionary<string,bool> Visiveis {get;set;}=[];
    public List<Shortcut> Atalhos {get;set;}=[];
    public static readonly string[] Defaults=["Jogos","Codex","CPU","GPU","Memoria","Disco","Rede","Bateria","Spotify","Som","Clima"];
    public static string Label(string key)=>key switch {
        "Memoria"=>"Memória","Disco"=>"C:\\","Bateria"=>"Baterias",_=>key
    };
    public Settings Clone()=>JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(this))!;
    public void Normalize(){
        GameInstalls??=[];UninstalledGames??=[];ImportedGames??=[];Ordem??=[];Visiveis??=[];Atalhos??=[];Monitor??="";if(string.IsNullOrWhiteSpace(Cidade?.Name))Cidade=null;
        var order=Ordem.Where(Defaults.Contains).Distinct().ToList();
        if(!order.Contains("Jogos"))order.Insert(0,"Jogos");
        Ordem=order.Union(Defaults).ToList();
        // Até a 1.1 havia um grupo à parte: os atalhos dele passam a aparecer junto dos jogos.
        foreach(var old in Atalhos.Where(s=>s.Group=="ModoJogo").ToArray()){
            int at=Atalhos.IndexOf(old);
            if(Atalhos.Any(s=>s.Group!="ModoJogo"&&string.Equals(s.File,old.File,StringComparison.OrdinalIgnoreCase)))Atalhos.RemoveAt(at);
            else Atalhos[at]=old with {Group=null};
        }
        foreach(var id in Defaults)Visiveis.TryAdd(id,id!="Clima");
        Overrides??=[];
        int initial=ModoVidro?(Cristal?2:1):0;
        if(VidroJogos is <0 or >2)VidroJogos=initial;
        if(VidroSom is <0 or >2)VidroSom=initial;
        TransparenciaJogos=Math.Clamp(TransparenciaJogos,0,80);
        TransparenciaSom=Math.Clamp(TransparenciaSom,0,80);
        Opacidade=Math.Clamp(Opacidade,.05,1);
        Sombra=Math.Clamp(Sombra,0,1);
        Distancia=Math.Clamp(Distancia,-20,20);
        SombraHorizontal=Math.Clamp(SombraHorizontal,-20,20);
        Alcance=Math.Clamp(Alcance,0,30);
        Tamanho=Math.Clamp(Tamanho,.65,1.45);
        Espaco=Math.Clamp(Espaco,0,32);
    }
}

internal static class Store {
    public static readonly string DirectoryPath=AppContext.BaseDirectory;
    public static readonly string Config=Path.Combine(DirectoryPath,"Preferencias.json");
    public static Settings Load(){
        if(File.Exists(Config)){
            try{
                var saved=JsonSerializer.Deserialize<Settings>(File.ReadAllText(Config)) ?? new();
                saved.Normalize();
                return saved;
            }catch(JsonException e){
                KeepDamagedConfig(e);
            }
        }
        var settings=new Settings();
        settings.Normalize();
        settings.Visiveis["Codex"]=false;
        return settings;
    }
    static void KeepDamagedConfig(Exception error){
        Support.Record(Support.Area.Preferencias,error);
        var copy=Path.Combine(DirectoryPath,"Preferencias.corrompido.json");
        string note="Uma cópia do arquivo foi guardada em "+copy;
        try{File.Copy(Config,copy,true);}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){note="Não foi possível guardar uma cópia do arquivo.";}
        MessageBox.Show("Não foi possível ler as preferências. O painel vai abrir com o padrão."+Environment.NewLine+note,"Viglipso");
    }
    public static void Save(Settings settings){
        var temp=Config+".tmp";
        try{
            File.WriteAllText(temp,JsonSerializer.Serialize(settings,new JsonSerializerOptions{WriteIndented=true}));
            File.Move(temp,Config,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
