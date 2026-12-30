using System.IO;
using System.Reflection;

internal static class InstallerAvailabilityChecks
{
    internal static void Run(Type program)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var transaction = program.GetMethod("RunExclusiveTransaction", flags)!.CreateDelegate<Action<Action>>();
        var guarded = program.GetMethod("RunWhileAppClosed", flags)!.CreateDelegate<Action<string, Action>>();
        var check = program.GetMethod("CheckApplicationAvailable", flags)!.CreateDelegate<Action<string?>>();
        static void ExpectBusy(Action run)
        {
            try { run(); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("DesktopTools is running", StringComparison.Ordinal))
            { return; }
            throw new Exception("Setup did not reject a busy application");
        }

        // Even a dotnet-hosted or renamed app owns this session mutex.
        using (var app = new Mutex(false, @"Local\DesktopTools.App"))
            ExpectBusy(() => transaction(() => throw new Exception("Setup entered the file transaction while the app was open")));

        string name = @"Local\DesktopTools.SetupTest." + Guid.NewGuid().ToString("N");
        guarded(name, () => ExpectBusy(() => guarded(name, () => throw new Exception("Overlapping setup"))));
        try { guarded(name, () => throw new IOException("Fixture failure")); }
        catch (IOException ex) when (ex.Message == "Fixture failure") { }
        guarded(name, () => check(null));
        if (Mutex.TryOpenExisting(name, out var leaked))
        {
            leaked.Dispose();
            throw new Exception("Setup retained the app mutex after completion");
        }

        var root = Directory.CreateTempSubdirectory("DesktopTools-setup-test-");
        try
        {
            string path = Path.Combine(root.FullName, "DesktopTools.exe");
            check(Path.Combine(root.FullName, "absent"));
            check(root.FullName);
            if (File.Exists(path)) throw new Exception("Repair preflight created the missing executable");
            File.WriteAllText(path, "fixture");
            using (var locked = File.OpenRead(path)) ExpectBusy(() => check(root.FullName));
            check(root.FullName);
            if (File.ReadAllText(path) != "fixture") throw new Exception("Setup modified the registered executable during preflight");
        }
        finally { root.Delete(true); }
        Console.WriteLine("PASS setup preflight, app lock, failed transaction retry and locked application files");
    }
}
