using System.Drawing.Drawing2D;

internal sealed partial class DesktopBar {
    GamesMenu? games;
    long closedGames;
    void DrawGamesButton(Graphics g,RectangleF box,Color ink){
        var pale=IsPulso("Jogos")?Pulso.Cyan:ink.GetBrightness()<.4f?Color.FromArgb(27,67,100):DesktopBar.pale;
        if(hovered=="Jogos"||games!=null)Fill(g,box,21,Color.FromArgb(35,pale));
        var state=g.Save();
        g.TranslateTransform(box.X,box.Y+(pressed=="Jogos"?1:0));
        using var pen=new Pen(pale,1.6f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
        using var pad=new GraphicsPath();
        pad.AddBezier(15,26,16,13,18,14,26,15);
        pad.AddBezier(26,15,34,14,36,13,37,26);
        pad.AddBezier(37,26,37,32,32,27,31,25);
        pad.AddLine(31,25,21,25);
        pad.AddBezier(21,25,20,27,15,32,15,26);
        g.DrawPath(pen,pad);
        g.DrawLine(pen,19,20,23,20);g.DrawLine(pen,21,18,21,22);
        g.DrawEllipse(pen,29,21,1,1);g.DrawEllipse(pen,32,18,1,1);
        DrawText(g,"Jogos",bold,ink,new(42,0,45,42));
        int d=games==null?2:-2;
        g.DrawLines(pen,new PointF[]{new(87,21-d),new(91,21+d),new(95,21-d)});
        g.Restore(state);
        hits.Add(new(box,"Jogos",()=>OpenGames(box),true));
    }
    void OpenGames(RectangleF box){
        if(games!=null){games.Close();return;}
        if(Environment.TickCount64-closedGames<180)return;
        var anchor=RectangleToScreen(Rectangle.Ceiling(new RectangleF(box.X*ratio,box.Y*ratio,box.Width*ratio,box.Height*ratio)));
        games=new GamesMenu(this,anchor);
        ScanGames(true);
        games.FormClosed+=(_,_)=>{games=null;closedGames=Environment.TickCount64;if(!Disposing){Render();ReleaseFocus();}};
        MenuSpring.Play(games,anchor);games.Show();games.Activate();Render();
    }
    sealed class GamesMenu:Form {
        readonly DesktopBar bar;
        Shortcut[] items;
        int count;
        readonly int rows;
        Shortcut[] all;
        public void RefreshLibrary(){
            all=bar.current.Atalhos.ToArray();
            down=-1;dragging=false;
            Filter(filter);
        }
        readonly GameHistory history=GameHistory.Load();
        readonly TextBox search=new(){PlaceholderText="Buscar jogo",AccessibleName="Buscar jogo",BorderStyle=BorderStyle.None};
        bool navigating;
        int filter;
        Point start;
        bool dragging;
        readonly System.Windows.Forms.Timer ease=new(){Interval=16};
        float lift;
        long hoverAt;
        static readonly string[] tabs=["Todos","Favoritos","Recentes"];
        static RectangleF Tab(int i)=>new(199+i*88,22,84,33);
        void Filter(int mode){
            filter=mode;first=0;hot=down=-1;
            var games=all.AsEnumerable();
            if(mode==1)games=games.Where(x=>history.Stars.Contains(x.File));
            if(mode==2)games=games.Where(x=>history.Recent.Contains(x.File)).OrderBy(x=>history.Recent.IndexOf(x.File));
            string query=search.Text.Trim();
            if(query.Length>0)games=games.Where(x=>System.Globalization.CultureInfo.CurrentCulture.CompareInfo.IndexOf(
                x.Name,query,System.Globalization.CompareOptions.IgnoreCase|System.Globalization.CompareOptions.IgnoreNonSpace)>=0);
            items=games.ToArray();
            count=items.Length;Invalidate();
        }
        void Drop(int from,int to){
            if(bar.settingsWindow!=null){MessageBox.Show("Feche Personalizar antes de reordenar os jogos.");return;}
            var next=bar.saved.Clone();
            int a=next.Atalhos.IndexOf(items[from]),b=next.Atalhos.IndexOf(items[to]);
            if(a<0||b<0)return;
            var item=next.Atalhos[a];next.Atalhos.RemoveAt(a);next.Atalhos.Insert(b,item);
            try{Store.Save(next);}catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){MessageBox.Show(ex.Message);return;}
            bar.saved=next;bar.current=next.Clone();
            Array.Copy(next.Atalhos.ToArray(),all,count);
            Filter(0);
        }
        readonly float scale,height;
        int first,hot=-1,down=-1;
        const int W=602;
        public GamesMenu(DesktopBar owner,Rectangle anchor){
            Text="Biblioteca de jogos";
            bar=owner;
            var cfg=bar.current;
            all=items=cfg.Atalhos.ToArray();
            count=items.Length;
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
            DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
            BackColor=Color.FromArgb(17,29,47);
            var area=Screen.FromRectangle(anchor).WorkingArea;
            int space=Math.Max(area.Bottom-anchor.Bottom,anchor.Top-area.Top)-16;
            scale=Math.Min(Math.Clamp(bar.ratio,.85f,2f),Math.Min((area.Width-16f)/W,space/274f));
            rows=Math.Clamp((int)((space/scale-214)/64),1,Math.Max(1,(count+1)/2));
            height=134+rows*64+((count+1)/2>rows?16:0);
            ClientSize=new Size((int)Math.Ceiling(W*scale),(int)Math.Ceiling(height*scale));
            Location=new Point(Math.Clamp(anchor.Left,area.Left,area.Right-Width),anchor.Bottom+8+Height<=area.Bottom?anchor.Bottom+8:anchor.Top-8-Height);
            using var path=Rounded(new(0,0,Width,Height),20*scale);
            Region=new Region(path);
            var surface=MenuSurface.Create(Bounds,SafeColor(cfg.Fundo,BackColor),cfg.VidroJogos,cfg.TransparenciaJogos);
            BackgroundImage=surface;BackgroundImageLayout=ImageLayout.None;
            Disposed+=(_,_)=>surface.Dispose();
            int Px(float x)=>(int)Math.Round(x*scale);
            search.Font=new Font("Segoe UI",14*scale,GraphicsUnit.Pixel);
            search.BackColor=Color.FromArgb(28,45,65);search.ForeColor=Color.White;
            search.Width=Px(W-65);search.Location=new(Px(47),Px(87)-search.PreferredHeight/2);
            search.MouseDown+=(_,_)=>navigating=false;
            search.TextChanged+=(_,_)=>{navigating=false;dragging=false;Filter(filter);if(count>0&&search.TextLength>0)Highlight(0);};
            Controls.Add(search);
            Shown+=(_,_)=>search.Focus();
            bool animate=SystemInformation.IsMenuAnimationEnabled;
            if(animate)Opacity=.78;
            long opening=Environment.TickCount64;
            ease.Tick+=(_,_)=>{
                float t=Math.Clamp((Environment.TickCount64-opening)/145f,0,1);
                Opacity=1-.22*Math.Pow(1-t,3);
                lift=Math.Clamp((Environment.TickCount64-hoverAt)/145f,0,1);
                if(hot>=0&&hot<count)Invalidate();
                if(t==1&&lift==1)ease.Stop();
            };
            if(animate)ease.Start();
            Disposed+=(_,_)=>ease.Dispose();
            Deactivate+=(_,_)=>Close();
            MouseLeave+=(_,_)=>Highlight(-1);
            MouseMove+=(_,e)=>{
                if(search.TextLength==0&&filter==0&&down>=0&&down<count&&Math.Abs(start.X-e.X)+Math.Abs(start.Y-e.Y)>8*scale)dragging=true;
                Highlight(Index(e.Location));if(dragging)Cursor=Cursors.SizeAll;
            };
            MouseDown+=(_,e)=>{
                int i=Index(e.Location);
                if(e.Button==MouseButtons.Right&&i>=0&&i<count){
                    var path=items[i].File;
                    if(!history.Stars.Remove(path))history.Stars.Add(path);
                    history.Save();Filter(filter);return;
                }
                if(e.Button==MouseButtons.Left){dragging=false;start=e.Location;down=i;Invalidate();}
            };
            MouseUp+=(_,e)=>{
                if(e.Button!=MouseButtons.Left)return;
                int i=down,j=Index(e.Location);down=-1;Invalidate();
                if(dragging){dragging=false;Cursor=Cursors.Default;if(j>=0&&j<count&&i>=0&&i<count&&i!=j)Drop(i,j);return;}
                if(i!=j)return;
                if(i<=-2)Filter(-2-i);else if(i>=0)Choose(i);
            };
            MouseWheel+=(_,e)=>{first=Math.Clamp(first-Math.Sign(e.Delta),0,Math.Max(0,(count+1)/2-rows));Highlight(Index(e.Location));Invalidate();};
        }
        void Highlight(int i){
            if(hot==i)return;
            if(i>=0&&i<count&&SystemInformation.IsMenuAnimationEnabled){
                hoverAt=Environment.TickCount64;lift=0;ease.Start();
            }else lift=1;
            hot=i;Cursor=i==-1?Cursors.Default:Cursors.Hand;Invalidate();
        }
        void Choose(int i){
            if(i==items.Length){
                bar.BeginInvoke((Action)(()=>{bar.Configure();bar.settingsWindow?.ShowGames();}));
                Close();return;
            }
            var path=items[i].File;Close();
            if(Launch(path)&&i<count){
                history.Recent.Remove(path);history.Recent.Insert(0,path);
                history.Recent=history.Recent.Take(14).ToList();history.Save();
            }
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            if(key==Keys.Escape){if(search.TextLength>0)search.Clear();else Close();return true;}
            if(key==(Keys.Control|Keys.F)){navigating=false;search.Focus();search.SelectAll();return true;}
            if(!navigating && search.Focused && key is Keys.Left or Keys.Right)return base.ProcessCmdKey(ref msg,key);
            if(search.TextLength>0 && key==Keys.Enter && (count==0 || hot>=count))return true;
            if(!navigating && search.Focused && key==Keys.Enter){
                if(count>0)Choose(hot>=0&&hot<count?hot:0);
                return true;
            }
            if(!navigating && search.Focused && key is Keys.Down or Keys.Up or Keys.Tab){
                navigating=true;Highlight(count>0?0:items.Length);return true;
            }
            if(key==Keys.Enter&&hot>=0){Choose(hot);return true;}
            int step=key switch{Keys.Down=>2,Keys.Up=>-2,Keys.Left=>-1,Keys.Right or Keys.Tab=>1,_=>0};
            if(step==0)return base.ProcessCmdKey(ref msg,key);
            int limit=search.TextLength==0?items.Length:count-1;
            if(limit<0)return true;
            int i=hot<0?0:Math.Clamp(hot+step,0,limit);
            if(i<count)first=Math.Clamp(first,i/2-rows+1,i/2);
            Highlight(i);return true;
        }
        RectangleF Tile(int i){
            if(i==items.Length)return new(W-128,22,109,33);
            int row=i/2-first;
            return row<0||row>=rows?RectangleF.Empty:new(14+i%2*290,118+row*64,284,59);
        }
        int Index(Point p){
            for(int t=0;t<3;t++)if(Tab(t).Contains(p.X/scale,p.Y/scale))return -2-t;
            for(int i=0;i<=items.Length;i++)if(Tile(i).Contains(p.X/scale,p.Y/scale))return i;
            return -1;
        }
        static Color Tint(Bitmap? icon){
            if(icon==null)return pale;
            Color best=pale;
            float max=0;
            int step=Math.Max(6,icon.Width/9);
            for(int y=2;y<icon.Height;y+=step)for(int x=2;x<icon.Width;x+=step){
                var c=icon.GetPixel(x,y);
                float score=c.GetSaturation()*c.A*(1-Math.Abs(.58f-c.GetBrightness()));
                if(score>max){max=score;best=c;}
            }
            return best;
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var gameTitle=new Font("Segoe UI Semibold",14,FontStyle.Regular,GraphicsUnit.Pixel);
            using var series=new Font("Segoe UI",12,FontStyle.Regular,GraphicsUnit.Pixel);
            var cfg=bar.current;
            RectangleF bounds=new(.5f,.5f,W-1,height-1);
            Stroke(g,bounds,20,Color.FromArgb(cfg.VidroJogos switch{2=>166,1=>95,_=>45},Color.White));
            Color ink=Legible(SafeColor(cfg.Fundo,BackColor),SafeColor(cfg.Texto,Color.White));
            bool light=ink.GetBrightness()<.4f;
            var pale=bar.IsPulso("Jogos")?Pulso.Cyan:light?Color.FromArgb(27,67,100):DesktopBar.pale;
            using var title=new Font("Segoe UI",23,FontStyle.Bold,GraphicsUnit.Pixel);
            DrawText(g,"Bora jogar?",title,ink,new(21,6,190,42));
            DrawText(g,search.TextLength>0?$"{count} resultado(s)":filter==0?$"{count} jogos  ·  Arraste para ordenar":filter==1?$"{count} favoritos":$"{count} recentes",bar.small,pale,new(23,42,174,24));
            for(int t=0;t<3;t++){
                var tab=Tab(t);
                if(filter==t||hot==-2-t)Fill(g,tab,16,Color.FromArgb(filter==t?64:28,pale));
                DrawText(g,tabs[t],bar.bold,filter==t?ink:pale,tab,true);
            }
            Fill(g,new(18,69,W-36,36),12,search.BackColor);
            using(var pen=new Pen(Color.FromArgb(159,209,248),1.6f)){
                g.DrawEllipse(pen,28,80,10,10);g.DrawLine(pen,37,89,41,93);
            }
            if(count==0)DrawText(g,search.TextLength>0?"Nenhum jogo encontrado. Esc limpa a busca.":filter==1?"Clique com o botão direito em um jogo para favoritar.":filter==2?"Os jogos abertos aqui aparecerão nesta lista.":"Adicione seus jogos em Personalizar → Atalhos",bar.body,ink,new(20,111,W-40,48),true);
            int total=(count+1)/2;
            if(total>rows){
                float y=118+rows*64;
                Fill(g,new(22,y,W-44,3),1.5f,Color.FromArgb(36,pale));
                Fill(g,new(22+(W-44f)*first/total,y,(W-44f)*rows/total,3),1.5f,pale);
            }
            for(int i=0;i<=items.Length;i++){
                var r=Tile(i);if(r.IsEmpty)continue;
                if(i==down)r.Inflate(-2,-2);
                if(i>=count)Fill(g,r,17,Color.FromArgb(i==hot?65:29,pale));
                if(i==items.Length){DrawText(g,"Personalizar",bar.bold,pale,r,true);continue;}
                var item=items[i];
                float size=(i==hot?59-6*MathF.Pow(1-lift,3):53)-(i==down?5:0);
                var icon=bar.LoadIcon(item.File);
                if(i<count && i==hot){
                    using var glow=new LinearGradientBrush(r,Color.FromArgb((int)(28+54*lift),Tint(icon)),Color.FromArgb(6,pale),0f);
                    using var path=Rounded(r,16);
                    g.FillPath(glow,path);
                }
                if(icon!=null){
                    var saved=g.Save();
                    g.ResetTransform();
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    int pixels=(int)Math.Round(size*scale);
                    int x=(int)Math.Round((r.X+33)*scale-pixels/2f);
                    int y=(int)Math.Round((r.Y+r.Height/2)*scale-pixels/2f);
                    g.DrawImage(icon,new Rectangle(x,y,pixels,pixels),0,0,icon.Width,icon.Height,GraphicsUnit.Pixel);
                    g.Restore(saved);
                }
                if(i<count&&(history.Stars.Contains(item.File)||hot==i)){
                    var badge=new RectangleF(r.X+43,r.Y+35,20,20);
                    Fill(g,badge,10,Color.FromArgb(241,14,27,45));
                    if(history.Stars.Contains(item.File))DrawText(g,"★",bar.bold,Color.Gold,badge,true);
                    else {using var brush=new SolidBrush(green);g.FillPolygon(brush,new PointF[]{new(badge.X+7,badge.Y+5),new(badge.X+15,badge.Y+10),new(badge.X+7,badge.Y+15)});}
                }
                string name=item.Name;
                var parts=name.Split(": ",2);
                var label=new RectangleF(r.X+69,r.Y,r.Width-75,r.Height);
                if(parts.Length==2){
                    DrawText(g,parts[0],series,pale,new(label.X,r.Y+9,label.Width,20));
                    DrawText(g,parts[1],gameTitle,ink,new(label.X,r.Y+26,label.Width,23));
                }else DrawText(g,name,gameTitle,ink,label);
            }
        }
    }
}
