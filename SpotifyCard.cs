using System.Diagnostics;
using System.Drawing.Drawing2D;

internal sealed partial class DesktopBar {
    long artStart;
    static float MediaProgress(long start)=>start==0?1:Math.Min(1,(float)Stopwatch.GetElapsedTime(start).TotalMilliseconds/240);
    void StartMediaEffect(ref long start){
        if(!SystemInformation.IsMenuAnimationEnabled)return;
        start=Stopwatch.GetTimestamp();
        if(shortcutMotion.Enabled)return;
        lastShortcutFrame=start;shortcutMotion.Start();
    }
    bool ExpandedPlayer=>spotify.State.Ready && spotify.State.Playing;
    RectangleF waveBox;
    Point layerPosition;
    void RenderPeaks(){
        if(waveBox.IsEmpty||IsDisposed||!IsHandleCreated||!spotify.State.Playing)return;
        PaintWave();
        layer.Present(Handle,layerPosition.X,layerPosition.Y);
    }
    Color waveInk=green;
    void PaintWave(){
        using var g=layer.RestoreWave(ratio);
        float low=peaks.Min(),range=Math.Max(.12f,peaks.Max()-low);
        using var pen=new Pen(waveInk,1.4f){StartCap=LineCap.Round,EndCap=LineCap.Round};
        for(int i=0;i<peaks.Length;i++){
            float peak=Math.Clamp(peaks[i],0,1);
            float half=spotify.State.Playing ? .45f+3.5f*peak+4*(peak-low)/range : .45f;
            float x=waveBox.X+2+i*20.8f/(peaks.Length-1),y=waveBox.Y+11;
            g.DrawLine(pen,x,y-half,x,y+half);
        }
    }
    static void OpenSpotify(){
        try{
            Process.Start(new ProcessStartInfo(@"shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"){UseShellExecute=true})?.Dispose();
        }catch(System.ComponentModel.Win32Exception e){MessageBox.Show(e.Message,"Abrir Spotify");}
    }
    static string Stamp(TimeSpan t)=>$"{(int)t.TotalMinutes}:{t.Seconds:00}";
    // Luz na cor do álbum: halo por fora do bloco e borda acesa. Surge junto com a capa nova.
    void DrawCoverGlow(Graphics g,RectangleF box,float reveal){
        var light=Vivid(spotify.Tint);
        var state=g.Save();
        using(var inside=Rounded(box,21))g.SetClip(inside,CombineMode.Exclude);
        for(int spread=9;spread>=1;spread--){
            using var ring=Rounded(RectangleF.Inflate(box,spread,spread),21+spread);
            using var soft=new SolidBrush(Alpha(light,(int)(15*reveal)));
            g.FillPath(soft,ring);
        }
        g.Restore(state);
        using var edge=Rounded(RectangleF.Inflate(box,-.7f,-.7f),20.3f);
        using var pen=new Pen(Alpha(light,(int)(190*reveal)),1.4f);
        g.DrawPath(pen,edge);
    }
    // Capas escuras ou apagadas ainda precisam gerar uma luz visível.
    static Color Vivid(Color color){
        float hue=color.GetHue(),saturation=color.GetSaturation();
        saturation=saturation<.12f?saturation:Math.Max(.7f,saturation);
        const float lightness=.62f;
        float chroma=(1-Math.Abs(2*lightness-1))*saturation,step=hue/60f;
        float x=chroma*(1-Math.Abs(step%2-1)),low=lightness-chroma/2;
        var (r,g,b)=(int)step switch{0=>(chroma,x,0f),1=>(x,chroma,0f),2=>(0f,chroma,x),3=>(0f,x,chroma),4=>(x,0f,chroma),_=>(chroma,0f,x)};
        return Color.FromArgb((int)((r+low)*255),(int)((g+low)*255),(int)((b+low)*255));
    }
    void DrawSpotify(Graphics g,RectangleF box,Color ink){
        bool light=ink.GetBrightness()<.4f;
        var pale=IsPulso("Spotify")?Pulso.Cyan:light?Color.FromArgb(27,67,100):DesktopBar.pale;
        var green=waveInk=light?Color.FromArgb(9,89,61):DesktopBar.green;
        float reveal=1-MathF.Pow(1-MediaProgress(artStart),3);
        if(ExpandedPlayer&&spotify.Cover!=null){
            using var tint=new LinearGradientBrush(box,Alpha(spotify.Tint,(int)(55*reveal)),Color.Transparent,0f);
            using var mask=Rounded(RectangleF.Inflate(box,-1,-1),20);
            g.FillPath(tint,mask);
        }
        // Tocando, a palavra e as barrinhas somem para o nome da música caber; a capa abre o Spotify.
        bool compact=ExpandedPlayer&&spotify.Cover!=null;
        var open=new RectangleF(box.X+10,box.Y+5,compact?36:47,32);
        if(current.LuzDaCapa&&ExpandedPlayer&&spotify.Cover!=null)DrawCoverGlow(g,box,reveal);
        if(!compact)DrawText(g,"Spotify",bold,green,open);
        hits.Add(new(box,"Spotify",spotify.State.Ready?ShowAlbum:null,IsMedia:true));
        hits.Add(new(open,"Abrir Spotify",OpenSpotify,IsMedia:true));
        waveBox=compact?RectangleF.Empty:new(box.X+57,box.Y+10,25,22);
        float titleLeft=box.X+(compact?8:87);
        float controlsLeft=box.Right-84;
        coverArea=previewCoverArea=previewRailArea=RectangleF.Empty;
        bool showSeek=Environment.TickCount64<seekUntil;
        bool showVolume=showSeek||Environment.TickCount64<spotifyVolumeUntil;
        if(showSeek)DrawSeek(g,new(titleLeft+(spotify.Cover!=null&&ExpandedPlayer?SpotifyArtworkGap+36:0),box.Y,controlsLeft-titleLeft-5-(spotify.Cover!=null&&ExpandedPlayer?SpotifyArtworkGap+36:0),box.Height),ink,green);
        else if(showVolume)DrawSpotifyVolume(g,new(titleLeft,box.Y,controlsLeft-titleLeft-5,box.Height),ink,green);
        if(showSeek&&ExpandedPlayer&&spotify.Cover is {} small1){
            coverArea=new(titleLeft+SpotifyArtworkGap,box.Y+7,28,28);
            g.DrawImage(small1,coverArea);
        }
        if(!showVolume&&ExpandedPlayer){
            if(spotify.Cover is { } thumbnail){
                titleLeft+=SpotifyArtworkGap;
                var art=new RectangleF(titleLeft,box.Y+7,28,28);
                coverArea=art;
                art.Inflate(-3*(1-reveal),-3*(1-reveal));
                g.DrawImage(thumbnail,art);
                titleLeft+=36;
            }
            float textWidth=controlsLeft-titleLeft-5;
            var titleArea=new RectangleF(titleLeft,box.Y+6,textWidth,18);
            if(!PrepareMarquee(g,spotify.State.Title,titleArea,ink))DrawText(g,spotify.State.Title,bold,ink,titleArea);
            DrawText(g,spotify.State.Artist,small,pale,new(titleLeft,box.Y+21,textWidth,16));
        }else if(!showVolume){
            string label=spotify.State.Ready?spotify.State.Title:startingPlayback?"Iniciando…":"Reproduzir";
            DrawText(g,label,body,ink,new(titleLeft,box.Y,controlsLeft-titleLeft-4,box.Height));
        }
        var timeline=spotify.Timeline();
        if(ExpandedPlayer && !showVolume && !cover && timeline is {} playback){
            float progress=playback.Fraction;
            float length=controlsLeft-titleLeft-6;
            var rail=new RectangleF(titleLeft,box.Bottom-5,length,2);
            Fill(g,rail,1,Alpha(ink,55));
            if(progress>0)Fill(g,new(rail.X,rail.Y,Math.Max(1,length*progress),2),1,green);
        }
        string[] commands=["Anterior","Reproduzir ou pausar","Próxima"];
        for(int i=0;i<3;i++){
            int index=i;
            var control=new RectangleF(controlsLeft+i*25,box.Y+5,25,32);
            bool enabled=spotify.State.Ready||i==1;
            bool focus=enabled&&hovered==commands[i];
            float x=control.X+12.5f,centerY=control.Y+16;
            if(i==1){
                float radius=pressed==commands[i]?10:focus?12:11;
                using var button=new SolidBrush(focus?Color.White:green);
                g.FillEllipse(button,x-radius,centerY-radius,2*radius,2*radius);
            }else if(focus)Fill(g,new(x-10,centerY-10,20,20),10,Alpha(green,48));
            if(pressed==commands[i])centerY+=1;
            using var glyph=new SolidBrush(i==1?(light&&!focus?Color.White:Color.FromArgb(15,42,48)):focus?green:enabled?ink:Alpha(ink,110));
            if(i==1&&spotify.State.Playing){
                g.FillRectangle(glyph,x-4,centerY-5,3,10);
                g.FillRectangle(glyph,x+1,centerY-5,3,10);
            }else{
                int direction=i==0?-1:1;
                float start=x-4*direction;
                g.FillPolygon(glyph,new PointF[]{new(start,centerY-5),new(start,centerY+5),new(x+5*direction,centerY)});
                if(i!=1)g.FillRectangle(glyph,x+5*direction-1,centerY-5,2,10);
            }
            if(enabled)hits.Add(new(control,commands[i],()=>_=RefreshMedia(commands[index]),IsMedia:true));

        }
        if(!cover||!spotify.State.Ready)return;
        var preview=new RectangleF(box.X,box.Bottom+8+6*(1-CoverProgress()),box.Width,108);
        var bridge=RectangleF.FromLTRB(box.X,box.Bottom,box.Right,preview.Bottom);
        hits.Add(new(bridge,"Spotify",null,IsMedia:true));
        using(var transparent=new SolidBrush(Color.FromArgb(1,24,39,59)))
            g.FillRectangle(transparent,bridge);
        var style=current.Overrides.GetValueOrDefault("Spotify")??Finish.From(current);
        var bg=SafeColor(style.Color,Color.FromArgb(26,42,63));
        if(style.Style!=0)DrawGlass(g,preview,16,bg,(float)style.Opacity,190,style.Style==2);
        else{
            Fill(g,preview,16,Color.FromArgb(247,bg));
            Stroke(g,RectangleF.Inflate(preview,-.5f,-.5f),16,Color.FromArgb(100,118,155,196));
        }
        using(var wash=new LinearGradientBrush(preview,Alpha(spotify.Tint,68),Alpha(spotify.Tint,0),0f))
        using(var mask=Rounded(RectangleF.Inflate(preview,-1,-1),15))g.FillPath(wash,mask);
        if(timeline is {} time){
            float railY=preview.Bottom-14;
            previewRailArea=new(preview.X,railY-12,preview.Width,24);
            var rail=new RectangleF(preview.X+47,railY-1.5f,preview.Width-94,3);
            Fill(g,rail,1.5f,Alpha(ink,45));
            if(time.Fraction>0)Fill(g,new(rail.X,rail.Y,Math.Max(3,rail.Width*time.Fraction),3),1.5f,green);
            DrawText(g,Stamp(time.Position),small,ink,new(preview.X+6,railY-8,40,16),true);
            DrawText(g,Stamp(time.Duration),small,ink,new(preview.Right-46,railY-8,40,16),true);
        }
        float textLeft=preview.X+14;
        if(spotify.Cover is { } artwork){
            const float artSize=72;
            var art=new RectangleF(preview.X+12,preview.Y+12,artSize,artSize);
            previewCoverArea=art;
            g.DrawImage(artwork,art);
            textLeft=art.Right+12;
        }
        float previewTextWidth=preview.Right-textLeft-14;
        var track=spotify.State;
        bool hasAlbum=!string.IsNullOrWhiteSpace(track.Album) &&
            !string.Equals(track.Artist,track.Album,StringComparison.OrdinalIgnoreCase);
        if(g.MeasureString(track.Title,coverTitle,1000,left).Width>previewTextWidth){
            using var wrap=new StringFormat(left){FormatFlags=StringFormatFlags.LineLimit,LineAlignment=StringAlignment.Near};
            float start=preview.Y+(hasAlbum?8:16);
            using var titleBrush=new SolidBrush(ink);
            g.DrawString(track.Title,coverTitle,titleBrush,new RectangleF(textLeft,start,previewTextWidth,40),wrap);
            DrawText(g,track.Artist,body,pale,new(textLeft,start+41,previewTextWidth,19));
            if(hasAlbum)DrawText(g,track.Album,small,Alpha(ink,180),new(textLeft,start+59,previewTextWidth,17));
            return;
        }
        float y=preview.Y+(hasAlbum?15:24);
        DrawText(g,spotify.State.Title,coverTitle,ink,new(textLeft,y,previewTextWidth,22));
        DrawText(g,spotify.State.Artist,body,pale,new(textLeft,y+22,previewTextWidth,19));
        if(hasAlbum)DrawText(g,spotify.State.Album,small,Alpha(ink,175),new(textLeft,y+41,previewTextWidth,17));
    }
}





