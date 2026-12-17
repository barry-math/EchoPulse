using System;
using System.Threading;
using System.Threading.Tasks;

namespace Seer.Opponents
{
    public enum DecisionPoint { Turn, Replacement }
    public enum BattleCommandKind { UseSkill, Switch, Wait, UseItem }
    public enum ObservationVisibility { FullInfo = 0, RevealedOnly = 1 }

    public sealed class BattleCommand
    {
        public BattleCommandKind Kind { get; private set; }
        public int Value { get; private set; }
        public int SecondaryValue { get; private set; }
        public BattleCommand(BattleCommandKind kind, int value)
            : this(kind, value, 0)
        {
        }
        public BattleCommand(BattleCommandKind kind, int value, int secondaryValue)
        {
            if (!Enum.IsDefined(typeof(BattleCommandKind), kind) || (kind == BattleCommandKind.Wait ? value != 0 : value <= 0) || secondaryValue < 0)
                throw new ArgumentException("Invalid command");
            if (kind != BattleCommandKind.UseItem && secondaryValue != 0)
                throw new ArgumentException("SecondaryValue is only valid for UseItem");
            Kind = kind; Value = value; SecondaryValue = secondaryValue;
        }
        public bool SameAs(BattleCommand other) { return other != null && Kind == other.Kind && Value == other.Value && SecondaryValue == other.SecondaryValue; }
    }

    // StateJson is an immutable, versioned whitelist summary for LLMs, logs, and out-of-process AI.
    // SimulationState is an optional, main-thread-cloned detached engine state for local search AI
    // (typed as object so Seer.Opponents keeps zero dependency on Seer.Battle.Next or Unity).
    // Legal commands originate at the host/engine boundary, not inside the controller.
    public sealed class BattleObservation
    {
        private readonly BattleCommand[] legal;
        public const int SchemaVersion = 2;
        public long SessionId { get; private set; }
        public long RequestId { get; private set; }
        public int Turn { get; private set; }
        public int Side { get; private set; }
        public bool IsReplacement { get; private set; }
        public ObservationVisibility Visibility { get; private set; }
        public string StateJson { get; private set; }
        public object SimulationState { get; private set; }
        public BattleCommand[] LegalCommands { get { return (BattleCommand[])legal.Clone(); } }

        public BattleObservation(long sessionId, long requestId, int turn, int side, string stateJson, BattleCommand[] legalCommands)
            : this(sessionId, requestId, turn, side, stateJson, legalCommands, false, ObservationVisibility.FullInfo, null)
        {
        }

        public BattleObservation(
            long sessionId,
            long requestId,
            int turn,
            int side,
            string stateJson,
            BattleCommand[] legalCommands,
            bool isReplacement,
            ObservationVisibility visibility,
            object simulationState)
        {
            if (sessionId <= 0 || requestId < 0 || turn < 0 || side < 0 || side > 1 || stateJson == null || legalCommands == null)
                throw new ArgumentException("Invalid observation");
            if (!Enum.IsDefined(typeof(ObservationVisibility), visibility))
                throw new ArgumentException("Invalid observation visibility");
            foreach (var command in legalCommands) if (command == null) throw new ArgumentException("Null legal command");
            SessionId = sessionId;
            RequestId = requestId;
            Turn = turn;
            Side = side;
            IsReplacement = isReplacement;
            Visibility = visibility;
            StateJson = stateJson;
            SimulationState = simulationState;
            legal = (BattleCommand[])legalCommands.Clone();
        }

        public bool Allows(BattleCommand command) { foreach (var legalCommand in legal) if (legalCommand.SameAs(command)) return true; return false; }
    }

    public interface IOpponentController
    {
        Task InitializeAsync(BattleObservation initialState, CancellationToken cancellationToken);
        Task<BattleCommand> DecideTurnAsync(BattleObservation state, CancellationToken cancellationToken);
        Task<BattleCommand> DecideReplacementAsync(BattleObservation state, CancellationToken cancellationToken);
    }

    // Optional in-process path for built-in controllers. It receives only the
    // engine-validated legal set, so it needs neither a copied state nor a worker.
    public interface IImmediateOpponentController
    {
        BattleCommand DecideTurn(BattleCommand[] legalCommands);
        BattleCommand DecideReplacement(BattleCommand[] legalCommands);
    }
}
