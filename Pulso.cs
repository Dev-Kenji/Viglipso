using System.Drawing.Drawing2D;

internal static class Pulso {
    internal const string Base="#030F24";
    internal const double Opacity=.97;
    internal static readonly Color Cyan=Color.FromArgb(0,240,224),Mint=Color.FromArgb(22,232,176),
        Warning=Color.FromArgb(255,182,83),Critical=Color.FromArgb(255,100,121);
    internal static bool Active(Settings s,Finish? f=null)=>
        (f==null?!s.ModoVidro:f.Style==0) && Base.Equals(f?.Color??s.Fundo,StringComparison.OrdinalIgnoreCase);
    internal static void Mark(Graphics g,RectangleF rect){
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(rect.X,rect.Y);
        g.ScaleTransform(rect.Width/116,rect.Height/72);
        using var pen=new Pen(Cyan,10){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        using var path=new GraphicsPath();
        path.AddLine(6,8,29,8);
        path.AddBezier(29,8,32,8,33,9,35,13);
        path.AddLine(35,13,54,58);
        path.AddBezier(54,58,56,64,60,64,62,58);
        path.AddLine(62,58,81,13);
        path.AddBezier(81,13,83,9,84,8,87,8);
        path.AddLine(87,8,110,8);
        g.DrawPath(pen,path);
        g.Restore(state);
    }
}
