using System.Runtime.InteropServices;

internal static class Startup {
    static string ShortcutPath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"Viglipso.lnk");

    public static bool Enabled=>File.Exists(ShortcutPath);

    public static void Set(bool enabled){
        string path=ShortcutPath;
        if(!enabled){
            File.Delete(path);
            return;
        }
        string executable=Environment.ProcessPath??throw new IOException("Não foi possível localizar o executável do painel.");
        var shellType=Type.GetTypeFromProgID("WScript.Shell")??throw new IOException("O Windows não disponibilizou o editor de atalhos.");
        dynamic? shell=null,link=null;
        try{
            shell=Activator.CreateInstance(shellType);
            link=shell!.CreateShortcut(path);
            link.TargetPath=executable;
            link.Arguments="";
            link.WorkingDirectory=AppContext.BaseDirectory;
            link.Description="Abrir o Viglipso ao entrar no Windows";
            link.Save();
        }finally{
            if(link!=null)Marshal.ReleaseComObject(link);
            if(shell!=null)Marshal.ReleaseComObject(shell);
        }
    }
}
