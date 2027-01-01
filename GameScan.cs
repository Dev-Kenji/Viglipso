using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

internal sealed partial class DesktopBar {
    internal record InstalledGame(string Id,string Name,string Url,string Icon,string Exe,string Marker);
    bool scanningGames;
    long nextGameScan;
    static async Task<InstalledGame[]> FindInstalledGames(){
        var node=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"nodejs","node.exe");
        var script=Path.Combine(AppContext.BaseDirectory,"GameScan","scan.cjs");
        var steam=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
        using var proc=new Process{StartInfo=new(node){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8,ArgumentList={script,steam,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)}}};
        using var timeout=new CancellationTokenSource(20000);
        proc.Start();
        try{
            proc.BeginErrorReadLine();
            var output=proc.StandardOutput.ReadToEndAsync(timeout.Token);
            await proc.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if(proc.ExitCode!=0)throw new IOException();
            return JsonSerializer.Deserialize<InstalledGame[]>(await output.ConfigureAwait(false))??[];
        }finally{if(!proc.HasExited)proc.Kill(true);}
    }
    static string GameKey(string s)=>string.Concat(s.Normalize(NormalizationForm.FormD).Where(char.IsLetterOrDigit)).ToUpperInvariant();
    internal static bool MergeGames(Settings next,InstalledGame[] found,string dir){
        bool reconciled=RestoreInstalled(next,found);
        var titles=next.Atalhos.Select(a=>GameKey(a.Name)).ToHashSet();
        var paths=next.Atalhos.Select(a=>a.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool changed=false;
        foreach(var game in found){
            if(next.ImportedGames.Contains(game.Id)||!System.Text.RegularExpressions.Regex.IsMatch(game.Id,@"^[a-zA-Z0-9_-]+$")||
               !Uri.TryCreate(game.Url,UriKind.Absolute,out var uri)||uri.Scheme is not ("steam" or "hydralauncher" or "com.epicgames.launcher")||
               game.Url.IndexOfAny(['\r','\n'])>=0)continue;
            string key=GameKey(game.Name);
            string path=Path.Combine(dir,game.Id+".url"),ico=Path.ChangeExtension(path,".ico");
            if(!titles.Contains(key)&&!paths.Contains(path)){
                Directory.CreateDirectory(dir);
                string icon=game.Icon;
                try{
                    if(File.Exists(game.Icon)){File.Copy(game.Icon,ico,true);icon=ico;}
                    else if(File.Exists(game.Exe)){
                        using var image=Icon.ExtractAssociatedIcon(game.Exe);
                        if(image!=null){using var stream=File.Create(ico);image.Save(stream);icon=ico;}
                    }
                }catch(Exception ex) when(ex is ArgumentException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException){
                    icon=game.Exe;
                }
                File.WriteAllLines(path,["[InternetShortcut]","URL="+game.Url,"IconIndex=0","IconFile="+icon],new UTF8Encoding(false));
                next.Atalhos.Add(new(game.Name,path));
                titles.Add(key);paths.Add(path);
            }
            next.ImportedGames.Add(game.Id);
            changed=true;
        }
        return TrackInstalls(next,found,dir)||changed||reconciled;
    }
    static bool RestoreInstalled(Settings next,InstalledGame[] found){
        bool changed=false;
        foreach(var game in found){
            if(!next.GameInstalls.TryGetValue(game.Id,out var old))continue;
            var hidden=next.UninstalledGames.Find(a=>a.File==old.Link);
            if(hidden==null||next.Atalhos.Any(a=>a.File==old.Link||GameKey(a.Name)==GameKey(game.Name)))continue;
            next.UninstalledGames.Remove(hidden);
            if(File.Exists(hidden.File))next.Atalhos.Add(hidden);
            else next.ImportedGames.Remove(game.Id);
            changed=true;
        }
        return changed;
    }
    static bool Missing(string marker){
        if(string.IsNullOrWhiteSpace(marker)||!Path.IsPathFullyQualified(marker)||!Directory.Exists(Path.GetPathRoot(marker)))return false;
        if(marker.EndsWith(".acf",StringComparison.OrdinalIgnoreCase)&&!Directory.Exists(Path.GetDirectoryName(marker)))return false;
        try{File.GetAttributes(marker);return false;}
        catch(FileNotFoundException){return true;}
        catch(DirectoryNotFoundException){return true;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
    }
    static bool TrackInstalls(Settings next,InstalledGame[] found,string dir){
        bool changed=false;
        var cmp=StringComparer.OrdinalIgnoreCase;
        var live=found.Select(g=>g.Id).ToHashSet();
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach(var game in found){
            if(!next.ImportedGames.Contains(game.Id)||string.IsNullOrEmpty(game.Marker))continue;
            next.GameInstalls.TryGetValue(game.Id,out var prior);
            var entry=next.Atalhos.Find(a=>cmp.Equals(a.File,prior?.Link??Path.Combine(dir,game.Id+".url"))) ??
                next.Atalhos.Find(a=>GameKey(a.Name)==GameKey(game.Name));
            if(entry==null||!cmp.Equals(Path.GetDirectoryName(entry.File),dir))continue;
            var stem=Path.GetFileNameWithoutExtension(entry.File);
            if(!cmp.Equals(stem,game.Id)&&!next.GameInstalls.Values.Any(v=>cmp.Equals(v.Link,entry.File))&&
                !(GameKey(stem)==GameKey(game.Name)&&next.LegacyImport))continue;
            var install=new GameInstall(entry.File,game.Marker);
            if(install!=prior){next.GameInstalls[game.Id]=install;changed=true;}
        }
        if(next.LegacyImport&&next.ImportedGames.All(live.Contains)){next.LegacyImport=false;changed=true;}
        foreach(var group in next.GameInstalls.GroupBy(kv=>kv.Value.Link,cmp).ToArray()){
            var entry=next.Atalhos.Find(a=>cmp.Equals(a.File,group.Key));
            if(entry==null||!cmp.Equals(Path.GetDirectoryName(entry.File),dir))continue;
            bool missing=group.All(kv=>!live.Contains(kv.Key)&&Missing(kv.Value.Marker));
            if(missing&&group.All(kv=>kv.Value.MissingSince>0&&now-kv.Value.MissingSince>=30)){
                next.Atalhos.Remove(entry);
                next.UninstalledGames.Add(entry);
                changed=true;
                continue;
            }
            foreach(var (id,item) in group){
                long since=missing?(item.MissingSince==0?now:item.MissingSince):0;
                if(since!=item.MissingSince){next.GameInstalls[id]=item with{MissingSince=since};changed=true;}
            }
        }
        return changed;
    }
    async void ScanGames(bool onOpen=false){
        long now=Environment.TickCount64;
        if(Environment.GetEnvironmentVariable("VIGLIPSO_GAME_SCAN")!="1")return;
        if(scanningGames||settingsWindow!=null||(!onOpen&&now<nextGameScan)||!current.Visiveis["Jogos"])return;
        scanningGames=true;
        nextGameScan=now+120000;
        try{
            var found=await Task.Run(FindInstalledGames);
            if(IsDisposed||Disposing||settingsWindow!=null)return;
            var next=saved.Clone();
            bool changed=MergeGames(next,found,Path.Combine(Store.DirectoryPath,"Jogos"));
            if(next.GameInstalls.Values.Any(v=>v.MissingSince>0&&next.Atalhos.Any(a=>a.File==v.Link)))nextGameScan=now+35000;
            if(!changed)return;
            Store.Save(next);
            bool libraryChanged=!next.Atalhos.SequenceEqual(saved.Atalhos);
            saved=next;current=next.Clone();
            if(libraryChanged&&games is {IsDisposed:false})games.RefreshLibrary();
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException or OperationCanceledException or System.ComponentModel.Win32Exception or System.Security.SecurityException or ArgumentException){
            nextGameScan=Environment.TickCount64+30000;
        }finally{scanningGames=false;}
    }
}
