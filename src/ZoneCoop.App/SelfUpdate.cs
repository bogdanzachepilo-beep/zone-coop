using System.Diagnostics;

namespace ZoneCoop;

internal sealed class UpdateRequest
{
    public string Folder { get; set; } = "";
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public int ParentPid { get; set; }
    public long ParentStartTicks { get; set; }
}
internal static class SelfUpdate
{
    public static async Task StartAsync(VerifiedChannel channel, string source)
    {
        var current = Environment.ProcessPath ?? throw new IOException("Не визначено файл лаунчера.");
        var folder = Path.Combine(Program.DataRoot, "self-updates", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "channel.json"), channel.Payload); File.WriteAllText(Path.Combine(folder, "channel.sig"), channel.Signature);
        var staged = Path.Combine(folder, "ZoneCoop.new.exe"); File.Copy(source, staged);
        var helper = Path.Combine(folder, "ZoneCoop.Update.exe"); File.Copy(current, helper);
        using var process = Process.GetCurrentProcess();
        var request = new UpdateRequest { Folder = folder, Source = staged, Target = current, ParentPid = Environment.ProcessId, ParentStartTicks = process.StartTime.ToUniversalTime().Ticks };
        var requestPath = Path.Combine(folder, "request.json"); Json.Save(requestPath, request);
        var info = new ProcessStartInfo(helper) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder };
        info.ArgumentList.Add("--apply-launcher-update"); info.ArgumentList.Add(requestPath);
        using var helperProcess = Process.Start(info) ?? throw new IOException("Не вдалося запустити оновлення лаунчера.");
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!File.Exists(Path.Combine(folder, "ready")))
        {
            if (helperProcess.HasExited || DateTime.UtcNow >= deadline) throw new IOException("Помічник оновлення не готовий. Поточний лаунчер збережений.");
            await Task.Delay(100);
        }
    }
    public static void Apply(string requestPath)
    {
        var allowed = Path.GetFullPath(Path.Combine(Program.DataRoot, "self-updates")) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(requestPath);
        if (!path.StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Неприпустимий запит оновлення лаунчера.");
        var request = Json.Read<UpdateRequest>(File.ReadAllText(path));
        var folder = Path.GetDirectoryName(path)!;
        if (Path.GetFullPath(request.Folder) != folder || Path.GetFullPath(request.Source) != Path.Combine(folder, "ZoneCoop.new.exe")) throw new InvalidDataException("Неприпустимі файли оновлення.");
        using var http = new HttpClient(); var trust = new TrustedUpdates(Program.PublicKey(), http);
        var channel = trust.Verify(File.ReadAllBytes(Path.Combine(folder, "channel.json")), File.ReadAllText(Path.Combine(folder, "channel.sig")));
        var artifact = channel.Data.Launcher ?? throw new InvalidDataException("Немає опису оновлення лаунчера.");
        if (TrustedUpdates.VersionOf(artifact.Version!) <= TrustedUpdates.VersionOf(Program.AppVersion) || !TrustedUpdates.Matches(request.Source, artifact)) throw new InvalidDataException("Новий лаунчер не пройшов перевірку.");
        var target = Path.GetFullPath(request.Target);
        using (var parent = Process.GetProcessById(request.ParentPid))
        {
            if (parent.StartTime.ToUniversalTime().Ticks != request.ParentStartTicks || !string.Equals(parent.MainModule?.FileName, target, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Змінився процес попереднього лаунчера.");
            File.WriteAllText(Path.Combine(folder, "ready"), "ok");
            if (!parent.WaitForExit(30000)) throw new IOException("Попередній лаунчер ще відкритий. Закрийте його й повторіть оновлення.");
        }
        var backup = Path.Combine(folder, "ZoneCoop.previous.exe");
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".update";
        File.Copy(request.Source, temp);
        try
        {
            File.Copy(target, backup); File.Move(temp, target, true);
            using var restarted = Process.Start(new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target)! }) ?? throw new IOException("Не вдалося відкрити оновлений лаунчер.");
        }
        catch
        {
            if (File.Exists(backup)) { if (File.Exists(target)) File.Delete(target); File.Copy(backup, target); }
            throw;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
