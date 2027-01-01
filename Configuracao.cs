using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.Json;

internal static class Program {
    [STAThread]
    static void Main(string[] args){
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var instance=new Mutex(true,@"Local\ViglipsoCompilado",out bool first);
        using var configureEvent=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ViglipsoConfigurar");
        if(!first){
            if(args.Contains("--configurar"))configureEvent.Set();
            return;
        }
        try{
            var config=Store.Load();
            if(args.Contains("--diagnostico")){
                using var source=new Sampler();
                source.Read();
                Thread.Sleep(1100);
                var report=new {Blocos=config.Ordem,Atalhos=config.Atalhos.Count,Leituras=source.Read()};
                Console.WriteLine(JsonSerializer.Serialize(report));
                File.WriteAllText(Path.Combine(Store.DirectoryPath,"Diagnostico.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
                return;
            }
            using var panel=new DesktopBar(config,configureEvent);
            if(args.Contains("--configurar")) panel.Shown+=(_,_)=>panel.Configure();
            Application.Run(panel);
            if(panel.LostDesktop){instance.Dispose();DesktopBar.Reopen();}
        }catch(Exception error){
            File.WriteAllText(Path.Combine(Store.DirectoryPath,"erro.log"),error.ToString());
            MessageBox.Show(error.Message,"Viglipso",MessageBoxButtons.OK,MessageBoxIcon.Error);
        }
    }
}

internal sealed partial class SettingsForm : Form {
    internal Action ShowGames {get; private set;}=null!;
    static readonly Color Paper=Color.FromArgb(234,238,245), Canvas=Color.FromArgb(12,21,34),
        Surface=Color.FromArgb(18,31,48), Line=Color.FromArgb(28,45,65), Accent=Color.FromArgb(139,205,255);
    readonly Settings model;
    readonly Label summary=new(){Dock=DockStyle.Right,Width=390,TextAlign=ContentAlignment.MiddleRight,ForeColor=Color.FromArgb(164,205,225)};
    readonly List<Control> samples=[];
    void UpdateSummary(){
        summary.Text=$"{model.Ordem.Count(id=>model.Visiveis[id])} de {model.Ordem.Count} visíveis    ·    {model.Atalhos.Count} atalhos";
        foreach(var sample in samples)sample.Invalidate();
    }
    Control Sample(){
        var sample=new StyleSample(model){Width=655,Height=108,Margin=new Padding(0,0,0,14)};
        samples.Add(sample);
        return sample;
    }
    readonly Action<Settings> preview;
    readonly Action<Settings> save;
    readonly FlowLayoutPanel panels=new(){Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,
        WrapContents=false,AutoScroll=true,BackColor=Surface,Padding=new Padding(0,2,8,0)};
    string? selectedPanel;
    readonly ListView shortcuts=new();
    readonly System.Windows.Forms.Timer previewDelay=new(){Interval=90};
    readonly CheckBox live=new(){Text="Prévia ao vivo",Checked=true,AutoSize=true};
    readonly CheckBox startWithWindows=new(){Text="Iniciar com o Windows",AutoSize=true};
    public bool Saved {get;private set;}
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint window,int attribute,ref int value,int size);
    protected override void OnHandleCreated(EventArgs e){
        base.OnHandleCreated(e);
        int dark=1;
        DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
        int caption=ColorTranslator.ToWin32(Canvas);
        DwmSetWindowAttribute(Handle,35,ref caption,sizeof(int));
    }
    void QueuePreview(){
        UpdateSummary();if(!live.Checked)return;
        previewDelay.Stop();previewDelay.Start();
    }
    public SettingsForm(Settings current, Action<Settings> apply, Action<Settings> persist){
        model=current.Clone();preview=apply;save=persist;
        startWithWindows.Checked=Startup.Enabled;
        Icon=System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Text="Personalizar painéis";Font=new Font("Segoe UI",10F);BackColor=Canvas;ForeColor=Paper;
        StartPosition=FormStartPosition.CenterScreen;
        Size=new(1040,864);MinimumSize=new(968,710);
        previewDelay.Tick+=(_,_)=>{
            previewDelay.Stop();
            model.Normalize();
            if(live.Checked)preview(model.Clone());
        };
        FormClosed+=(_,_)=>previewDelay.Dispose();
        var outer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(18)};
        outer.RowStyles.Add(new(SizeType.Absolute,57));
        outer.RowStyles.Add(new(SizeType.Percent,100));
        outer.RowStyles.Add(new(SizeType.Absolute,66));
        var header=new Panel{Dock=DockStyle.Fill,Margin=new Padding(2,0,12,10)};
        header.Controls.Add(new Label{Text="Viglipso",Font=new Font("Segoe UI Semibold",17F),
            Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft});
        header.Controls.Add(new Label{Text="\uECA5",Font=new Font("Segoe Fluent Icons",17F),Width=48,
            ForeColor=Accent,Dock=DockStyle.Left,TextAlign=ContentAlignment.MiddleLeft});
        header.Controls.Add(summary);
        outer.Controls.Add(header,0,0);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,Margin=new Padding(0)};
        layout.ColumnStyles.Add(new(SizeType.Absolute,212));
        layout.ColumnStyles.Add(new(SizeType.Percent,100));
        var nav=new FlowLayoutPanel{AutoScroll=true,Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,
            BackColor=Surface,Padding=new Padding(10,14,8,8),Margin=new Padding(0,0,12,0)};
        var section=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,BackColor=Surface,Padding=new Padding(22,14,18,14)};
        section.RowStyles.Add(new(SizeType.Absolute,40));section.RowStyles.Add(new(SizeType.Absolute,39));
        section.RowStyles.Add(new(SizeType.Percent,100));
        var sectionTitle=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI Semibold",15F)};
        var description=new Label{Dock=DockStyle.Fill,ForeColor=Color.FromArgb(174,183,201),TextAlign=ContentAlignment.TopLeft};
        var panelBody=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0)};
        section.Controls.Add(sectionTitle,0,0);section.Controls.Add(description,0,1);section.Controls.Add(panelBody,0,2);
        layout.Controls.Add(nav,0,0);layout.Controls.Add(section,1,0);outer.Controls.Add(layout,0,1);
        var sections=new (string Name,string Description,Control View)[]{
            ("Geral","Configure a inicialização e o comportamento da barra.",GeneralPage()),
            ("Painéis","Escolha quais blocos aparecem e em que ordem.",PanelsPage()),
            ("Aparência","Ajuste as cores, a transparência e o tamanho dos blocos.",AppearancePage()),
            ("Sombra","Ajuste a cor, a intensidade, a distância e o desfoque.",ShadowPage()),
            ("Posição","Posicione os blocos na área de trabalho.",PositionPage()),
            ("Menus","Ajuste cada menu separadamente. Aplique e reabra o menu para conferir.",MenusPage()),
            ("Temas","Escolha um visual para a barra inteira ou para um bloco.",ThemesPage(current)),
            ("Atalhos","Adicione, renomeie, remova ou reordene os ícones.",ShortcutsPage()),
            ("Suporte","Escolha um formulário ou revise o diagnóstico antes de compartilhar.",SupportPage())
        };
        FormClosed+=(_,_)=>{foreach(var item in sections)item.View.Dispose();};
        var navigation=new List<Button>();
        string[] glyphs=["\uE713","\uECA5","\uE790","\uE793","\uE8B0","\uE700","\uE771","\uE71B","\uE897"];
        nav.SizeChanged+=(_,_)=>Round(nav);
        section.SizeChanged+=(_,_)=>Round(section);
        var searchBox=new Panel{Size=new(177,38),Margin=new Padding(0,0,0,8),BackColor=Line};
        Round(searchBox);
        var search=new TextBox{AccessibleName="Buscar configurações",PlaceholderText="Buscar   Ctrl+K",
            BorderStyle=BorderStyle.None,BackColor=Line,ForeColor=Paper,Location=new(37,8),Width=135};
        searchBox.Controls.Add(new Label{Text="\uE721",Font=new Font("Segoe Fluent Icons",10F),ForeColor=Accent,
            Size=new(36,38),TextAlign=ContentAlignment.MiddleCenter});
        searchBox.Controls.Add(search);nav.Controls.Add(searchBox);
        searchBox.Click+=(_,_)=>search.Focus();
        string[] tags=["windows início inicialização gráficos histórico clima cidade tempo","spotify música som volume bateria cpu gpu disco rede memória codex",
            "vidro glass opacidade fonte altura largura","blur desfoque horizontal vertical","alinhamento margem deslocamento monitor tela",
            "jogos som vidro glass transparência","paleta claro escuro branco","jogos adicionar remover ícones","ajuda erro suporte diagnóstico feedback sugestão github atualização"];
        var groups=new List<Label>();
        void SelectSection(int index){
            panelBody.SuspendLayout();
            panelBody.Controls.Clear();
            if(themeDirty.Remove(index)){
                var old=sections[index].View;

                old.Dispose();samples.RemoveAll(x=>x.IsDisposed);
                sections[index].View=index switch{2=>AppearancePage(),3=>ShadowPage(),_=>MenusPage()};
            }
            panelBody.Controls.Add(sections[index].View);
            panelBody.ResumeLayout();
            if(sections[index].Name=="Atalhos" && shortcuts.Items.Count==0)FillShortcuts();
            sectionTitle.Text=index==8?"Ajuda e suporte":sections[index].Name;description.Text=sections[index].Description;
            for(int i=0;i<navigation.Count;i++){
                navigation[i].BackColor=i==index?Color.FromArgb(33,65,95):Surface;
                navigation[i].ForeColor=i==index?Color.FromArgb(165,220,255):Paper;
            }
        }
        for(int i=0;i<sections.Length;i++){
            int index=i;
            if(i is 0 or 2 or 7){
                var heading=new Label{Text=i==0?"SISTEMA":i==2?"VISUAL":"BIBLIOTECA",ForeColor=Color.FromArgb(143,169,195),
                    Font=new Font("Segoe UI Semibold",8F),TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(10,0,0,0),
                    Margin=Padding.Empty,Size=new(174,31)};
                groups.Add(heading);nav.Controls.Add(heading);
            }
            var entry=Button(sections[i].Name,()=>{search.Clear();SelectSection(index);});
            ((RoundedButton)entry).Glyph=glyphs[i];entry.AutoSize=false;entry.Size=new(177,43);entry.TextAlign=ContentAlignment.MiddleLeft;
            entry.Margin=new Padding(0,0,0,5);navigation.Add(entry);nav.Controls.Add(entry);
        }
        var empty=new Label{Text="Nenhuma seção encontrada",Size=new(170,54),Visible=false,ForeColor=Accent};
        nav.Controls.Add(empty);
        int firstMatch=-1;
        search.TextChanged+=(_,_)=>{
            var term=search.Text.Trim();
            nav.SuspendLayout();
            firstMatch=-1;
            foreach(var heading in groups)heading.Visible=term.Length==0;
            for(int i=0;i<sections.Length;i++){
                var item=sections[i];
                bool match=System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(
                    $"{item.Name} {tags[i]} {item.Description}",term,
                    System.Globalization.CompareOptions.IgnoreCase|System.Globalization.CompareOptions.IgnoreNonSpace)>=0;
                navigation[i].Visible=match;
                if(match && firstMatch<0)firstMatch=i;
            }
            empty.Visible=firstMatch<0;
            nav.ResumeLayout();
        };
        KeyPreview=true;
        KeyDown+=(_,e)=>{
            if(e.Control && e.KeyCode==Keys.K){search.Focus();search.SelectAll();e.SuppressKeyPress=true;}
        };
        search.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Escape){search.Clear();e.SuppressKeyPress=true;}
            if(e.KeyCode==Keys.Enter){
                e.SuppressKeyPress=true;
                if(firstMatch>=0 && search.Text.Trim().Length>0){
                    int target=firstMatch;search.Clear();SelectSection(target);navigation[target].Focus();
                }
            }
        };
        ShowGames=()=>{search.Clear();SelectSection(Array.FindIndex(sections,s=>s.Name=="Atalhos"));shortcuts.Focus();};
        SelectSection(1);UpdateSummary();previewDelay.Stop();Shown+=(_,_)=>navigation[1].Focus();
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,8,0,0)};
        actions.Controls.Add(Button("Salvar e fechar",()=>{
            try{model.Normalize();ThemeProfile.Backup(current);save(model.Clone());Startup.Set(startWithWindows.Checked);Saved=true;Close();}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException){Support.Record(Support.Area.Preferencias,e);MessageBox.Show(this,e.Message,"Salvar preferências");}
        },true));
        var notice=new System.Windows.Forms.Timer{Interval=2200};
        notice.Tick+=(_,_)=>{notice.Stop();UpdateSummary();};
        FormClosed+=(_,_)=>notice.Dispose();
        actions.Controls.Add(Button("Aplicar",()=>{
            model.Normalize();preview(model.Clone());
            summary.Text="Prévia aplicada. Salve para manter.";
            notice.Stop();notice.Start();
        }));
        actions.Controls.Add(Button("Cancelar",Close));
        var footer=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0)};
        live.ForeColor=Paper;
        live.Location=new Point(0,16);
        live.CheckedChanged+=(_,_)=>QueuePreview();
        actions.FlowDirection=FlowDirection.RightToLeft;actions.AutoSize=true;actions.Dock=DockStyle.Right;actions.WrapContents=false;
        footer.Controls.Add(actions);footer.Controls.Add(live);
        outer.Controls.Add(footer,0,2);
        Controls.Add(outer);
    }
    static Button Button(string label,Action click,bool primary=false){
        var b=new RoundedButton{Text=label,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,
            Padding=new Padding(10,3,10,3),Margin=new Padding(0,0,8,0),FlatStyle=FlatStyle.Flat,
            BackColor=primary?Accent:Line,ForeColor=primary?Canvas:Paper};
        b.FlatAppearance.BorderSize=0;b.Click+=(_,_)=>click();return b;
    }
    static FlowLayoutPanel Actions()=>new(){Dock=DockStyle.Bottom,Height=62,Padding=new Padding(0,10,0,0)};
    static Panel ScrollPage()=>new(){Dock=DockStyle.Fill,AutoScroll=true,BackColor=Surface};
    static void StyleList(ListView list){
        list.Dock=DockStyle.Fill;list.View=View.Details;list.FullRowSelect=true;list.HideSelection=false;
        list.MultiSelect=false;list.HeaderStyle=ColumnHeaderStyle.None;list.BackColor=Canvas;
        list.ForeColor=Paper;list.BorderStyle=BorderStyle.None;
    }
    Control PanelsPage(){
        var host=new Panel{Dock=DockStyle.Fill};
        selectedPanel=model.Ordem.FirstOrDefault();
        var actions=Actions();
        actions.Controls.Add(Button("↑  Subir",()=>MovePanel(-1)));
        actions.Controls.Add(Button("↓  Descer",()=>MovePanel(1)));
        host.Controls.Add(panels);host.Controls.Add(actions);
        panels.SizeChanged+=(_,_)=>ResizePanelRows();
        FillPanels();
        return host;
    }
    void ResizePanelRows(){
        int width=Math.Max(80,panels.ClientSize.Width-10);
        foreach(Control row in panels.Controls)row.Width=width;
    }
    void FillPanels(){
        panels.SuspendLayout();
        foreach(Control previous in panels.Controls.Cast<Control>().ToArray()){panels.Controls.Remove(previous);previous.Dispose();}
        foreach(var id in model.Ordem){
            var (glyph,details)=id switch{
                "Spotify"=>("\uE8D6","Música e reprodução"), "Codex"=>("\uE943","Limite de uso"),
                "Jogos"=>("\uE7FC","Biblioteca de jogos"),
                "CPU"=>("\uE950","Processador e chipset"), "GPU"=>("\uE7F4","Placa de vídeo e hotspot"),
                "Memoria"=>("\uE964","Uso de RAM"),"Disco"=>("\uEDA2","Temperatura, leitura e gravação"),
                "Clima"=>("\uE9CA","Cidade em Geral • Open-Meteo"),
                "Rede"=>("\uE839","Download e upload"),"Bateria"=>("\uE83F","Dispositivos sem fio"),
                _=>("\uE767","Volume e saída de áudio")};
            var row=new TableLayoutPanel{ColumnCount=4,RowCount=1,Height=38,Margin=new Padding(0,0,0,3),
                BackColor=id==selectedPanel?Color.FromArgb(33,65,95):Color.FromArgb(24,40,59)};
            row.ColumnStyles.Add(new(SizeType.Absolute,46));row.ColumnStyles.Add(new(SizeType.Absolute,156));
            row.ColumnStyles.Add(new(SizeType.Percent,100));row.ColumnStyles.Add(new(SizeType.Absolute,58));
            var symbol=new Label{Text=glyph,Dock=DockStyle.Fill,Font=new Font("Segoe Fluent Icons",11F),TextAlign=ContentAlignment.MiddleCenter,ForeColor=id=="Spotify"?Color.FromArgb(140,222,192):Accent};
            var detail=new Label{Text=details,Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(169,191,213)};
            row.SizeChanged+=(_,_)=>Round(row);
            var label=new Label{Text=Settings.Label(id),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,
                ForeColor=id==selectedPanel?Color.FromArgb(165,220,255):Paper,Padding=new Padding(0)};
            foreach(Control child in new Control[]{label,symbol,detail}){child.Cursor=Cursors.Hand;child.Click+=(_,_)=>{selectedPanel=id;FillPanels();};}
            row.Click+=(_,_)=>{selectedPanel=id;FillPanels();};
            var toggle=new MiniSwitch{Checked=model.Visiveis[id],AccessibleName="Mostrar "+Settings.Label(id),Dock=DockStyle.Fill,Margin=new Padding(4,8,9,8)};
            toggle.CheckedChanged+=(_,_)=>{model.Visiveis[id]=toggle.Checked;QueuePreview();};
            row.Controls.Add(symbol,0,0);row.Controls.Add(label,1,0);row.Controls.Add(detail,2,0);row.Controls.Add(toggle,3,0);
            panels.Controls.Add(row);
        }
        ResizePanelRows();panels.ResumeLayout();
    }
    void MovePanel(int delta){
        if(selectedPanel==null)return;
        int from=model.Ordem.IndexOf(selectedPanel),to=from+delta;
        if(from<0||to<0||to>=model.Ordem.Count)return;
        (model.Ordem[from],model.Ordem[to])=(model.Ordem[to],model.Ordem[from]);
        FillPanels();
        panels.ScrollControlIntoView(panels.Controls[to]);
        QueuePreview();
    }
    static FlowLayoutPanel FormRows()=>new(){Dock=DockStyle.Top,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true};
    static void Round(Control control){
        if(control.Width<22||control.Height<22)return;
        using var shape=RoundedButton.Rounded(control.ClientRectangle,11);
        control.Region=new Region(shape);
    }
    static Panel SettingRow(string name,Control control){
        var row=new Panel{Width=655,Height=54,Margin=new Padding(0,0,0,7),BackColor=Line};
        using var shape=RoundedButton.Rounded(row.ClientRectangle,11);
        row.Region=new Region(shape);
        row.Controls.Add(new Label{Text=name,Location=new(14,0),Size=new(226,54),
            TextAlign=ContentAlignment.MiddleLeft,ForeColor=Paper});
        control.Location=new Point(250,7);
        row.Controls.Add(control);
        return row;
    }
    void Slider(Control parent,string label,double min,double max,double step,double value,Action<double> change,string suffix=""){
        var control=new Panel{Width=350,Height=40,BackColor=Line};
        var slider=new VolumeSlider{Minimum=(int)Math.Round(min/step),Maximum=(int)Math.Round(max/step),
            Width=252,Height=40,BackColor=Line,AccessibleName=label,AccentColor=Accent};
        slider.Value=(int)Math.Round(value/step);
        slider.Width=230;
        var input=new TextBox{
            Location=new(236,6),Width=68,TextAlign=HorizontalAlignment.Right,
            BackColor=Canvas,ForeColor=Paper,BorderStyle=BorderStyle.FixedSingle,
            AccessibleName=label+" em "+suffix.Trim(),Text=value.ToString("0.##")
        };
        var unit=new Label{Location=new(307,0),Size=new(40,40),Text=suffix.Trim(),
            TextAlign=ContentAlignment.MiddleLeft,ForeColor=Paper};
        string accepted=input.Text;
        input.Enter+=(_,_)=>input.SelectAll();
        input.TextChanged+=(_,_)=>{
            var raw=input.Text.Trim().Replace(',','.');
            if(!double.TryParse(raw,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var number)
                ||!double.IsFinite(number)||number<min||number>max){input.ForeColor=Color.LightSalmon;return;}
            input.ForeColor=Paper;
            number=Math.Clamp(Math.Round(number/step)*step,min,max);
            slider.Value=(int)Math.Round(number/step);
            accepted=number.ToString("0.##");
            change(number);
            QueuePreview();
        };
        input.Leave+=(_,_)=>input.Text=accepted;
        input.KeyDown+=(_,e)=>{
            if(e.KeyCode is Keys.Up or Keys.Down){
                e.SuppressKeyPress=true;
                slider.Value+=e.KeyCode==Keys.Up?1:-1;
                input.Text=(slider.Value*step).ToString("0.##");input.SelectAll();return;
            }
            if(e.KeyCode!=Keys.Enter)return;
            e.SuppressKeyPress=true;
            input.Text=accepted;
            input.SelectAll();
        };
        slider.Scroll+=(_,_)=>input.Text=(slider.Value*step).ToString("0.##");
        control.Controls.AddRange([slider,input,unit]);
        parent.Controls.Add(SettingRow(label,control));
    }
    void ColorRow(Control parent,string title,string value,Action<string> set){
        var item=Button(value,()=>{});item.BackColor=Surface;item.AutoSize=false;item.Size=new Size(164,40);
        ((RoundedButton)item).ShowColor=true;
        item.Click+=(_,_)=>{
            using var picker=new ColorDialog{Color=ColorTranslator.FromHtml(item.Text),FullOpen=true};
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            item.Text=ColorTranslator.ToHtml(picker.Color);set(item.Text);QueuePreview();
        };
        parent.Controls.Add(SettingRow(title,item));
    }
    Control MenusPage(){
        var page=ScrollPage();var rows=FormRows();
        void Section(string name,int mode,Action<int> set,double transparency,Action<double> adjust){
            rows.Controls.Add(new Label{Text=name,Width=645,Height=44,ForeColor=Accent,Font=new Font("Segoe UI Semibold",12F),TextAlign=ContentAlignment.MiddleLeft});
            var styles=new FlowLayoutPanel{Width=394,Height=43,WrapContents=false};
            var buttons=new List<Button>();
            void PaintChoices(int value){
                for(int i=0;i<buttons.Count;i++){
                    buttons[i].BackColor=i==value?Accent:Surface;
                    buttons[i].ForeColor=i==value?Canvas:Paper;
                }
            }
            foreach(string caption in new[]{"Clássico","Vidro","Vidro cristal"}){
                int i=buttons.Count;
                var button=Button(caption,()=>{set(i);PaintChoices(i);QueuePreview();});
                button.AutoSize=false;button.Size=new(i==2?142:108,39);
                buttons.Add(button);styles.Controls.Add(button);
            }
            PaintChoices(mode);
            rows.Controls.Add(SettingRow("Acabamento",styles));
            Slider(rows,"Transparência",0,80,1,transparency,adjust,"%");
        }
        Section("Jogos",model.VidroJogos,i=>model.VidroJogos=i,model.TransparenciaJogos,v=>model.TransparenciaJogos=v);
        Section("Som",model.VidroSom,i=>model.VidroSom=i,model.TransparenciaSom,v=>model.TransparenciaSom=v);
        var icons=new FlowLayoutPanel{Width=390,Height=42,WrapContents=false};
        void SelectIcons(bool original){
            model.IconesBatteryHub=original;
            for(int i=0;i<2;i++){
                bool selected=(i==0)==original;
                icons.Controls[i].BackColor=selected?Accent:Surface;
                icons.Controls[i].ForeColor=selected?Canvas:Paper;
            }
        }
        icons.Controls.Add(Button("Battery Hub",()=>{SelectIcons(true);QueuePreview();}));
        icons.Controls.Add(Button("Autorais",()=>{SelectIcons(false);QueuePreview();}));
        SelectIcons(model.IconesBatteryHub);
        rows.Controls.Add(SettingRow("Ícones de bateria",icons));
        page.Controls.Add(rows);return page;
    }
    Control AppearancePage(){
        var page=ScrollPage();var rows=FormRows();rows.Controls.Add(Sample());
        var styles=new FlowLayoutPanel{Width=385,Height=42,WrapContents=false};
        var choices=new List<Button>();
        void SelectStyle(int index){
            model.ModoVidro=index!=0;
            model.Cristal=index==2;
            for(int n=0;n<choices.Count;n++){
                choices[n].BackColor=n==index?Accent:Surface;
                choices[n].ForeColor=n==index?Canvas:Paper;
            }
            QueuePreview();
        }
        foreach(string name in new[]{"Clássico","Vidro","Vidro cristal"}){
            int index=choices.Count;
            var choice=Button(name,()=>SelectStyle(index));
            choice.AutoSize=false;
            choice.Size=new Size(index==2?142:108,39);
            choices.Add(choice);
            styles.Controls.Add(choice);
        }
        SelectStyle(model.ModoVidro?(model.Cristal?2:1):0);
        rows.Controls.Add(SettingRow("Acabamento",styles));
        Slider(rows,"Reflexo do cristal",0,150,1,model.Reflexo,v=>model.Reflexo=v,"%");
        ColorRow(rows,"Fundo",model.Fundo,v=>model.Fundo=v);
        ColorRow(rows,"Texto",model.Texto,v=>model.Texto=v);
        Slider(rows,"Opacidade do fundo",5,100,1,model.Opacidade*100,v=>model.Opacidade=v/100,"%");
        Slider(rows,"Tamanho",65,145,1,model.Tamanho*100,v=>model.Tamanho=v/100,"%");
        Slider(rows,"Espaço entre blocos",0,32,1,model.Espaco,v=>model.Espaco=v," px");
        page.Controls.Add(rows);return page;
    }
    Control ShadowPage(){
        var page=ScrollPage();var rows=FormRows();rows.Controls.Add(Sample());
        ColorRow(rows,"Cor da sombra",model.CorSombra,v=>model.CorSombra=v);
        Slider(rows,"Intensidade da sombra",0,100,1,model.Sombra*100,v=>model.Sombra=v/100,"%");
        Slider(rows,"Sombra horizontal",-20,20,1,model.SombraHorizontal,v=>model.SombraHorizontal=v," px");
        Slider(rows,"Sombra vertical",-20,20,1,model.Distancia,v=>model.Distancia=v," px");
        Slider(rows,"Desfoque",0,30,1,model.Alcance,v=>model.Alcance=v," px");
        page.Controls.Add(rows);return page;
    }
    Button UpdateButton(){
        var update=Button("Verificar atualização",()=>{});
        update.Click+=async (_,_)=>{
            update.Enabled=false;
            try{
                using var client=new System.Net.Http.HttpClient{Timeout=TimeSpan.FromSeconds(8)};
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Viglipso/1.2");
                using var release=JsonDocument.Parse(await client.GetStringAsync("https://api.github.com/repos/Dev-Kenji/Viglipso/releases/latest"));
                var tag=release.RootElement.GetProperty("tag_name").GetString();
                if(!Version.TryParse(tag?.TrimStart('v'),out var remote))throw new FormatException();
                if(update.IsDisposed)return;
                if(remote>new Version(1,2,2)){
                    if(MessageBox.Show(this,$"Versão {tag} disponível. Abrir o GitHub?","Atualização",MessageBoxButtons.YesNo)==DialogResult.Yes)
                        Process.Start(new ProcessStartInfo("https://github.com/Dev-Kenji/Viglipso/releases/latest"){UseShellExecute=true})?.Dispose();
                }else MessageBox.Show(this,$"Nenhuma versão mais recente. Última publicação no GitHub • {tag}","Viglipso");
            }catch(Exception){if(!update.IsDisposed)MessageBox.Show(this,"Não foi possível consultar o GitHub.");}
            finally{if(!update.IsDisposed)update.Enabled=true;}
        };
        return update;
    }
    Control GeneralPage(){
        var page=ScrollPage();
        var rows=FormRows();rows.Controls.Add(Sample());
        startWithWindows.ForeColor=Paper;
        startWithWindows.Padding=new Padding(0,6,0,0);
        rows.Controls.Add(SettingRow("Inicialização",startWithWindows));
        var graphs=new MiniSwitch{Width=44,Height=40,Checked=model.GraficosAoPassar,AccessibleName="Gráficos ao passar o mouse sobre CPU e GPU"};
        graphs.CheckedChanged+=(_,_)=>{model.GraficosAoPassar=graphs.Checked;QueuePreview();};
        rows.Controls.Add(SettingRow("Gráficos de CPU e GPU",graphs));
        var pin=new MiniSwitch{Width=44,Height=40,Checked=model.FixarNaAreaDeTrabalho,AccessibleName="Manter o painel visível ao usar Win+D"};
        pin.CheckedChanged+=(_,_)=>{model.FixarNaAreaDeTrabalho=pin.Checked;QueuePreview();};
        rows.Controls.Add(SettingRow("Visível no Win+D",pin));
        var coverLight=new MiniSwitch{Width=44,Height=40,Checked=model.LuzDaCapa,AccessibleName="Luz da capa no Spotify"};
        coverLight.CheckedChanged+=(_,_)=>{model.LuzDaCapa=coverLight.Checked;QueuePreview();};
        rows.Controls.Add(SettingRow("Luz da capa",coverLight));
        var city=new TextBox{Width=222,BackColor=Canvas,ForeColor=Paper,Text=model.Cidade?.Name.Split(',')[0]??"",MaxLength=100};
        var places=new ComboBox{Width=372,DropDownStyle=ComboBoxStyle.DropDownList,DropDownWidth=460};
        if(model.Cidade!=null){places.Items.Add(model.Cidade);places.SelectedIndex=0;}
        var note=new Label{Text="Open-Meteo recebe a cidade na busca e as coordenadas com Clima ativo. Ative em Painéis.",AutoSize=true,MaximumSize=new Size(630,0),ForeColor=Accent};
        places.SelectionChangeCommitted+=(_,_)=>{model.Cidade=places.SelectedItem as Place;QueuePreview();};
        var uf=new ComboBox{Width=372,DropDownStyle=ComboBoxStyle.DropDownList};
        uf.Items.AddRange(Climate.States);
        uf.SelectedIndex=Math.Max(0,Array.FindIndex(Climate.States,s=>model.Cidade?.Name.EndsWith(", "+s[5..]+", BR")==true));
        var find=Button("Buscar",()=>{});
        find.Click+=async (_,_)=>{
            if(city.Text.Trim().Length<2){note.Text="Digite pelo menos duas letras.";return;}
            find.Enabled=uf.Enabled=city.Enabled=false;
            try{
                var hits=await Climate.Search(city.Text.Trim(),uf.SelectedIndex);
                if(places.IsDisposed)return;
                places.Items.Clear();places.Items.AddRange(hits);
                note.Text=hits.Length==0?"Cidade não encontrada.":"Escolha uma cidade na lista e ative Clima em Painéis. Dados de Open-Meteo.";
                if(hits.Length>0)places.DroppedDown=true;
            }catch(Exception){if(!note.IsDisposed)note.Text="Busca indisponível. Tente novamente.";}
            finally{if(!find.IsDisposed)find.Enabled=uf.Enabled=city.Enabled=true;}
        };
        var search=new FlowLayoutPanel{Width=389,Height=40};
        search.Controls.AddRange([city,find]);
        rows.Controls.Add(SettingRow("Clima • estado (UF)",uf));
        var searchRow=SettingRow("Busca mundial",search);
        rows.Controls.Add(searchRow);
        rows.Controls.Add(SettingRow("Cidade",places));
        places.BackColor=uf.BackColor=Canvas;
        places.ForeColor=uf.ForeColor=Paper;
        places.FlatStyle=uf.FlatStyle=FlatStyle.Flat;
        places.MaxDropDownItems=12;
        void LoadTowns(bool initial){
            searchRow.Visible=uf.SelectedIndex==0;
            if(uf.SelectedIndex<=0){
                note.Text="Busque uma cidade ou escolha a UF para listar os municípios. Dados do Open-Meteo.";
                return;
            }
            var towns=Climate.Towns(uf.SelectedIndex,out int capital);
            places.BeginUpdate();
            try{
                places.Items.Clear();
                places.Items.AddRange(towns);
                int saved=initial?Array.FindIndex(towns,t=>t.Name==model.Cidade?.Name):-1;
                if(initial&&saved<0&&model.Cidade!=null)saved=places.Items.Add(model.Cidade);
                places.SelectedIndex=saved>=0?saved:capital;
            }finally{places.EndUpdate();}
            note.Text="A capital é a opção inicial. Escolha outro município se preferir. Clima ativo envia coordenadas ao Open-Meteo.";
            if(!initial){model.Cidade=(Place?)places.SelectedItem;QueuePreview();}
        }
        uf.SelectedIndexChanged+=(_,_)=>LoadTowns(false);
        LoadTowns(true);
        rows.Controls.Add(note);
        var update=UpdateButton();
        rows.Controls.Add(SettingRow("Viglipso 1.2.3",update));
        page.Controls.Add(rows);
        return page;
    }
    Control PositionPage(){
        var page=ScrollPage();var rows=FormRows();rows.Controls.Add(Sample());
        var align=new FlowLayoutPanel{Width=388,Height=42,WrapContents=false};
        void SelectAlignment(string value){
            model.Posicao=value;
            foreach(Button b in align.Controls){
                b.BackColor=b.Text==value?Accent:Surface;
                b.ForeColor=b.Text==value?Canvas:Paper;
            }
            QueuePreview();
        }
        foreach(string name in new[]{"Esquerda","Centro","Direita"}){
            var button=Button(name,()=>SelectAlignment(name));
            button.AutoSize=false;button.Size=new Size(117,39);
            align.Controls.Add(button);
        }
        SelectAlignment(model.Posicao);
        var monitor=new ComboBox{Width=300,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Canvas,ForeColor=Paper,AccessibleName="Monitor da barra"};
        var screens=Screen.AllScreens;
        var ids=new List<string>{""};
        monitor.Items.Add("Principal");
        for(int i=0;i<screens.Length;i++){
            ids.Add(screens[i].DeviceName);
            monitor.Items.Add($"Monitor {i+1} • {screens[i].Bounds.Width} × {screens[i].Bounds.Height}{(screens[i].Primary?" (principal)":"")}");
        }
        if(model.Monitor.Length>0&&!ids.Contains(model.Monitor)){ids.Add(model.Monitor);monitor.Items.Add("Monitor desconectado");}
        monitor.SelectedIndex=Math.Max(0,ids.IndexOf(model.Monitor));
        monitor.SelectedIndexChanged+=(_,_)=>{model.Monitor=ids[monitor.SelectedIndex];QueuePreview();};
        rows.Controls.Add(SettingRow("Monitor",monitor));
        rows.Controls.Add(SettingRow("Alinhamento",align));
        Slider(rows,"Deslocamento horizontal",-950,950,1,model.Deslocamento,v=>model.Deslocamento=v," px");
        Slider(rows,"Margem superior",0,650,1,model.Topo,v=>model.Topo=v," px");
        page.Controls.Add(rows);return page;
    }
    Control ShortcutsPage(){
        var host=new Panel{Dock=DockStyle.Fill};
        var shortcutImages=new ImageList{ImageSize=new Size(26,26),ColorDepth=ColorDepth.Depth32Bit};
        shortcuts.SmallImageList=shortcutImages;
        host.Disposed+=(_,_)=>shortcutImages.Dispose();
        StyleList(shortcuts);shortcuts.Columns.Add("Atalho",610);shortcuts.ShowItemToolTips=true;shortcuts.SizeChanged+=(_,_)=>shortcuts.Columns[0].Width=Math.Max(100,shortcuts.ClientSize.Width-4);
        var actions=Actions();
        actions.Controls.Add(Button("Adicionar…",AddShortcut));
        actions.Controls.Add(Button("Renomear",RenameShortcut));
        actions.Controls.Add(Button("Remover",()=>{
            if(shortcuts.SelectedItems.Count!=1)return;
            model.Atalhos.RemoveAt((int)shortcuts.SelectedItems[0].Tag!);FillShortcuts();
        }));
        actions.Controls.Add(Button("Subir",()=>MoveShortcut(-1)));
        actions.Controls.Add(Button("Descer",()=>MoveShortcut(1)));
        host.Controls.Add(shortcuts);host.Controls.Add(actions);
        return host;
    }
    void FillShortcuts(){
        shortcuts.BeginUpdate();_=shortcuts.SmallImageList!.Handle;shortcuts.Items.Clear();UpdateSummary();
        for(int i=0;i<model.Atalhos.Count;i++){
            var entry=model.Atalhos[i];
            var item=new ListViewItem("  "+entry.Name){Tag=i,ToolTipText=entry.File,BackColor=shortcuts.Items.Count%2==0?Surface:Line};
            var images=shortcuts.SmallImageList!;
            if(!images.Images.ContainsKey(entry.File)){
                var path=Path.ChangeExtension(entry.File,".ico");
                try{
                    if(File.Exists(path)){
                        using var icon=new Icon(path,64,64);
                        images.Images.Add(entry.File,icon);
                    }
                }catch(Exception e) when(e is ArgumentException or IOException or UnauthorizedAccessException){}
            }
            item.ImageKey=entry.File;
            shortcuts.Items.Add(item);
        }
        shortcuts.EndUpdate();
    }
    void AddShortcut(){
        using var selector=new OpenFileDialog{Title="Escolher atalhos ou aplicativos",Multiselect=true,Filter="Atalhos e aplicativos|*.lnk;*.exe;*.url;*.cmd;*.bat"};
        if(selector.ShowDialog(this)!=DialogResult.OK)return;
        foreach(string path in selector.FileNames){
            if(model.Atalhos.Any(s=>string.Equals(s.File,path,StringComparison.OrdinalIgnoreCase)))continue;
            model.Atalhos.Add(new(Path.GetFileNameWithoutExtension(path),path));
        }
        FillShortcuts();
    }
    void RenameShortcut(){
        if(shortcuts.SelectedItems.Count!=1)return;
        int index=(int)shortcuts.SelectedItems[0].Tag!;
        using var dialog=new Form{Text="Nome do atalho",StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new(385,105),MaximizeBox=false,MinimizeBox=false,BackColor=Surface,ForeColor=Paper};
        var input=new TextBox{Text=model.Atalhos[index].Name,Location=new Point(13,15),Width=355};
        var ok=Button("Salvar nome",()=>{if(!string.IsNullOrWhiteSpace(input.Text))dialog.DialogResult=DialogResult.OK;},true);
        ok.Location=new Point(13,52);dialog.AcceptButton=ok;dialog.Controls.AddRange([input,ok]);
        if(dialog.ShowDialog(this)==DialogResult.OK){model.Atalhos[index]=model.Atalhos[index] with {Name=input.Text.Trim()};FillShortcuts();}
    }
    void MoveShortcut(int delta){
        if(shortcuts.SelectedIndices.Count!=1)return;
        int from=shortcuts.SelectedIndices[0],to=from+delta;
        if(to<0||to>=shortcuts.Items.Count)return;
        int a=(int)shortcuts.Items[from].Tag!,b=(int)shortcuts.Items[to].Tag!;
        (model.Atalhos[a],model.Atalhos[b])=(model.Atalhos[b],model.Atalhos[a]);
        FillShortcuts();shortcuts.Items[to].Selected=true;shortcuts.Items[to].EnsureVisible();
    }
}

internal class RoundedButton : Button {
    internal string? Glyph;
    internal bool ShowColor;
    bool hovering;
    public RoundedButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
    protected override void OnMouseEnter(EventArgs e){hovering=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e){hovering=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
    protected override void OnPaint(PaintEventArgs e){
        e.Graphics.Clear(Parent?.BackColor??BackColor);
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var rect=new Rectangle(0,0,Width-1,Height-1);
        using var path=Rounded(rect,8);
        using var brush=new SolidBrush(hovering?ControlPaint.Light(BackColor,.06f):BackColor);
        e.Graphics.FillPath(brush,path);
        if(Focused){using var pen=new Pen(Color.FromArgb(139,205,255));e.Graphics.DrawPath(pen,path);}
        rect.Inflate(-6,0);
        if(ShowColor){using var dot=new SolidBrush(ColorTranslator.FromHtml(Text)); e.Graphics.FillEllipse(dot,10,11,17,17);rect.X+=16;rect.Width-=16;}
        if(Glyph!=null){
            using var icon=new Font("Segoe Fluent Icons",11F);
            TextRenderer.DrawText(e.Graphics,Glyph,icon,new Rectangle(9,0,28,Height),ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding);
            rect.X+=44;rect.Width-=44;
        }
        var align=TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(e.Graphics,Text,Font,rect,ForeColor,align|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
    }
    internal static GraphicsPath Rounded(Rectangle r,int radius){
        var p=new GraphicsPath();int d=Math.Min(2*radius,Math.Min(r.Width,r.Height));
        if(d<=0)return p;
        p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();
        return p;
    }
}
internal sealed class MiniSwitch : CheckBox {
    readonly System.Windows.Forms.Timer slide=new(){Interval=16};
    float position;
    long last;
    protected override void Dispose(bool disposing){if(disposing)slide.Dispose();base.Dispose(disposing);}
    void Advance(object? sender,EventArgs e){
        float step=(float)Stopwatch.GetElapsedTime(last).TotalMilliseconds/125f;
        last=Stopwatch.GetTimestamp();
        position=Math.Clamp(position+(Checked?step:-step),0,1);
        if(position==(Checked?1:0))slide.Stop();
        Invalidate();
    }
    public MiniSwitch(){slide.Tick+=Advance;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);Cursor=Cursors.Hand;}
    protected override void OnCheckedChanged(EventArgs e){
        if(IsHandleCreated && SystemInformation.IsMenuAnimationEnabled){last=Stopwatch.GetTimestamp();slide.Start();}
        else position=Checked?1:0;
        Invalidate();base.OnCheckedChanged(e);
    }
    protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
    protected override void OnPaint(PaintEventArgs e){
        e.Graphics.Clear(Parent?.BackColor??BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var rect=new Rectangle((Width-33)/2,(Height-18)/2,33,18);
        using var path=RoundedButton.Rounded(rect,9);
        using var track=new SolidBrush(Checked?Color.FromArgb(111,193,248):Color.FromArgb(75,97,120));
        e.Graphics.FillPath(track,path);
        using var knob=new SolidBrush(Checked?Color.FromArgb(14,37,58):Color.White);
        e.Graphics.FillEllipse(knob,rect.X+3+14*position,rect.Y+3,12,12);
        if(Focused){using var pen=new Pen(Color.FromArgb(168,224,255));e.Graphics.DrawPath(pen,path);}
    }
}





