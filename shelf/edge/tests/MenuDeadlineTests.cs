using System;
using System.Threading;
using Shelf.Edge;

// Compile with ShellMenu.cs. No desktop access, real menu, or command required.
internal static class MenuDeadlineTests
{
    static void Require(bool result,string message)
    {
        if(!result)throw new InvalidOperationException(message);
    }

    [STAThread] public static int Main()
    {
        int expired=0;
        using(var signal=new ManualResetEvent(false)){
            Action timeout=delegate{Interlocked.Increment(ref expired);signal.Set();};
            using(var late=new ShellMenu.LoadDeadline(40,timeout)){
                Require(signal.WaitOne(3000),"stalled loading did not time out");
                Require(!late.Ready(),"a stale menu was allowed to show after timeout");
                Thread.Sleep(160);
                Require(expired==1,"expiry repeated");
            }
            signal.Reset();
            using(var tracking=new ShellMenu.LoadDeadline(120,timeout)){
                Require(tracking.Ready()&&tracking.Ready(),"ready was not idempotent");
                Require(!signal.WaitOne(300),"active menu or command was interrupted");
            }
            using(var cancelled=new ShellMenu.LoadDeadline(120,timeout)){}
            Require(!signal.WaitOne(300),"cancelled load expired");
            Require(expired==1,"unexpected timeout");
        }
        Console.WriteLine("Menu deadline: expiration, late show, active menu and cancellation passed.");
        return 0;
    }
}
