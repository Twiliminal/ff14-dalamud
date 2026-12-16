using KeyboundAuto.Input;

var tests = new (string Name, Action Test)[]
{
    ("Down and up occur on different update frames", () =>
    { var(c,n)=Setup();Assert(c.TryPress(KeyboundGameKey.Return,out _));Assert(n.Events.Count==1&&!n.Events[0].Up&&c.IsBusy);c.Update();Assert(n.Events.Count==2&&n.Events[1].Up&&!c.IsBusy); }),
    ("A pending release prevents a second down", () =>
    { var(c,n)=Setup();Assert(c.TryPress(KeyboundGameKey.Return,out _));Assert(!c.TryPress(KeyboundGameKey.Control,out _));Assert(n.Events.Count==1);c.Cancel(); }),
    ("Only Return Control and Numpad0 are accepted", () =>
    { var(c,n)=Setup();foreach(var key in new[]{KeyboundGameKey.Return,KeyboundGameKey.Control,KeyboundGameKey.Numpad0}){Assert(c.TryPress(key,out _));c.Update();}Assert(n.Events.Count==6);Assert(!c.TryPress((KeyboundGameKey)27,out _));Assert(n.Events.Count==6); }),
    ("Foreground loss prevents any down", () =>
    { var(c,n)=Setup();n.Foreground=false;Assert(!c.TryPress(KeyboundGameKey.Return,out _));Assert(n.Events.Count==0&&!c.IsBusy); }),
    ("An absent window prevents any down", () =>
    { var n=new FakeMessages();var c=new KeyboundKeyChannel(()=>0,n);Assert(!c.TryPress(KeyboundGameKey.Return,out _));Assert(n.Events.Count==0); }),
    ("Cancel releases only the owned key and is idempotent", () =>
    { var(c,n)=Setup();Assert(c.TryPress(KeyboundGameKey.Control,out _));c.Cancel();c.Cancel();Assert(n.Events.Count==2&&n.Events[1].Key==KeyboundGameKey.Control&&n.Events[1].Up); }),
    ("Update releases after focus loss without another down", () =>
    { var(c,n)=Setup();Assert(c.TryPress(KeyboundGameKey.Return,out _));n.Foreground=false;c.Update();Assert(n.Events.Count==2&&n.Events[1].Up&&!c.IsBusy); }),
    ("A changed window cannot receive the old owned release", () =>
    { var n=new FakeMessages();nint hwnd=1;var c=new KeyboundKeyChannel(()=>hwnd,n);Assert(c.TryPress(KeyboundGameKey.Return,out _));hwnd=2;c.Update();Assert(n.Events[1].Window==1&&n.Events[1].Up); }),
    ("No pending input means cancellation sends nothing", () =>
    { var(c,n)=Setup();c.Cancel();c.Update();Assert(n.Events.Count==0); }),
    ("A rejected down does not manufacture a release", () =>
    { var(c,n)=Setup();n.RejectDown=true;Assert(!c.TryPress(KeyboundGameKey.Return,out _));c.Cancel();Assert(n.Events.Count==1&&!c.IsBusy); }),
    ("An uncertain native down exception retains cleanup ownership", () =>
    { var(c,n)=Setup();n.ThrowDown=true;var threw=false;try{c.TryPress(KeyboundGameKey.Return,out _);}catch(InvalidOperationException){threw=true;}Assert(threw&&c.IsBusy);c.Cancel();Assert(n.Events.Count==2&&n.Events[1].Up); }),
    ("A failed release is visible and ownership is retained", () =>
    { var(c,n)=Setup();Assert(c.TryPress(KeyboundGameKey.Numpad0,out _));n.RejectUp=true;var threw=false;try{c.Update();}catch(InvalidOperationException){threw=true;}Assert(threw&&c.IsBusy);Assert(!c.TryPress(KeyboundGameKey.Return,out _));n.RejectUp=false;c.Cancel();Assert(!c.IsBusy&&n.Events.Count==3&&n.Events[2].Up); }),
    ("The next down is allowed only after the previous release", () =>
    { var(c,n)=Setup();Assert(c.TryPress(KeyboundGameKey.Return,out _));c.Update();Assert(c.TryPress(KeyboundGameKey.Return,out _));Assert(n.Events.Select(e=>e.Up).SequenceEqual(new[]{false,true,false}));c.Cancel(); }),
};
var failed=0;foreach(var(name,test)in tests){try{test();Console.WriteLine($"PASS {name}");}catch(Exception e){failed++;Console.Error.WriteLine($"FAIL {name}: {e.Message}");}}
Console.WriteLine($"Key channel tests: {tests.Length-failed}/{tests.Length} passed. Fake window messages only; zero real input.");return failed==0?0:1;
static void Assert(bool condition){if(!condition)throw new InvalidOperationException("Assertion failed.");}
static(KeyboundKeyChannel,FakeMessages)Setup(){var n=new FakeMessages();return(new(()=>1,n),n);}
sealed class FakeMessages:IKeyboundWindowMessages
{
    public bool Foreground=true;public bool RejectDown;public bool RejectUp;public bool ThrowDown;
    public List<(nint Window,KeyboundGameKey Key,bool Up)>Events{get;}=[];
    public bool IsForeground(nint window,out string error){error=Foreground?"":"Offline focus loss";return Foreground;}
    public bool Send(nint window,KeyboundGameKey key,bool release,out string error)
    {Events.Add((window,key,release));error="";if(!release&&ThrowDown)throw new InvalidOperationException("Offline uncertain down");return release?!RejectUp:!RejectDown;}
}
