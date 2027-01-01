using System.Drawing.Drawing2D;

internal sealed partial class DesktopBar {
    void DrawWeather(Graphics g,RectangleF box,Color ink){
        if(current.Cidade==null||current.Cidade!=lastPlace||forecast==null){
            string status=current.Cidade==null?"Escolha a cidade":checking||current.Cidade!=lastPlace?"Consultando…":"Clima indisponível";
            DrawText(g,status,bold,ink,box,true);
            return;
        }
        PaintWeather(g,box,ink,forecast,bold,IsPulso("Clima"));
    }
    internal static void PaintWeather(Graphics g,RectangleF box,Color ink,Weather w,Font font,bool pulse){
        string text=$"{w.Temperature:0} °C   {w.Label}";
        float width=Math.Min(box.Width-48,g.MeasureString(text,font).Width+2);
        float x=box.X+(box.Width-width-34)/2;
        DrawText(g,text,font,ink,new RectangleF(x+34,box.Y,width,box.Height),true);
        var state=g.Save();
        g.TranslateTransform(x,box.Y+box.Height/2-14);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        bool light=ink.GetBrightness()<.5f;
        bool wet=w.Code>=51;
        bool clear=w.Code==0;
        if(w.Code<=3){
            var save=g.Save();
            if(!clear){g.TranslateTransform(6,0);g.ScaleTransform(.75f,.75f);}
            if(w.Day){
                using var rays=new Pen(Color.FromArgb(255,174,40),1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round};
                for(int i=0;i<8;i++){
                    float a=i*MathF.PI/4,dx=MathF.Cos(a),dy=MathF.Sin(a);
                    g.DrawLine(rays,14+9*dx,14+9*dy,14+12*dx,14+12*dy);
                }
                using var sun=new LinearGradientBrush(new Rectangle(7,7,14,14),Color.FromArgb(255,243,119),Color.FromArgb(255,145,22),90f);
                g.FillEllipse(sun,7,7,14,14);
            }else{
                using var moon=new GraphicsPath();
                moon.AddBezier(16,3,1,1,-2,24,14,25);
                moon.AddBezier(14,25,20,25,24,22,25,17);
                moon.AddBezier(25,17,15,21,9,10,16,3);
                using var silver=new SolidBrush(pulse?Pulso.Cyan:light?Color.SlateBlue:Color.FromArgb(211,225,255));
                g.FillPath(silver,moon);
                g.FillPolygon(silver,new Point[]{new(22,2),new(23,6),new(26,7),new(23,8),new(22,11),new(21,8),new(18,7),new(21,6)});
            }
            g.Restore(save);
        }
        if(!clear){
            bool fog=w.Code is 45 or 48;
            g.TranslateTransform(0,wet||fog?0:6);
            using var cloud=new GraphicsPath();
            cloud.AddBezier(7,17,0,17,0,7,7,7);
            cloud.AddBezier(7,7,9,-1,20,0,21,8);
            cloud.AddBezier(21,8,28,7,29,17,22,17);
            cloud.CloseFigure();
            using var fill=new LinearGradientBrush(new Rectangle(0,1,28,17),Color.White,pulse?Pulso.Cyan:light?Color.SteelBlue:Color.FromArgb(157,194,235),90f);
            g.FillPath(fill,cloud);
            using var pen=new Pen(pulse?Pulso.Cyan:light?Color.RoyalBlue:Color.FromArgb(103,209,255),1.7f){StartCap=LineCap.Round,EndCap=LineCap.Round};
            if(fog){
                g.DrawLine(pen,4,20,22,20);g.DrawLine(pen,8,24,25,24);
            }else if(w.Code>=95){
                g.FillPolygon(Brushes.Gold,new Point[]{new(14,14),new(10,21),new(14,21),new(12,28),new(20,18),new(16,18),new(18,14)});
            }else if(wet){
                for(int i=0;i<3;i++){
                    int x0=8+7*i,y=19+i%2*3;
                    if(w.Label=="Neve")g.DrawEllipse(pen,x0-2,y,2,2);
                    else if(w.Code<=57){
                        using var drop=new GraphicsPath();
                        drop.AddBezier(x0,y,x0-6,y+7,x0+4,y+7,x0,y);
                        using var blue=new SolidBrush(pen.Color);g.FillPath(blue,drop);
                    }else g.DrawLine(pen,x0,y,x0-2,y+4);
                }
            }
        }
        g.Restore(state);
    }
}
