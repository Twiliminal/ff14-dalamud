using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Only in the isolated copy used by install.py. Exit before the launcher entry point.
public class StartupHook
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static object Blank(Type t) => RuntimeHelpers.GetUninitializedObject(t);
    static void Require(bool value, string reason)
    {
        if (!value) throw new Exception(reason);
    }

    public static void Initialize()
    {
        try
        {
            Test();
            Environment.Exit(0);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            Environment.Exit(1);
        }
    }

    static void Test()
    {
        var asm = Assembly.Load("XIVLauncher.Core");
        Type T(string name) => asm.GetType("XIVLauncher.Core." + name, true)!;
        var app = Blank(T("LauncherApp"));
        var main = Blank(T("Components.MainPage.MainPage"));
        var qr = Blank(T("Components.QrEntryPage"));
        var pageApp = T("Components.Page").GetField("<App>k__BackingField", Flags)!;
        pageApp.SetValue(main, app);
        pageApp.SetValue(qr, app);
        var a = app.GetType();
        a.GetField("qrEntryPage", Flags)!.SetValue(app, qr);
        a.GetField("mainPage", Flags)!.SetValue(app, main);
        a.GetField("<LoadingPage>k__BackingField", Flags)!.SetValue(app, Blank(T("Components.LoadingPage.LoadingPage")));
        var state = a.GetProperty("State")!;
        var show = main.GetType().GetMethod("<TryLoginToGame>b__26_1", Flags)!;
        var pressed = qr.GetType().GetProperty("Cancelled", Flags)!;
        var callback = a.GetField("pendingQrCancel", Flags);
        var cts = main.GetType().GetField("loginCts", Flags)!;
        var bytes = new byte[] { 1, 4, 7 };
        void Start(CancellationTokenSource token)
        {
            cts.SetValue(main, token);
            show.Invoke(main, new object[] { bytes });
            Require(state.GetValue(app)!.ToString() == "QrEntry" &&
                ReferenceEquals(bytes, a.GetField("qrBytes")!.GetValue(app)), "QR page not shown");
        }
        void Leave(string name) => state.SetValue(app, Enum.Parse(state.PropertyType, name));
        using var first = new CancellationTokenSource();
        Start(first);
        Thread.Sleep(200);
        Leave("Loading");
        using var process = Process.GetCurrentProcess();
        var before = process.TotalProcessorTime;
        var timer = Stopwatch.StartNew();
        Thread.Sleep(1800);
        var cpu = (process.TotalProcessorTime - before).TotalSeconds * 100 / timer.Elapsed.TotalSeconds;
        Console.WriteLine($"QR idle CPU {cpu:F2}% of one core ({RuntimeInformation.ProcessArchitecture})");
        Require(!first.IsCancellationRequested, "Unexpected cancellation on success");
        if (Environment.GetEnvironmentVariable("QR_CHECK") == "original")
        {
            Require(callback == null, "Expected unpatched copy");
            Console.WriteLine("QR_BASELINE_OK");
            return;
        }
        Require(callback != null && callback.GetValue(app) == null, "Handler not released");
        pressed.SetValue(qr, true);
        Require(!first.IsCancellationRequested, "Late click after success");
        using var second = new CancellationTokenSource();
        Start(second);
        Require(!(bool)pressed.GetValue(qr)! && !second.IsCancellationRequested, "Retry not reset");
        pressed.SetValue(qr, true);
        Require(second.IsCancellationRequested && callback!.GetValue(app) == null, "Cancel not delivered");
        using var third = new CancellationTokenSource();
        cts.SetValue(main, third);
        pressed.SetValue(qr, true);
        Require(!third.IsCancellationRequested, "Duplicate click cancelled another request");
        Start(third);
        a.GetMethod("CloseQr")!.Invoke(app, null);
        pressed.SetValue(qr, true);
        Require(!third.IsCancellationRequested && callback!.GetValue(app) == null, "Late click after close");
        for (int i = 0; i < 100; i++)
        {
            Start(third);
            Require(callback!.GetValue(app) is Action && !(bool)pressed.GetValue(qr)!, "Callback not armed");
            Leave(i % 2 == 0 ? "Main" : "Loading");
            Require(callback.GetValue(app) == null && !third.IsCancellationRequested, "Callback leaked");
        }
        Require(cpu < 15, "Worker still busy");
        Console.WriteLine("QR_CHECKS_OK");
    }
}
