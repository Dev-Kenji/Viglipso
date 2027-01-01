using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed record Finish(string Color,int Style,double Opacity){
    internal static Finish From(Settings s)=>new(s.Fundo,s.ModoVidro?s.Cristal?2:1:0,s.Opacidade);
    internal void Apply(Settings s){
        s.Fundo=Color;s.ModoVidro=Style!=0;s.Cristal=Style==2;s.Opacidade=Opacity;
    }
    internal bool Valid()=>Style is >=0 and <=2 && Opacity is >=.05 and <=1 && ValidColor(Color);
    internal static bool ValidColor(string? value)=>value!=null&&Regex.IsMatch(value,@"^#[a-fA-F0-9]{6}\z");
}
internal sealed record ThemeProfile(int Version,Finish Base,string Text,string Shadow,double Strength,double X,double Y,double Blur,
    int Games,int Sound,double GamesAlpha,double SoundAlpha,Dictionary<string,Finish> Panels){
    internal static string Previous=>Path.Combine(Store.DirectoryPath,"Tema anterior.json");
    internal static ThemeProfile From(Settings s)=>new(1,Finish.From(s),s.Texto,s.CorSombra,s.Sombra,s.SombraHorizontal,s.Distancia,s.Alcance,
        s.VidroJogos,s.VidroSom,s.TransparenciaJogos,s.TransparenciaSom,new(s.Overrides));
    internal static void Backup(Settings s){
        string path=Previous+".tmp";
        File.WriteAllText(path,JsonSerializer.Serialize(From(s)));File.Move(path,Previous,true);
    }
    internal static void Read(string file,Settings s){
        if(new FileInfo(file).Length>65536)throw new JsonException();
        var t=JsonSerializer.Deserialize<ThemeProfile>(File.ReadAllText(file));
        if(t==null||t.Version!=1||t.Base?.Valid()!=true||!Finish.ValidColor(t.Text)||!Finish.ValidColor(t.Shadow)
            ||t.Panels==null||t.Panels.Any(p=>!Settings.Defaults.Contains(p.Key)||p.Value?.Valid()!=true)
            ||t.Games is <0 or >2||t.Sound is <0 or >2)throw new JsonException();
        t.Base.Apply(s);s.Texto=t.Text;s.CorSombra=t.Shadow;s.Sombra=t.Strength;s.Alcance=t.Blur;s.Distancia=t.Y;
        s.SombraHorizontal=t.X;s.VidroJogos=t.Games;s.VidroSom=t.Sound;s.TransparenciaSom=t.SoundAlpha;
        s.TransparenciaJogos=t.GamesAlpha;s.Overrides=t.Panels;s.Normalize();
    }
}
internal sealed partial class SettingsForm {
    readonly HashSet<int> themeDirty=[];
    Control ThemesPage(Settings initial){
        var page=ScrollPage();var rows=FormRows();page.Controls.Add(rows);
        var picker=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,ForeColor=Paper,BackColor=Canvas,Width=300};
        picker.Items.Add("Barra inteira");foreach(var id in Settings.Defaults)picker.Items.Add(Settings.Label(id));
        picker.SelectedIndex=0;
        rows.Controls.Add(SettingRow("Aplicar em",picker));
        var demo=initial.Clone();
        var sample=new StyleSample(demo){Width=655,Height=88};
        rows.Controls.Add(sample);
        string? Key()=>picker.SelectedIndex==0?null:Settings.Defaults[picker.SelectedIndex-1];
        Finish Active()=>Key() is string key&&model.Overrides.TryGetValue(key,out var f)?f:Finish.From(model);
        var line=Actions();line.Dock=DockStyle.None;line.Width=655;line.Height=201;line.WrapContents=true;
        rows.Controls.Add(line);
        var options=new Panel{Width=655,Height=61};rows.Controls.Add(options);
        void RefreshDemo(){
            Active().Apply(demo);demo.Texto=model.Texto;sample.Invalidate();
        }
        void Set(Finish f){
            if(Key() is string id)model.Overrides[id]=f;
            else{f.Apply(model);themeDirty.Add(2);}
            RefreshDemo();QueuePreview();
        }
        void Rebuild(){
            RefreshDemo();
            foreach(RoundedButton option in line.Controls){
                option.Glyph=option.Tag is Finish f && f.Color.Equals(Active().Color,StringComparison.OrdinalIgnoreCase)
                    && f.Style==Active().Style?"\uE73E":null;
                option.Invalidate();
            }
            while(options.Controls.Count>0)options.Controls[0].Dispose();
            Slider(options,"Opacidade",5,100,1,Active().Opacity*100,v=>Set(Active() with{Opacity=v/100}),"%");
        }
        foreach(var (name,color,style,alpha) in new[]{("Pulso",Pulso.Base,0,Pulso.Opacity),("Noite","#132238",0,.92),("Oceano","#103954",1,.82),("Aurora","#30294D",2,.77),("Jade","#103C3B",2,.81),
            ("Grafite","#1C1B1A",0,.96),("Âmbar","#593317",1,.88),("Rubi","#561F37",2,.85),
            ("Branco","#FFFFFF",0,1.0),("Marfim","#FFF4D8",1,.97),("Gelo","#D6F0FF",2,.98),("Original","#1A2A3F",1,.78)}){
            var finish=new Finish(color,style,alpha);
            var b=Button(name,()=>{Set(finish);Rebuild();});
            b.Tag=finish;
            b.MouseEnter+=(_,_)=>{finish.Apply(demo);sample.Invalidate();};
            b.MouseLeave+=(_,_)=>RefreshDemo();
            b.BackColor=ColorTranslator.FromHtml(color);b.ForeColor=DesktopBar.Legible(b.BackColor,Paper);line.Controls.Add(b);
        }
        line.Controls.Add(Button("Herdar",()=>{if(Key() is string key){model.Overrides.Remove(key);Rebuild();QueuePreview();}}));
        foreach(Control choice in line.Controls){
            choice.AutoSize=false;choice.Size=new Size(154,40);choice.Margin=new Padding(0,0,8,6);
        }
        picker.SelectedIndexChanged+=(_,_)=>{line.Controls[^1].Enabled=Key()!=null;Rebuild();};
        line.Controls[line.Controls.Count-1].Enabled=false;Rebuild();
        var tools=Actions();tools.Dock=DockStyle.None;tools.Width=655;rows.Controls.Add(tools);
        void LoadTheme(string path){
            try{
                ThemeProfile.Read(path,model);themeDirty.UnionWith([2,3,5]);picker.SelectedIndex=0;Rebuild();QueuePreview();
            }catch(Exception e)when(e is IOException or JsonException or UnauthorizedAccessException){MessageBox.Show(this,"Confira se o arquivo é um tema válido do Viglipso.");}
        }
        tools.Controls.Add(Button("Importar…",()=>{
            using var dlg=new OpenFileDialog{Filter="Tema do Viglipso|*.json"};
            if(dlg.ShowDialog(this)==DialogResult.OK)LoadTheme(dlg.FileName);
        }));
        tools.Controls.Add(Button("Exportar…",()=>{
            using var dlg=new SaveFileDialog{FileName="Meu tema.json",Filter="Tema do Viglipso|*.json",DefaultExt="json"};
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            try{File.WriteAllText(dlg.FileName,JsonSerializer.Serialize(ThemeProfile.From(model),new JsonSerializerOptions{WriteIndented=true}));}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException){MessageBox.Show(this,e.Message);}
        }));
        var restore=Button("Tema anterior",()=>LoadTheme(ThemeProfile.Previous));
        restore.Enabled=File.Exists(ThemeProfile.Previous);tools.Controls.Add(restore);
        page.VisibleChanged+=(_,_)=>{if(page.Visible&&!page.Disposing)Rebuild();};
        return page;
    }
}
