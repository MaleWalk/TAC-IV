using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Jobs;

// Runs long work in small steps, so the loading screen keeps moving.
public sealed class WorldLoader : IDisposable
{
    public static string Text { get; private set; } = "";
    public static float Progress { get; private set; }

    static JobHandle job;
    static Task task;
    readonly Stack<IEnumerator> steps = new Stack<IEnumerator>();

    public WorldLoader(IEnumerator work) { steps.Push(work); }

    public static void Say(float progress, string text) { Progress = progress; if (text != null) Text = text; }

    // False when everything is done.
    public bool Step()
    {
        while (steps.Count > 0)
        {
            var top = steps.Peek();
            if (!top.MoveNext()) { (top as IDisposable)?.Dispose(); steps.Pop(); continue; }
            if (top.Current is IEnumerator inner) { steps.Push(inner); continue; }
            return true;
        }
        return false;
    }

    // All at once, freezing the game. For scenes without a loading screen.
    public static void RunNow(IEnumerator work)
    {
        using var l = new WorldLoader(work);
        while (l.Step()) { job.Complete(); task?.Wait(); }
    }

    public static IEnumerator Wait(JobHandle h)
    {
        job = h;
        JobHandle.ScheduleBatchedJobs();
        while (!h.IsCompleted) yield return null;
        h.Complete();
        job = default;
    }

    public static IEnumerator Thread(Action work)
    {
        var t = task = Task.Run(work);
        while (!t.IsCompleted) yield return null;
        task = null;
        if (t.IsFaulted) throw t.Exception.InnerException;
    }

    // Safe to call half way, e.g. when the game is stopped while loading.
    public void Dispose()
    {
        job.Complete();
        job = default;
        try { task?.Wait(); } catch (AggregateException) { }
        task = null;
        while (steps.Count > 0) (steps.Pop() as IDisposable)?.Dispose();
    }
}
