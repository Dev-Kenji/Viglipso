using System.Drawing.Drawing2D;

internal sealed class StyleSample : Control {
    readonly Settings model;
    readonly ShadowCache shadows=new();
    public StyleSample(Settings settings){
        model=settings;
        DoubleBuffered=true;
        AccessibleName="Exemplo do acabamento dos painéis";
    }
    protected override void Dispose(bool disposing){if(disposing)shadows.Dispose();base.Dispose(disposing);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Parent?.BackColor??BackColor);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using var mask=RoundedButton.Rounded(ClientRectangle,15);
        using var gradient=new LinearGradientBrush(ClientRectangle,Color.FromArgb(45,81,132),Color.FromArgb(55,146,162),18f){
            InterpolationColors=new ColorBlend{Positions=[0,.48f,1],Colors=[Color.FromArgb(44,78,126),Color.FromArgb(96,144,179),Color.FromArgb(33,110,138)]}};
        g.FillPath(gradient,mask);g.SetClip(mask);
        using var ribbon=new SolidBrush(Color.FromArgb(26,218,241,255));
        g.FillEllipse(ribbon,-80,60,420,160);g.FillEllipse(ribbon,355,-152,375,220);
        float scale=(float)model.Tamanho*1.24f;
        float gap=(float)model.Espaco, full=262+gap;
        float x=model.Posicao switch{"Esquerda"=>20,"Direita"=>Width-20-full*scale,_=>(Width-full*scale)/2};
        x=Math.Clamp(x+(float)model.Deslocamento*.06f,8,Width-8-full*scale);
        g.TranslateTransform(x,(Height-42*scale)/2);
        g.ScaleTransform(scale,scale);
        using var font=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
        using var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
        using var ink=new SolidBrush(DesktopBar.Legible(ColorTranslator.FromHtml(model.Fundo),ColorTranslator.FromHtml(model.Texto)));
        var background=ColorTranslator.FromHtml(model.Fundo);
        void Draw(float start,float width,string title){
            var rect=new RectangleF(start,0,width,42);
            DesktopBar.DrawSurface(g,rect,background,model,shadows);
            rect.Offset(0,-1);g.DrawString(title,font,ink,rect,format);
        }
        Draw(0,146,"Viglipso");Draw(146+gap,116,Pulso.Active(model)?"Pulso":model.Cristal?"Vidro cristal":model.ModoVidro?"Vidro":"Clássico");
    }
}
