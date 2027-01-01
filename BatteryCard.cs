using System.Drawing.Drawing2D;
using System.Text.Json;

internal sealed record BatteryDevice(string Name,string Brand,string Kind,int Percent,bool Charging){
    internal static BatteryDevice From(JsonElement item,string name,int percent){
        string Read(string key)=>item.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
        string id=$"{Read("brand")} {Read("manufacturer")} {Read("key")} {name} {Read("via")}".ToLowerInvariant();
        string brand=id switch{
            _ when id.Contains("logi")||id.Contains("mx master")=>"Logitech",
            _ when id.Contains("jbl")||id.Contains("quantum 650")=>"JBL",
            _ when id.Contains("8bitdo")=>"8BitDo",
            _ when id.Contains("corsair")=>"Corsair",
            _ when id.Contains("razer")=>"Razer",
            _ when id.Contains("sony")||id.Contains("dualsense")||id.Contains("dualshock")=>"Sony",
            _ when id.Contains("xbox")=>"Xbox",
            _=>Read("brand")
        };
        var kind=Read("kind").ToLowerInvariant();
        string type=kind switch{
            "phone" or "microphone" or "speaker"=>kind,
            "mouse" or "pointer"=>"mouse",
            "keyboard" or "kb"=>"keyboard",
            "controller" or "gamepad" or "joystick" or "pad"=>"pad",
            "audio" or "headset" or "headphones" or "headphone" or "earbuds"=>"headset",
            _ when id.Contains("mx master")=>"mouse",
            _ when id.Contains("keyboard")||id.Contains("mx keys")=>"keyboard",
            _ when id.Contains("quantum")||id.Contains("headset")=>"headset",
            _ when id.Contains("dualsense")||id.Contains("controller")||brand is "8BitDo" or "Xbox"=>"pad",
            _=>"battery"
        };
        return new(name,brand,type,percent,item.TryGetProperty("charging",out var charge)&&charge.ValueKind==JsonValueKind.True);
    }
    // Battery Hub 1.1.4, src/brands.cpp — light and dark RGB values.
    internal Color Accent(bool light)=>Color.FromArgb(Brand switch{
        "Logitech"=>light?0x0078B4:0x00B8FC,
        "JBL"=>light?0xCC3400:0xFF3D00,
        "8BitDo"=>light?0xA01EAA:0xD650DC,
        "Corsair"=>light?0x967A00:0xF5E41A,
        "Razer"=>light?0x168C14:0x44D62C,
        "Sony"=>light?0x0062C4:0x1F8BFF,
        "Xbox"=>light?0x107C10:0x22A822,
        _=>light?0x344963:0xC0DAFA
    } | unchecked((int)0xff000000));
}

internal sealed partial class DesktopBar {
    readonly Dictionary<(string,int,bool),Bitmap> batteryHalos=[];
    static string[] BatteryLabels(BatteryDevice[] devices){
        var result=new string[devices.Length];
        Array.Fill(result,"");
        foreach(var group in Enumerable.Range(0,devices.Length).GroupBy(i=>devices[i].Kind)){
            if(group.Count()<2)continue;
            var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(int i in group){
                var d=devices[i];
                var words=d.Name.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                var word=words.FirstOrDefault(w=>!w.Equals(d.Brand,StringComparison.OrdinalIgnoreCase)
                    ||d.Brand=="8BitDo")??d.Name;
                string shortName=word[..Math.Min(3,word.Length)];
                if(!used.Add(shortName)){
                    int n=2;
                    do{shortName=word[..Math.Min(n<10?2:1,word.Length)]+n++;}while(!used.Add(shortName));
                }
                result[i]=shortName;
            }
        }
        return result;
    }
    Bitmap BatteryHalo(string symbol,Font font,Color color,bool light){
        var key=(symbol,color.ToArgb(),light);
        if(batteryHalos.TryGetValue(key,out var cached))return cached;
        const int w=66,h=84,r=5;
        var bitmap=new Bitmap(w,h);
        using(var mask=Graphics.FromImage(bitmap)){
            mask.ScaleTransform(2,2);
            mask.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            mask.DrawString(symbol,font,Brushes.White,new RectangleF(3,0,27,42),center);
        }
        var alpha=new float[w*h];var buffer=new float[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)alpha[y*w+x]=bitmap.GetPixel(x,y).A;
        for(int pass=0;pass<2;pass++){
            for(int y=0;y<h;y++)for(int x=r;x<w-r;x++){
                float sum=0;
                for(int j=-r;j<=r;j++)sum+=alpha[y*w+x+j];
                buffer[y*w+x]=sum/(2*r+1);
            }
            for(int y=r;y<h-r;y++)for(int x=0;x<w;x++){
                float sum=0;
                for(int j=-r;j<=r;j++)sum+=buffer[(y+j)*w+x];
                alpha[y*w+x]=sum/(2*r+1);
            }
        }
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            bitmap.SetPixel(x,y,Color.FromArgb(Math.Min(light?60:140,(int)(alpha[y*w+x]*(light?1f:2.4f))),color));
        return batteryHalos[key]=bitmap;
    }
    void DrawBatteries(Graphics g,RectangleF box,BatteryDevice[] devices,Color ink){
        using var font=current.IconesBatteryHub?new Font("Segoe Fluent Icons",16,FontStyle.Regular,GraphicsUnit.Pixel):null;
        using var fallback=font!=null&&font.Name!="Segoe Fluent Icons"?new Font("Segoe MDL2 Assets",16,FontStyle.Regular,GraphicsUnit.Pixel):null;
        if(HasPods(devices))DrawPodButton(g,box,ink);
        var labels=font==null?null:BatteryLabels(devices);
        float left=box.Left+6;
        for(int i=0;i<devices.Length;i++){
            var d=devices[i];
            Color accent=IsPulso("Bateria")?Pulso.Cyan:d.Accent(ink.GetBrightness()<.4f);
            var state=g.Save();
            g.TranslateTransform(left,box.Top);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if(d.Kind=="pod-case"){
                using var pen=new Pen(accent,1.6f);
                using var shell=Rounded(new(3,13,21,16),5);
                g.DrawPath(pen,shell);
                g.DrawLine(pen,4,19,23,19);
                using var led=new SolidBrush(accent);
                g.FillEllipse(led,12,22,3,3);
            }else if(d.Kind is "pod-left" or "pod-right"){
                bool right=d.Kind=="pod-right";
                using var brush=new SolidBrush(accent);
                using var stem=Rounded(new(right?8:14,12,5,12),2);
                g.FillPath(brush,stem);
                g.FillEllipse(brush,right?8:6,7,13,10);
                using var caption=new Font("Segoe UI",11,FontStyle.Bold,GraphicsUnit.Pixel);
                g.DrawString(right?"D":"E",caption,brush,new RectangleF(0,22,27,15),center);
            }else if(font!=null){
                // Battery Hub v1.1.4, src/widget.cpp: Glyph and MakeFont
                string symbol=d.Kind switch{
                    "mouse"=>"\uE962","headset"=>"\uE7F6","keyboard"=>"\uE765","pad"=>"\uE7FC",
                    "phone"=>"\uE8EA","microphone"=>"\uE720","speaker"=>"\uE7F5",_=>"\uE772"
                };
                bool light=ink.GetBrightness()<.4f;
                string label=labels![i];
                float dy=label.Length==0?0:-2;
                if(d.Brand.Length>0)g.DrawImage(BatteryHalo(symbol,fallback??font,accent,light),new RectangleF(-3,dy,33,42));
                using var brush=new SolidBrush(accent);
                g.DrawString(symbol,fallback??font,brush,new RectangleF(0,dy,27,42),center);
                if(label.Length!=0){
                    using var caption=new Font("Segoe UI Semibold",8.5f,FontStyle.Regular,GraphicsUnit.Pixel);
                    var bounds=new RectangleF(9,22,21,12);
                    Fill(g,bounds,4,light?Color.FromArgb(240,248,251,255):Color.FromArgb(236,12,24,41));
                    using var text=new SolidBrush(light?Color.Black:Color.White);
                    g.DrawString(label,caption,text,bounds,center);
                }
            }else DrawCustomDevice(g,accent);
            var value=d.Percent<0?"—":d.Percent+"%";
            DrawText(g,value,body,ink,new(28,8,40,21),true);
            Fill(g,new(32,28,32,2),1,Alpha(ink,50));
            if(d.Percent>0)Fill(g,new(32,28,Math.Max(2,32*d.Percent/100f),2),1,accent);
            if(d.Charging){
                using var bolt=new SolidBrush(ink.GetBrightness()<.4f?Color.FromArgb(0,118,68):Color.FromArgb(95,245,150));
                g.FillPolygon(bolt,new PointF[]{new(73,12),new(67,21),new(70,21),new(68,28),new(75,18),new(72,18)});
            }
            g.Restore(state);
            hits.Add(new(new(left,box.Y,76,box.Height),d.Name+" · "+value+(d.Charging?" · Carregando":""),null));
            left+=76;
            void DrawCustomDevice(Graphics g,Color accent){
            using var path=new GraphicsPath();
            switch(d.Kind){
                case "mouse":
                    using(var shell=Rounded(new(8,12,11,17),5.4f))path.AddPath(shell,false);
                    path.StartFigure();path.AddLine(13.5f,14,13.5f,18);break;
                case "headset":
                    path.AddArc(5,12,17,18,180,180);
                    foreach(float x in new[]{5f,18f}){
                        using var ear=Rounded(new(x,20,4,8),1.8f);path.AddPath(ear,false);
                    }
                    break;
                case "keyboard":
                    using(var board=Rounded(new(3,14,21,14),2))path.AddPath(board,false);
                    for(int row=0;row<2;row++)for(int col=0;col<5;col++){
                        path.StartFigure();path.AddLine(6+col*3.6f,17+row*3.5f,6.7f+col*3.6f,17+row*3.5f);
                    }
                    path.StartFigure();path.AddLine(9,24.5f,18,24.5f);break;
                case "pad":
                    path.AddBezier(3,26,4,13,6,13,13,15);path.AddBezier(13,15,21,13,23,13,24,26);
                    path.AddBezier(24,26,24,31,20,27,18,24);path.AddLine(18,24,9,24);
                    path.AddBezier(9,24,7,27,3,31,3,26);
                    path.StartFigure();path.AddLine(7,19,11,19);path.StartFigure();path.AddLine(9,17,9,21);
                    path.AddEllipse(16,20,1,1);path.AddEllipse(19,17,1,1);break;
                default:
                    using(var cell=Rounded(new(7,14,13,15),2))path.AddPath(cell,false);
                    path.StartFigure();path.AddLine(11,11,16,11);break;
            }
            using var glow=new Pen(Alpha(accent,27),4){LineJoin=LineJoin.Round};
            using var stroke=new Pen(accent,1.4f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            g.DrawPath(glow,path);g.DrawPath(stroke,path);
            }
        }
    }
}
