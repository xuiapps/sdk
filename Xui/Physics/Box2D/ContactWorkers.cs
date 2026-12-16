// Color barriers and independent solver blocks follow Box2D v3.2.0 src/solver.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;
using System.Runtime.ExceptionServices;

namespace Xui.Physics.Box2D;

/// <summary>A reusable contact worker pool. The calling thread participates as worker zero.
/// Dispose after the last world using the pool has finished stepping.</summary>
public sealed class ContactWorkers : IDisposable
{
    private readonly object dispatch = new(), gate = new();
    private readonly Thread[] threads;
    private Action<int, int>? job;
    private Exception? error;
    private bool disposed;
    private int generation, remaining;
    public int Count => threads.Length + 1;

    public ContactWorkers(int count)
    {
        if (count is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(count));
        threads = new Thread[count - 1];
        for (int i = 0; i < threads.Length; i++)
        {
            int lane = i + 1;
            threads[i] = new Thread(() => Work(lane)) { IsBackground = true, Name = $"Box2D contacts {lane}" };
            threads[i].Start();
        }
    }

    private void Work(int lane)
    {
        int seen = 0;
        while (true)
        {
            Action<int, int> run;
            lock (gate)
            {
                while (!disposed && generation == seen) Monitor.Wait(gate);
                if (disposed) return;
                seen = generation;
                run = job!;
            }
            try { run(lane, Count); }
            catch (Exception ex) { Interlocked.CompareExchange(ref error, ex, null); }
            finally
            {
                lock (gate) if (--remaining == 0) Monitor.PulseAll(gate);
            }
        }
    }

    internal void Run(Action<int, int> run)
    {
        lock (dispatch)
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                remaining = threads.Length;
                error = null;
                job = run;
                generation++;
                Monitor.PulseAll(gate);
            }
            try { run(0, Count); }
            finally
            {
                lock (gate)
                {
                    while (remaining > 0) Monitor.Wait(gate);
                    job = null;
                }
            }
            if (error is { } failure) ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    public void Dispose()
    {
        lock (dispatch)
        {
            lock (gate) { disposed = true; Monitor.PulseAll(gate); }
            foreach (var t in threads) t.Join();
        }
    }
}

public sealed partial class World
{
    /// <summary>Optional shared workers for large independent contact colors.</summary>
    public ContactWorkers? Workers { get; set; }
    public int LastParallelStageCount { get; private set; }
    private Action<int, int>? workerCallback;
    private int stageStart, stageCount, workerBatches;
    private bool stageRelax;

    private void SolveContactStage(Span<Contact> active, bool relax, int offset = 0)
    {
        var pool = Workers;
        if (pool == null || pool.Count == 1 || active.Length < 128 * pool.Count)
        {
            LastWideBatchCount += SolveContactRange(active, relax);
            return;
        }
        for (int i = 0; i < active.Length;)
        {
            int end = i + 1;
            while (end < active.Length && active[end].Color == active[i].Color) end++;
            if (active[i].Color == Overflow || end - i < 128 * pool.Count)
                LastWideBatchCount += SolveContactRange(active[i..end], relax);
            else
            {
                stageStart = offset + i; stageCount = end - i; stageRelax = relax;
                workerBatches = 0;
                pool.Run(workerCallback ??= SolveBlock);
                LastWideBatchCount += workerBatches;
                LastParallelStageCount++;
            }
            i = end;
        }
    }

    private void SolveBlock(int worker, int count)
    {
        var stage = CollectionsMarshal.AsSpan(contacts).Slice(stageStart, stageCount);
        int start = Boundary(stage, worker, count);
        int end = Boundary(stage, worker + 1, count);
        int batches = SolveContactRange(stage[start..end], stageRelax);
        Interlocked.Add(ref workerBatches, batches);
    }

    private static int Boundary(ReadOnlySpan<Contact> stage, int worker, int count)
    {
        int cut = (int)((long)stage.Length * worker / count);
        if (cut > 0 && cut < stage.Length && stage[cut - 1].ShapeA == stage[cut].ShapeA && stage[cut - 1].ShapeB == stage[cut].ShapeB) cut++;
        return cut;
    }
}
