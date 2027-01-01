using System.Diagnostics;

internal static class Support {
    internal const string Repo="https://github.com/Dev-Kenji/Viglipso";
    internal enum Area { Spotify, Clima, Preferencias }
    static readonly Queue<string> errors=new();
    internal static void Record(Area area,Exception error){
        string kind=error switch{
            TimeoutException or TaskCanceledException=>"tempo limite",
            System.Net.Http.HttpRequestException=>"conexão",
            UnauthorizedAccessException=>"acesso negado",
            IOException=>"leitura ou gravação",
            System.Runtime.InteropServices.COMException=>"comunicação com o Windows",
            _=>"falha interna"
        };
        lock(errors){
            if(errors.Count==4)errors.Dequeue();
            errors.Enqueue($"{area} • {kind} (0x{error.HResult:X8})");
        }
    }
    internal static string Report(Control owner){
        var screen=Screen.FromControl(owner).Bounds;
        string recent;
        lock(errors)recent=errors.Count==0?"Nenhuma falha registrada nesta sessão.":string.Join(Environment.NewLine,errors);
        return $"Viglipso {typeof(Support).Assembly.GetName().Version?.ToString(3)} • Windows {Environment.OSVersion.Version}"+Environment.NewLine+
            $"Tela {screen.Width} × {screen.Height} • Escala {owner.DeviceDpi*100/96}%"+Environment.NewLine+recent;
    }
}
internal sealed partial class SettingsForm {
    Control SupportPage(){
        var page=ScrollPage();
        var rows=FormRows();
        page.Controls.Add(rows);
        void Visit(string path){
            try{Process.Start(new ProcessStartInfo(Support.Repo+path){UseShellExecute=true})?.Dispose();}
            catch(Exception){MessageBox.Show(this,"Não foi possível abrir o navegador. Acesse "+Support.Repo);}
        }
        void Note(string text)=>rows.Controls.Add(new Label{Text=text,AutoSize=true,MaximumSize=new Size(645,0),ForeColor=Paper,Margin=new Padding(4,6,0,10)});
        Note("Os relatos no GitHub são públicos. Revise o texto e as imagens antes de publicar.");
        void Link(string title,string description,string id){
            var b=Button(title+"  ↗",()=>Visit("/issues/new?template="+id+".yml"));
            rows.Controls.Add(SettingRow(description,b));
        }
        Link("Relatar um erro","Algo falhou","erro");
        Link("Sugerir recurso","Nova funcionalidade","recurso");
        Link("Sugerir melhoria visual","Aparência e leitura","visual");
        Link("Pedir ajuda","Dúvidas de uso","ajuda");
        var actions=new FlowLayoutPanel{Width=650,Height=52,WrapContents=false};
        actions.Controls.Add(Button("Ver relatos",()=>Visit("/issues")));
        actions.Controls.Add(Button("Visitar GitHub",()=>Visit("")));
        actions.Controls.Add(UpdateButton());
        rows.Controls.Add(actions);
        Note("Diagnóstico local • Confira os dados abaixo. Copiar não envia nada ao GitHub.");
        var report=new TextBox{Multiline=true,ReadOnly=true,AccessibleName="Diagnóstico técnico",BackColor=Canvas,ForeColor=Paper,BorderStyle=BorderStyle.None,Width=626,Height=145,ScrollBars=ScrollBars.Vertical,Margin=new Padding(12,3,0,8)};
        var copy=Button("Copiar diagnóstico",()=>{
            try{Clipboard.SetText(report.Text);MessageBox.Show(this,"Diagnóstico copiado. Cole no formulário se desejar.");}
            catch(System.Runtime.InteropServices.ExternalException){MessageBox.Show(this,"Não foi possível copiar. Selecione o texto e use Ctrl+C.");}
        },true);
        void RefreshReport()=>report.Text=Support.Report(this);
        page.ParentChanged+=(_,_)=>{if(page.Parent!=null)RefreshReport();};
        rows.Controls.Add(report);
        var tools=new FlowLayoutPanel{Width=650,Height=55};
        tools.Controls.Add(copy);tools.Controls.Add(Button("Atualizar dados",RefreshReport));rows.Controls.Add(tools);
        return page;
    }
}
