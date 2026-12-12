using System.Runtime.InteropServices;

namespace ZoneCoop;
internal static class DesktopShortcut
{
    public static string Create()
    {
        var exe = Environment.ProcessPath ?? throw new IOException("Не визначено файл Zone Coop.");
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); Directory.CreateDirectory(desktop);
        var path = Path.Combine(desktop, "Zone Coop.lnk");
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new IOException("Служба ярликів Windows недоступна.");
        object? shell = null, shortcut = null;
        try
        {
            shell = Activator.CreateInstance(type) ?? throw new IOException("Не вдалося створити ярлик.");
            dynamic automation = shell; shortcut = automation.CreateShortcut(path); dynamic link = shortcut;
            link.TargetPath = exe; link.WorkingDirectory = Path.GetDirectoryName(exe)!; link.IconLocation = exe + ",0"; link.Description = "Zone Coop — наш спільний світ"; link.Save(); return path;
        }
        finally { if (shortcut is not null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut); if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell); }
    }
}
