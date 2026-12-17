using System;
using System.Threading;
using System.Threading.Tasks;

namespace Seer.Opponents
{
    // Owned/polled on the Unity main thread. Controller work always starts on a worker.
    // Cancellation is cooperative; an uncooperative provider is quarantined, never reused.
    public sealed class DecisionWorker : IDisposable
    {
        private readonly IOpponentController controller;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private CancellationTokenSource request;
        private Task<BattleCommand> pending;
        private Task initialization;
        private BattleObservation observation;
        private DateTime deadline;
        private bool initialized, closed;
        public bool Busy { get { return pending != null || initialization != null; } }
        public DecisionWorker(IOpponentController controller) { this.controller = controller ?? throw new ArgumentNullException("controller"); }
        public void Initialize(BattleObservation state, TimeSpan timeout)
        {
            if (closed || initialized || Busy) throw new InvalidOperationException("Decision worker unavailable");
            if (state == null || timeout <= TimeSpan.Zero) throw new ArgumentException("Invalid initialization");
            observation = state; deadline = DateTime.UtcNow + timeout;
            var token = lifetime.Token;
            initialization = Task.Run(async () => { await controller.InitializeAsync(state, token).ConfigureAwait(false); token.ThrowIfCancellationRequested(); }, token);
            initialization.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }
        public bool PollInitialization(long sessionId, out string error)
        {
            error = null; if (closed || initialization == null) return false;
            if (sessionId != observation.SessionId) error = "Discarded stale initialization";
            else if (DateTime.UtcNow >= deadline) error = "Opponent initialization timed out";
            else if (!initialization.IsCompleted) return false;
            else try { initialization.GetAwaiter().GetResult(); initialized = true; } catch (Exception e) { error = e.Message; }
            if (error != null) Dispose();
            initialization = null; return true;
        }
        public void Begin(BattleObservation state, DecisionPoint point, TimeSpan timeout)
        {
            if (closed || Busy || !initialized) throw new InvalidOperationException("Decision worker unavailable or uninitialized");
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            if (point != DecisionPoint.Turn && point != DecisionPoint.Replacement) throw new ArgumentOutOfRangeException("point");
            observation = state ?? throw new ArgumentNullException("state");
            request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var token = request.Token; deadline = DateTime.UtcNow + timeout;
            pending = Task.Run(async () => {
                token.ThrowIfCancellationRequested();
                var command = await (point == DecisionPoint.Turn ? controller.DecideTurnAsync(state, token) : controller.DecideReplacementAsync(state, token)).ConfigureAwait(false);
                token.ThrowIfCancellationRequested(); return command;
            }, token);
            pending.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }
        public bool Poll(long sessionId, long requestId, int turn, out BattleCommand command, out string error)
        {
            command = null; error = null; if (closed || pending == null) return false;
            if (sessionId != observation.SessionId || requestId != observation.RequestId || turn != observation.Turn) { error = "Discarded stale decision"; Dispose(); return true; }
            if (DateTime.UtcNow >= deadline) { error = "Opponent decision timed out"; Dispose(); return true; }
            if (!pending.IsCompleted) return false;
            try { var result = pending.GetAwaiter().GetResult(); if (!observation.Allows(result)) throw new InvalidOperationException("Opponent returned a command outside the legal set"); command = result; }
            catch (Exception e) { error = e.GetType().Name + ": " + e.Message; }
            pending = null; request.Dispose(); request = null;
            if (error != null) Dispose();
            return true;
        }
        public void Dispose()
        {
            if (closed) return; closed = true; lifetime.Cancel();
            var source = request; Task task = pending ?? initialization;
            if (task != null && !task.IsCompleted) task.ContinueWith(t => { if (source != null) source.Dispose(); lifetime.Dispose(); });
            else { if (source != null) source.Dispose(); lifetime.Dispose(); }
            pending = null; initialization = null; request = null;
        }
    }
}
