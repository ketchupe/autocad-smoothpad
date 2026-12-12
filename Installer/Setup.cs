using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyVersion("0.8.1.0")]
[assembly: AssemblyProduct("SmoothPan Adaptive for AutoCAD 2027")]
class Setup {
    const string bundle = "SmoothPan2027.bundle";
    const string dll = "SmoothPan.PanZoomAdaptive08.dll";
    const string xml = "PackageContents.xml";
    const string title = "SmoothPan 0.8.1 for AutoCAD 2027";
    static string Binary(string root) { return Path.Combine(root,"Contents","Windows",dll); }
    static void Extract(string resource,string path) {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write)) stream.CopyTo(output);
    }
    static string Install(string root) {
        string dest=Path.Combine(root,bundle);
        string stage=Path.Combine(root,Path.GetRandomFileName());
        string backup=null;
        Directory.CreateDirectory(Path.GetDirectoryName(Binary(stage)));
        try {
            Extract(xml,Path.Combine(stage,xml));
            Extract(dll,Binary(stage));
            if(AssemblyName.GetAssemblyName(Binary(stage)).Version.ToString()!="0.8.1.0")
                throw new InvalidDataException("Unexpected plugin version.");
            if(Directory.Exists(dest)) {
                if(!File.Exists(Binary(dest)) || !File.ReadAllText(Path.Combine(dest,xml)).Contains("SmoothPanAdaptive2027"))
                    throw new IOException("Unrecognized bundle at "+dest+". Move it aside before installing.");
                backup=Path.Combine(root,"SP27-old-"+Path.GetRandomFileName());
                Directory.Move(dest,backup);
            }
            try { Directory.Move(stage,dest); }
            catch { if(backup!=null) Directory.Move(backup,dest); throw; }
            return backup;
        } finally {
            if(Directory.Exists(stage)) Directory.Delete(stage,true);
        }
    }
    [STAThread] static int Main(string[] args) {
        bool test=args.Length==1 && args[0]=="--self-test";
        try {
            if(test) {
                string dir=Path.Combine(Path.GetTempPath(),Path.GetRandomFileName());
                Directory.CreateDirectory(dir);
                try {
                    if(Install(dir)!=null) return 2;
                    string original=Path.Combine(dir,bundle);
                    File.WriteAllText(Path.Combine(original,"test.txt"),"old");
                    string old=Install(dir);
                    if(!File.Exists(Path.Combine(old,"test.txt")) || !File.Exists(Binary(original))) return 3;
                    File.WriteAllText(Path.Combine(original,xml),"unknown");
                    try { Install(dir); return 4; } catch(IOException) {}
                    return File.ReadAllText(Path.Combine(original,xml))=="unknown"?0:5;
                } finally { Directory.Delete(dir,true); }
            }
            if(args.Length!=0) return 6;
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Autodesk","ApplicationPlugins");
            if(MessageBox.Show("Install or update SmoothPan for this user?\n\n"+Path.Combine(root,bundle)+"\n\nClose AutoCAD before continuing.",title,MessageBoxButtons.OKCancel)!=DialogResult.OK) return 1;
            if(Process.GetProcessesByName("acad").Length>0) throw new IOException("Close AutoCAD and run setup again.");
            string backup=Install(root);
            MessageBox.Show("Installed. Start AutoCAD 2027 and run SP8STATUS."+(backup==null?"":"\nPrevious version saved in "+backup),title);
            return 0;
        } catch(Exception e) {
            if(test) Console.Error.WriteLine(e); else MessageBox.Show(e.Message,title,MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 10;
        }
    }
}


