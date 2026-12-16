using System.Reflection;
using System.Runtime.InteropServices;
using KeyboundAuto.Core.Reading;
using KeyboundAuto.Core.WordAutomation;
using KeyboundAuto.Input;

// Every ready-path test below uses BOTH an offline evidence stub AND a fake native API.
// No real client acceptance record is created and no real key is injected.
var tests = new (string Name,Action Test)[]
{
    ("Default evidence source keeps commit unavailable and sends no key",()=>
    {
        var native=new FakeControlApi();var b=new CommitInputBackend(Context(),native);
        Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(native.Events.Count==0);
    }),
    ("A default invalid context cannot enable commit",()=>
    {
        var native=new FakeControlApi();var proof=new OfflineEvidenceStub{Enabled=true,Session=default};
        var b=new CommitInputBackend(default,native,proof);Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(native.Events.Count==0);
    }),
    ("Unacknowledged offline stub cannot enable commit",()=>
    {
        var (b,n,p)=Setup();p.Enabled=false;Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Evidence from another game session is refused",()=>
    {
        var (b,n,p)=Setup();p.Session=p.Session with {GameSessionId="other-offline-session"};
        Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Evidence from another plugin session is refused",()=>
    {
        var (b,n,p)=Setup();p.Session=p.Session with {PluginSessionId="other-offline-plugin"};
        Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Evidence from another runtime fingerprint is refused",()=>
    {
        var (b,n,p)=Setup();p.Session=p.Session with {RuntimeFingerprint="other-offline-runtime"};
        Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Unsupported host cannot send Return even with the offline stub",()=>
    {
        var (b,n,p)=Setup();n.IsSupported=false;Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("An evidence source exception fails closed",()=>
    {
        var (b,n,p)=Setup();p.Throw=true;Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Return event builder uses VK_RETURN and no Unicode flag",()=>
    {
        var method=typeof(Win32InputApi).GetMethod("CreateCommitInput",BindingFlags.NonPublic|BindingFlags.Static)!;
        foreach(var up in new[]{false,true})
        {
            var input=method.Invoke(null,[up])!;var inputType=input.GetType();
            Assert(Marshal.SizeOf(inputType)==40 && Marshal.OffsetOf(inputType,"Keyboard")==8);
            Assert((uint)inputType.GetField("Type")!.GetValue(input)! == 1);
            var keyboard=inputType.GetField("Keyboard")!.GetValue(input)!;var kt=keyboard.GetType();
            Assert((ushort)kt.GetField("VirtualKey")!.GetValue(keyboard)! == 0x0D);
            Assert((ushort)kt.GetField("Scan")!.GetValue(keyboard)! == 0);
            var flags=(uint)kt.GetField("Flags")!.GetValue(keyboard)!;
            Assert(flags==(up?2u:0u) && (flags&4u)==0);
        }
    }),
    ("Native control whitelist rejects Escape and arbitrary keys before PInvoke",()=>
    {
        var api=new Win32InputApi();foreach(var key in new ushort[]{0x1B,0x41,0,0x10})
            Assert(api.SendControl(key,false,out var error)==0 && error==87);
    }),
    ("Foreground loss blocks Return down",()=>
    {
        var (b,n,p)=Setup();n.Focused=false;Assert(!b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("A focus race detected by the second pre-send check blocks down",()=>
    {
        var (b,n,p)=Setup();n.LoseFocusOnSecondCheck=true;
        Assert(!b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0 && n.FocusChecks==2);
    }),
    ("Physical modifier keys block Return down",()=>
    {
        var (b,n,p)=Setup();n.Modifiers=true;Assert(!b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Already pressed physical Return is never acquired or released",()=>
    {
        var (b,n,p)=Setup();n.ReturnPressed=true;Assert(!b.TryCommitDown(Attempt(),out _));b.Cancel();Assert(n.Events.Count==0);
    }),
    ("Open IME blocks Return down",()=>
    {
        var (b,n,p)=Setup();n.Ime="Open";Assert(!b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Keyboard layout change invalidates transport readiness at send time",()=>
    {
        var (b,n,p)=Setup();n.Layout="0x804";Assert(!b.IsAvailable && !b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Wine runtime change blocks Return down",()=>
    {
        var (b,n,p)=Setup();n.WineVersion="changed-offline-wine";Assert(!b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==0);
    }),
    ("Submission attempts must match the current game session",()=>
    {
        var (b,n,p)=Setup();Assert(!b.TryCommitDown(Attempt() with{Identity=new("wrong-session",1,1)},out _));Assert(n.Events.Count==0);
    }),
    ("Missing attempt identity or invalid target text sends no Return",()=>
    {
        var (b,n,p)=Setup();foreach(var a in new[]{Attempt() with{AttemptId=""},Attempt() with{AttemptId=new string('x',129)},Attempt() with{Identity=default},Attempt() with{TargetText="\r"}})
            Assert(!b.TryCommitDown(a,out _));Assert(n.Events.Count==0);
    }),
    ("Stubbed readiness transports exactly one Return down and a separate Return up",()=>
    {
        var (b,n,p)=Setup();var a=Attempt();Assert(b.IsAvailable && b.TryCommitDown(a,out _));
        Assert(n.Events.Count==1 && n.Events[0]==(0x0D,false) && b.IsHoldingReturn);
        Assert(b.TryCommitUp(a,out _));Assert(n.Events.Count==2 && n.Events[1]==(0x0D,true) && !b.IsHoldingReturn);
        Assert(b.Status.Contains("acceptance has not been inferred",StringComparison.Ordinal));
    }),
    ("A held Return prevents any additional down",()=>
    {
        var (b,n,p)=Setup();Assert(b.TryCommitDown(Attempt(),out _));Assert(!b.TryCommitDown(Attempt("other"),out _));
        Assert(n.Events.Count==1);b.Cancel();
    }),
    ("Wrong submission attempt cannot release another attempt's Return",()=>
    {
        var (b,n,p)=Setup();Assert(b.TryCommitDown(Attempt(),out _));Assert(!b.TryCommitUp(Attempt("other"),out _));
        Assert(b.IsHoldingReturn && n.Events.Count==1);b.Cancel();Assert(n.Events.Count==2);
    }),
    ("Cancel releases only the owned Return and never Escape",()=>
    {
        var (b,n,p)=Setup();Assert(b.TryCommitDown(Attempt(),out _));b.Cancel();b.Cancel();
        Assert(n.Events.SequenceEqual(new[]{((ushort)0x0D,false),((ushort)0x0D,true)}));
    }),
    ("Cancellation still releases after focus and evidence are lost",()=>
    {
        var (b,n,p)=Setup();Assert(b.TryCommitDown(Attempt(),out _));n.Focused=false;p.Enabled=false;b.Cancel();
        Assert(!b.IsHoldingReturn && n.Events.Count==2 && n.Events[1].Up);
    }),
    ("A cancelled attempt cannot resend Return down",()=>
    {
        var (b,n,p)=Setup();Assert(b.TryCommitDown(Attempt(),out _));b.Cancel();
        Assert(!b.TryCommitDown(Attempt(),out _));Assert(n.Events.Count==2);
    }),
    ("A released attempt cannot resend Return down without a new attempt identity",()=>
    {
        var (b,n,p)=Setup();var a=Attempt();Assert(b.TryCommitDown(a,out _));Assert(b.TryCommitUp(a,out _));
        Assert(!b.TryCommitDown(a,out _));Assert(b.TryCommitDown(Attempt("different"),out _));b.Cancel();
    }),
    ("Zero native down acceptance is a hard failure with no retry or fabricated keyup",()=>
    {
        var (b,n,p)=Setup();n.NextDownCount=0;Assert(!b.TryCommitDown(Attempt(),out _));
        Assert(!b.IsAvailable && !b.IsHoldingReturn && n.Events.Count==1);
        Assert(!b.TryCommitDown(Attempt("new"),out _));b.Cancel();Assert(n.Events.Count==1);
    }),
    ("An uncertain down exception is cleaned up and never retried",()=>
    {
        var (b,n,p)=Setup();n.ThrowOnNextDown=true;Assert(!b.TryCommitDown(Attempt(),out _));
        Assert(!b.IsAvailable && !b.IsHoldingReturn && n.Events.Count==2 && n.Events[1].Up);
        Assert(!b.TryCommitDown(Attempt("new"),out _));Assert(n.Events.Count==2);
    }),
    ("Cancel exposes a failed release and retains owned Return for later cleanup",()=>
    {
        var (b,n,p)=Setup();Assert(b.TryCommitDown(Attempt(),out _));n.NextUpCount=0;
        var threw=false;try{b.Cancel();}catch(InvalidOperationException){threw=true;}
        Assert(threw && b.IsHoldingReturn && !b.IsAvailable);b.Cancel();
        Assert(!b.IsHoldingReturn && n.Events.Count==3 && n.Events.Skip(1).All(e=>e.Up));
    }),
    ("Keyup failure cannot be hidden by a subsequent down attempt",()=>
    {
        var (b,n,p)=Setup();var a=Attempt();Assert(b.TryCommitDown(a,out _));n.NextUpCount=0;
        Assert(!b.TryCommitUp(a,out _));Assert(!b.TryCommitDown(Attempt("other"),out _));Assert(n.Events.Count==2);b.Cancel();
    }),
    ("Session attempt history fails closed at its finite bound",()=>
    {
        var (b,n,p)=Setup();for(var i=0;i<CommitInputBackend.MaximumSessionAttempts;i++)
        {var a=Attempt($"offline-{i}");Assert(b.TryCommitDown(a,out _));Assert(b.TryCommitUp(a,out _));}
        Assert(!b.TryCommitDown(Attempt("overflow"),out _));Assert(n.Events.Count==2*CommitInputBackend.MaximumSessionAttempts);
    }),
    ("One validated calibration transport does not grant readiness or fabricate an ACK",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();var s=CalibrationSnapshot(a);
        Assert(!b.IsAvailable && b.TryCalibrationCommitDown(a,s,CalibrationTime(),out _));
        Assert(n.Events.Count==1 && n.Events[0]==(0x0D,false) && b.IsHoldingReturn && !b.IsAvailable);
        Assert(s.Acknowledgment is null && b.TryCommitUp(a,out _));
        Assert(!b.IsAvailable && !b.TryCommitDown(CalibrationAttempt("another"),out _));Assert(n.Events.Count==2);
    }),
    ("Each missing data-validation claim blocks calibration before native inspection",()=>
    {
        foreach(var validation in new[]{
            new WordDataValidation(false,true,true,true,true),new WordDataValidation(true,false,true,true,true),
            new WordDataValidation(true,true,false,true,true),new WordDataValidation(true,true,true,false,true),
            new WordDataValidation(true,true,true,true,false)})
        {
            var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
            Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{Validation=validation},CalibrationTime(),out _));
            Assert(n.Events.Count==0 && n.DiagnosticReads==0);
        }
    }),
    ("Unavailable or missing validation snapshots cannot authorize calibration",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
        Assert(!b.TryCalibrationCommitDown(a,WordStateSnapshot.Unavailable(CalibrationTime(),"offline unavailable"),CalibrationTime(),out _));
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{Validation=null!},CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("An incomplete, excess, different or null canonical buffer cannot authorize calibration",()=>
    {
        foreach(var buffer in new[]{"","围","围剿x","weijiao","围剿 ",null})
        {
            var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
            Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{CanonicalBuffer=buffer!},CalibrationTime(),out _));
            Assert(n.Events.Count==0 && n.DiagnosticReads==0);
        }
    }),
    ("Calibration requires an exact target-text match with the attempted word",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{TargetText="可琳",CanonicalBuffer="可琳"},CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Calibration requires the exact session, generation, target sequence and slot identity",()=>
    {
        foreach(var identity in new[]{new TargetIdentity("wrong-offline-session",1,1),new TargetIdentity("offline-game-session",2,1),
            new TargetIdentity("offline-game-session",1,2),new TargetIdentity("offline-game-session",1,1,1)})
        {
            var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
            Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{Identity=identity},CalibrationTime(),out _));
            Assert(n.Events.Count==0 && n.DiagnosticReads==0);
        }
    }),
    ("Even mutually matching attempt and snapshot cannot use another game session",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt() with{Identity=new("wrong-offline-session",1,1)};
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a),CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Active composition prevents calibration",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{CompositionActive=true},CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Verified game-window focus alone does not prove input-control focus",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{HasInputFocus=false},CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Input-control focus without current game-window focus cannot authorize calibration",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{HasGameFocus=false},CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Calibration requires the actual active game phase",()=>
    {
        foreach(var phase in new[]{WordGamePhase.Unknown,WordGamePhase.Inactive,WordGamePhase.Completed,WordGamePhase.Failed})
        {
            var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
            Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{Phase=phase},CalibrationTime(),out _));
            Assert(n.Events.Count==0 && n.DiagnosticReads==0);
        }
    }),
    ("Stale calibration snapshots send no Return",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{ObservedAt=CalibrationTime(-501)},CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Stale calibration attempts send no Return",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt() with{StartedAt=CalibrationTime(-501)};
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a),CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Future calibration snapshots send no Return",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{ObservedAt=CalibrationTime(1)},CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Future calibration attempts send no Return",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt() with{StartedAt=CalibrationTime(1)};
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a),CalibrationTime(),out _));
        Assert(n.Events.Count==0 && n.DiagnosticReads==0);
    }),
    ("Freshness boundary permits a single calibration transport without readiness",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt() with{StartedAt=CalibrationTime(-500)};
        Assert(b.TryCalibrationCommitDown(a,CalibrationSnapshot(a) with{ObservedAt=CalibrationTime(-500)},CalibrationTime(),out _));
        Assert(!b.IsAvailable && n.Events.Count==1);b.Cancel();
    }),
    ("Calibration still checks native context, focus, modifiers and physical Return",()=>
    {
        var mutations=new Action<FakeControlApi>[]
        {n=>n.Focused=false,n=>n.Modifiers=true,n=>n.ReturnPressed=true,n=>n.Ime="Open",n=>n.Layout="0x804",n=>n.WineVersion="other",n=>n.IsSupported=false};
        foreach(var mutate in mutations)
        {
            var(b,n)=CalibrationSetup();var a=CalibrationAttempt();mutate(n);
            Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a),CalibrationTime(),out _));Assert(n.Events.Count==0);
        }
    }),
    ("A cancelled calibration shares the main attempt latch and cannot resend",()=>
    {
        var(b,n,p)=Setup();var a=CalibrationAttempt();var s=CalibrationSnapshot(a);
        Assert(b.TryCalibrationCommitDown(a,s,CalibrationTime(),out _));b.Cancel();
        Assert(!b.TryCalibrationCommitDown(a,s,CalibrationTime(),out _));Assert(!b.TryCommitDown(a,out _));Assert(n.Events.Count==2);
    }),
    ("A zero-acceptance calibration failure cannot retry with another attempt",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();n.NextDownCount=0;
        Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a),CalibrationTime(),out _));
        a=CalibrationAttempt("second");Assert(!b.TryCalibrationCommitDown(a,CalibrationSnapshot(a),CalibrationTime(),out _));
        Assert(n.Events.Count==1 && !b.IsAvailable);
    }),
    ("Calibration cancellation failures propagate and retain the owned Return",()=>
    {
        var(b,n)=CalibrationSetup();var a=CalibrationAttempt();Assert(b.TryCalibrationCommitDown(a,CalibrationSnapshot(a),CalibrationTime(),out _));
        n.NextUpCount=0;var threw=false;try{b.Cancel();}catch(InvalidOperationException){threw=true;}
        Assert(threw && b.IsHoldingReturn && !b.IsAvailable);b.Cancel();Assert(!b.IsHoldingReturn && n.Events.Count==3);
    }),
};
var failed=0;
foreach(var(name,test) in tests)
{
    try{test();Console.WriteLine($"PASS {name}");}
    catch(Exception e){failed++;Console.Error.WriteLine($"FAIL {name}: {e.Message}");}
}
Console.WriteLine($"Commit transport tests: {tests.Length-failed}/{tests.Length} passed. Offline evidence stubs and fake native calls only; no real client acceptance or keyboard input.");
return failed==0?0:1;

static void Assert(bool condition){if(!condition)throw new InvalidOperationException("Assertion failed.");}
static CommitSessionContext Context()=>new("offline-plugin-session","offline-game-session","offline-runtime-fingerprint","0x409","offline-wine","Closed");
static WordSubmissionAttempt Attempt(string id="offline-attempt")=>new(id,new("offline-game-session",1,1),"围剿",DateTimeOffset.UnixEpoch);
static (CommitInputBackend Backend,FakeControlApi Native,OfflineEvidenceStub Proof) Setup()
{
    var native=new FakeControlApi();var proof=new OfflineEvidenceStub{Enabled=true,Session=Context()};
    return(new(Context(),native,proof),native,proof);
}
static DateTimeOffset CalibrationTime(int milliseconds=0)=>DateTimeOffset.UnixEpoch.AddDays(1).AddMilliseconds(milliseconds);
static WordSubmissionAttempt CalibrationAttempt(string id="offline-calibration")=>Attempt(id) with{StartedAt=CalibrationTime()};
static WordStateSnapshot CalibrationSnapshot(WordSubmissionAttempt a)=>
    new(a.Identity,a.TargetText,a.TargetText,false,true,new(true,true,true,true,true),CalibrationTime(),HasInputFocus:true);
static (CommitInputBackend Backend,FakeControlApi Native) CalibrationSetup()
{
    var native=new FakeControlApi();return(new(Context(),native),native);
}
sealed class OfflineEvidenceStub:ICommitAcceptanceEvidenceSource
{
    public bool Enabled{get;set;}
    public bool Throw{get;set;}
    public CommitSessionContext Session{get;set;}
    public string Status=>"OFFLINE TEST STUB ONLY: no real game acceptance is asserted or recorded.";
    public bool TryGetAcknowledgedSession(out CommitSessionContext session)
    {if(Throw)throw new InvalidOperationException("Offline stub failure.");session=Session;return Enabled;}
}
sealed class FakeControlApi:IWin32ControlApi
{
    public bool IsSupported{get;set;}=true;
    public bool Focused{get;set;}=true;
    public bool Modifiers{get;set;}
    public bool ReturnPressed{get;set;}
    public bool LoseFocusOnSecondCheck{get;set;}
    public int FocusChecks{get;private set;}
    public string Ime{get;set;}="Closed";
    public string Layout{get;set;}="0x409";
    public string WineVersion{get;set;}="offline-wine";
    public uint? NextDownCount{get;set;}
    public uint? NextUpCount{get;set;}
    public bool ThrowOnNextDown{get;set;}
    public int DiagnosticReads{get;private set;}
    public List<(ushort Key,bool Up)> Events{get;}=[];
    public InputRuntimeDiagnostics Diagnose()
    {DiagnosticReads++;return new("Fake Windows","X64","ffxiv_dx11",true,WineVersion,Layout,Ime,IsSupported);}
    public bool IsGameFocused(out string reason)
    {FocusChecks++;var ok=Focused&&!(LoseFocusOnSecondCheck&&FocusChecks>=2);reason=ok?"":"Offline focus loss";return ok;}
    public bool HasPressedModifiers()=>Modifiers;
    public bool IsReturnPressed()=>ReturnPressed;
    public uint SendControl(ushort virtualKey,bool keyUp,out int error)
    {
        if(virtualKey!=0x0D)throw new InvalidOperationException("Fake saw a non-Return control key.");
        Events.Add((virtualKey,keyUp));error=0;
        if(!keyUp&&ThrowOnNextDown){ThrowOnNextDown=false;throw new ExternalException("Offline uncertain insertion.");}
        var count=(keyUp?NextUpCount:NextDownCount)??1u;
        if(keyUp)NextUpCount=null;else NextDownCount=null;
        return count;
    }
}
