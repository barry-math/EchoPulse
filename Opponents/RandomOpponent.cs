using System;
using System.Threading;
using System.Threading.Tasks;

namespace Seer.Opponents
{
    public sealed class RandomOpponent : IOpponentController, IImmediateOpponentController
    {
        private readonly Random random;
        public RandomOpponent(int seed) { random = new Random(seed); }
        public BattleCommand DecideTurn(BattleCommand[] legalCommands) { return Choose(legalCommands, false); }
        public BattleCommand DecideReplacement(BattleCommand[] legalCommands) { return Choose(legalCommands, true); }
        // Built-in decision only: no state serialization, worker or engine mutation.
        public BattleCommand Choose(BattleCommand[] legal, bool replacement)
        {
            if (legal == null || legal.Length == 0) throw new InvalidOperationException("No legal command");
            int count = 0;
            foreach (var c in legal) {
                if (replacement && c.Kind != BattleCommandKind.Switch) throw new InvalidOperationException("Replacement must be a switch");
                if (c.Kind == BattleCommandKind.UseSkill) count++;
            }
            lock (random) {
                if (replacement || count == 0) return legal[random.Next(legal.Length)];
                int pick = random.Next(count);
                foreach (var c in legal) if (c.Kind == BattleCommandKind.UseSkill && pick-- == 0) return c;
            }
            throw new InvalidOperationException("No legal skill");
        }
        public Task InitializeAsync(BattleObservation state, CancellationToken cancellationToken) { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; }
        public Task<BattleCommand> DecideTurnAsync(BattleObservation state, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Choose(state.LegalCommands, false));
        }
        public Task<BattleCommand> DecideReplacementAsync(BattleObservation state, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Choose(state.LegalCommands, true));
        }
    }
}
