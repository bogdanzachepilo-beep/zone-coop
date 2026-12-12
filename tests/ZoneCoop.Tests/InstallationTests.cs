using System.IO.Compression;
using ZoneCoop;
internal static class InstallationTests
{
    private static void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Unsafe first installation accepted"); }
    public static void Run(Action<string, Action> test, Func<string,string> folder)
    {
        test("first install archive cleanup preserves game and unrelated files",()=>{var root=folder("install-archives");Directory.CreateDirectory(Path.Combine(root,"downloads"));Directory.CreateDirectory(Path.Combine(root,"game"));File.WriteAllText(Path.Combine(root,"game/keep.txt"),"keep");File.WriteAllText(Path.Combine(root,"downloads/base.7z"),"archive");File.WriteAllText(Path.Combine(root,"downloads/keep.txt"),"keep");Json.Save(Path.Combine(root,".zone-install.json"),new{product="zone-coop",status="ready"});var result=FirstInstallation.CleanArchives(Path.Combine(root,"game"));if(result.Removed!=1||!File.Exists(Path.Combine(root,"game/keep.txt"))||!File.Exists(Path.Combine(root,"downloads/keep.txt")))throw new Exception("Unsafe cache cleanup");});
        test("first installation refuses an unrelated nonempty folder", () => { var root=folder("first-unrelated");File.WriteAllText(Path.Combine(root,"keep.txt"),"keep");Reject(()=>FirstInstallation.ValidateRoot(root));if(File.ReadAllText(Path.Combine(root,"keep.txt"))!="keep")throw new Exception("Changed unrelated file"); });
        test("first installation resumes its own folder", () => { var root=folder("first-resume");Json.Save(Path.Combine(root,".zone-install.json"),new { product="zone-coop" });if(FirstInstallation.ValidateRoot(root)!=root)throw new Exception("Own root refused"); });
        test("first installation archive traversal refused", () => { var zip=Path.Combine(folder("first-zip"),"bad.zip");using(var a=ZipFile.Open(zip,ZipArchiveMode.Create)){using var writer=new StreamWriter(a.CreateEntry("../escape.exe").Open());writer.Write("never run");}Reject(()=>FirstInstallation.ExtractRuntime(zip,folder("first-traversal"))); });
        test("first installation incomplete runtime refused", () => { var zip=Path.Combine(folder("first-empty"),"bad.zip");using(var a=ZipFile.Open(zip,ZipArchiveMode.Create)){using var writer=new StreamWriter(a.CreateEntry("arbitrary.exe").Open());writer.Write("never run");}Reject(()=>FirstInstallation.ExtractRuntime(zip,folder("first-incomplete"))); });
    }
}
