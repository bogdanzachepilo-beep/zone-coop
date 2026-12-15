using System.IO.Compression;
using ZoneCoop;
internal static class InstallationTests
{
    private static void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Unsafe first installation accepted"); }
    public static void Run(Action<string, Action> test, Func<string,string> folder)
    {
        test("archive cleanup refuses incomplete installation and preserves resume data", () => {
            var root=folder("install-incomplete");Directory.CreateDirectory(Path.Combine(root,"downloads"));Directory.CreateDirectory(Path.Combine(root,"game"));File.WriteAllText(Path.Combine(root,"downloads/base.zip"),"resume");
            Json.Save(Path.Combine(root,".zone-install.json"),new { product="zone-coop",status="installing" });
            if(FirstInstallation.CanCleanArchives(Path.Combine(root,"game")) || FirstInstallation.CleanArchives(Path.Combine(root,"game")).Removed!=0 || !File.Exists(Path.Combine(root,"downloads/base.zip")))throw new Exception("Incomplete download removed");
        });
        test("completed archive cleanup keeps installed mods and profiles", () => {
            var root=folder("install-complete");foreach(var p in new[]{"downloads","game","mods/a","profiles"})Directory.CreateDirectory(Path.Combine(root,p));
            foreach(var p in new[]{"downloads/base.ZIP","downloads/addon.7z","downloads/mod.rar","downloads/left.part","downloads/base.zip.receipt.json","mods/a/keep.zip","profiles/coop_player.key","game/keep.txt","downloads/readme.txt"})File.WriteAllText(Path.Combine(root,p),"keep-or-archive");
            Json.Save(Path.Combine(root,".zone-install.json"),new { product="zone-coop",status="ready" });
            if(!FirstInstallation.CanCleanArchives(Path.Combine(root,"game")))throw new Exception("Cleanup button unavailable");
            var result=FirstInstallation.CleanArchives(Path.Combine(root,"game"));
            if(result.Removed!=5 || FirstInstallation.CanCleanArchives(Path.Combine(root,"game")) || !File.Exists(Path.Combine(root,"mods/a/keep.zip")) || !File.Exists(Path.Combine(root,"profiles/coop_player.key")) || !File.Exists(Path.Combine(root,"game/keep.txt")) || !File.Exists(Path.Combine(root,"downloads/readme.txt")))throw new Exception("Cleanup exceeded archive cache");
        });
        test("GAMMA version comes from the installed game, not definition 920", () => {
            var game=folder("gamma-version");var strings=Path.Combine(game,"gamedata/configs/text/eng");Directory.CreateDirectory(strings);
            File.WriteAllText(Path.Combine(strings,"_game_version.xml"),"<string_table><string id=\"ui_st_game_version\"><text>S.T.A.L.K.E.R. G.A.M.M.A. 0.9.5.1</text></string></string_table>");
            if(GammaInfo.ReadVersion(game)!="0.9.5.1" || GammaInfo.ReadVersion(null) is not null)throw new Exception("Wrong GAMMA version");
            File.WriteAllText(Path.Combine(strings,"_game_version.xml"),"<!DOCTYPE x [<!ENTITY outside SYSTEM 'https://example.test/no'>]><string_table>&outside;</string_table>");
            if(GammaInfo.ReadVersion(game) is not null)throw new Exception("External entity accepted");
        });
        test("first install archive cleanup preserves game and unrelated files",()=>{var root=folder("install-archives");Directory.CreateDirectory(Path.Combine(root,"downloads"));Directory.CreateDirectory(Path.Combine(root,"game"));File.WriteAllText(Path.Combine(root,"game/keep.txt"),"keep");File.WriteAllText(Path.Combine(root,"downloads/base.7z"),"archive");File.WriteAllText(Path.Combine(root,"downloads/keep.txt"),"keep");Json.Save(Path.Combine(root,".zone-install.json"),new{product="zone-coop",status="ready"});var result=FirstInstallation.CleanArchives(Path.Combine(root,"game"));if(result.Removed!=1||!File.Exists(Path.Combine(root,"game/keep.txt"))||!File.Exists(Path.Combine(root,"downloads/keep.txt")))throw new Exception("Unsafe cache cleanup");});
        test("first installation refuses an unrelated nonempty folder", () => { var root=folder("first-unrelated");File.WriteAllText(Path.Combine(root,"keep.txt"),"keep");Reject(()=>FirstInstallation.ValidateRoot(root));if(File.ReadAllText(Path.Combine(root,"keep.txt"))!="keep")throw new Exception("Changed unrelated file"); });
        test("first installation resumes its own folder", () => { var root=folder("first-resume");Json.Save(Path.Combine(root,".zone-install.json"),new { product="zone-coop" });if(FirstInstallation.ValidateRoot(root)!=root)throw new Exception("Own root refused"); });
        test("first installation archive traversal refused", () => { var zip=Path.Combine(folder("first-zip"),"bad.zip");using(var a=ZipFile.Open(zip,ZipArchiveMode.Create)){using var writer=new StreamWriter(a.CreateEntry("../escape.exe").Open());writer.Write("never run");}Reject(()=>FirstInstallation.ExtractRuntime(zip,folder("first-traversal"))); });
        test("first installation incomplete runtime refused", () => { var zip=Path.Combine(folder("first-empty"),"bad.zip");using(var a=ZipFile.Open(zip,ZipArchiveMode.Create)){using var writer=new StreamWriter(a.CreateEntry("arbitrary.exe").Open());writer.Write("never run");}Reject(()=>FirstInstallation.ExtractRuntime(zip,folder("first-incomplete"))); });
    }
}
