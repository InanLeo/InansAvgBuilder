// Offline P5c stress cases. Keep outside Assets. See Tests/CommandRetirement.ps1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using COMMANDS;
using UnityEngine.Events;

// Register through the same Awake discovery as production extensions.
public sealed class RetirementCommands : CMD_DatabaseExtension
{
    public static int Runs;

    public new static void Extend(CommandDatabase database) =>
        database.AddCommand("probe", new Action(() => Runs++));
}

public static class CommandRetirement
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static CommandManager Manager => CommandManager.instance;
    private static List<CommandProcess> Active =>
        (List<CommandProcess>)typeof(CommandManager).GetField("activeProcess", Private).GetValue(Manager);

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static bool owned;

    private static void Open()
    {
        Require(Manager == null, "Unexpected live manager");
        var manager = new CommandManager();
        typeof(CommandManager).GetMethod("Awake", Private).Invoke(manager, null);
        if (owned) manager.EnableOperationOwnership();
        Require(Manager == manager && Active.Count == 0, "Expected a new empty manager");
    }

    private static void Close()
    {
        typeof(CommandManager).GetMethod("OnDestroy", Private).Invoke(Manager, null);
        Require(Manager == null, "Manager survived teardown");
    }

    private static CommandProcess Start(UnityAction effect)
    {
        var handle = Manager.Execute("probe");
        var process = Active.Single(p => p.runningProcess == handle);
        Require(!handle.isDone && process.ID != Guid.Empty && Active.Count(p => p.ID == process.ID) == 1,
            "Expected one distinct pending operation");
        Manager.AddTerminationActionToCurrentProcess(effect);
        return process;
    }

    private static bool Pending(CommandProcess process) =>
        Active.Contains(process) && !process.runningProcess.isDone;

    private static string Natural()
    {
        int effects = 0;
        var a = Start(() => effects++);
        // Drive RunningProcess and its yielded WaitingProcessToCompelete through the real Action.
        var body = Manager.LastStarted.Body;
        Require(body.MoveNext() && body.Current is IEnumerator, "Expected a command iterator");
        Require(!((IEnumerator)body.Current).MoveNext(), "Action unexpectedly yielded");
        Require(!body.MoveNext() && a.runningProcess.isDone && Active.Count == 0, "Natural completion");
        Require(RetirementCommands.Runs == 1 && effects == 1, "Action and termination must run once");
        var b = Start(() => effects++);
        Manager.KillProcess(a);
        return $"effects={effects} pendingB={Pending(b)} active={Active.Count}";
    }

    private static string Interrupt()
    {
        string effects = "";
        var a = Start(() => effects += "A");
        var first = Manager.LastStarted;
        var b = Start(() => effects += "B");
        var second = Manager.LastStarted;
        Manager.KillProcess(a);
        Require(first.Stopped && !second.Stopped && a.runningProcess.isDone && Pending(b) && effects == "A", "Targeted stop crossed owners");
        Manager.KillProcess(a);
        Manager.StopCurrentProcess();
        Require(second.Stopped && b.runningProcess.isDone && Active.Count == 0, "Expected both handles retired");
        return "effects=" + effects;
    }

    private static string Replace()
    {
        string pose = "initial";
        var a = Start(() => pose = "A");
        Manager.StopAllprocess();
        Require(a.runningProcess.isDone && Active.Count == 0 && pose == "A", "First batch did not settle");
        pose = "B";
        var b = Start(() => pose = "B-finished");
        Manager.KillProcess(a);
        return $"pose={pose} pendingB={Pending(b)} active={Active.Count}";
    }

    private static string Unload()
    {
        int effects = 0;
        var a = Start(() => effects++);
        Close();
        Require(a.runningProcess.isDone && effects == 0, "Unload applied a retiring effect");
        Open();
        var b = Start(() => effects++);
        Manager.KillProcess(a);
        return $"effects={effects} pendingB={Pending(b)} active={Active.Count}";
    }

    private static string Reenter()
    {
        int effects = 0;
        CommandProcess a = null;
        a = Start(() =>
        {
            if (++effects == 1) Manager.KillProcess(a); // One bounded, synchronous retry.
        });
        Manager.KillProcess(a);
        Require(a.runningProcess.isDone && Active.Count == 0, "Retry left an active handle");
        return "effects=" + effects;
    }

    private static string SpawnDuringStop()
    {
        string effects = "";
        CommandProcess c = null;
        var a = Start(() =>
        {
            effects += "A";
            c = Start(() => effects += "C");
        });
        var b = Start(() => effects += "B");
        string error = "none";
        try { Manager.StopAllprocess(); }
        catch (InvalidOperationException ex) when (c != null && Pending(c) && !b.runningProcess.isDone)
        {
            error = ex.GetType().Name;
        }
        Require(a.runningProcess.isDone && c != null, "Missing callback-created operation");
        return $"error={error} effects={effects} doneB={b.runningProcess.isDone} pendingC={Pending(c)} active={Active.Count}";
    }

    public static void Run(bool expectLegacy)
    {
        owned = !expectLegacy;
        RetirementCommands.Runs = 0;
        int cases = 0, failures = 0;
        void Case(Func<string> probe, string target, string legacy)
        {
            Open();
            string actual;
            try { actual = probe(); }
            finally { Close(); }
            cases++;
            bool matched = actual == (expectLegacy ? legacy : target);
            if (!matched) failures++;
            string status = !matched ? "FAIL" : expectLegacy ? "KNOWN" : "PASS";
            Console.WriteLine($"P5c {status} {probe.Method.Name} [{actual}] target=[{target}]");
        }

        Case(Natural, "effects=1 pendingB=True active=1", "effects=2 pendingB=True active=1");
        Case(Interrupt, "effects=AB", "effects=AAB");
        Case(Replace, "pose=B pendingB=True active=1", "pose=A pendingB=True active=1");
        Case(Unload, "effects=0 pendingB=True active=1", "effects=1 pendingB=True active=1");
        Case(Reenter, "effects=1", "effects=2");
        Case(SpawnDuringStop,
            "error=none effects=AB doneB=True pendingC=True active=1",
            "error=InvalidOperationException effects=A doneB=False pendingC=True active=3");

        Console.WriteLine($"P5c cases={cases} expectLegacy={expectLegacy} mismatches={failures}");
        Require(cases == 6 && failures == 0, "Command retirement contract mismatch");
    }
}
