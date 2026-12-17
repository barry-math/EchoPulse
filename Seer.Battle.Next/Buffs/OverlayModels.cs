using System.Collections.Generic;
using Seer.Battle.Next.Domain;
using Seer.Battle.Next.Rules;

namespace Seer.Battle.Next.Buffs
{
    public sealed class Overlay
    {
        public int MountSeq;
        public string SourceRuleId;
        public string SourceKey;
        public OverlayMergePolicy MergePolicy = OverlayMergePolicy.Refresh;

        public OverlayScope Scope;
        public int OwnerSide;
        public int OwnerUnitInstanceId;
        public int CasterSide = -1;
        public int CasterUnitInstanceId;

        public int? RemainingTurns;
        public int? RemainingCharges;
        public bool RemoveOnLeave = true;
        public bool RemoveOnActionEnd;
        public bool PendingNextTurn;
        public bool EverTriggered;
        public int BoundStatusId = -1;

        public OverlayKind Kind;
        public SuppressFlags SuppressMask;
        public HookPhase HookPhase;
        public HookSlot HookSlot;
        public HookMatchRole HookRole = HookMatchRole.AsTarget;
        public ActionKind HookAction;
        public bool CancelAction;
        public IrExpr RewriteAmountExpr;

        public ProjField ProjField;
        public StatKind ProjStat;
        public ProjectionOp ProjOp;
        public IrExpr ProjValueExpr;

        public PriorityLayer Layer = PriorityLayer.L1_Normal;

        public IrExpr ChanceExpr;
        public IrExpr ActiveCond;
        public Dictionary<string, object> SnapshotVars;
        public int[] SnapshotArgs;

        public List<IrStmt> OnSuccess;
        public List<IrStmt> OnFail;
        public List<IrStmt> OnExpired;
        public List<IrStmt> OnTurnEnd;

        public List<string> Tags;
        public List<string> IgnoreTags;
        public int IconId;
        public int[] IconParams;
        internal bool IsEvaluating;

        public bool HasTag(string tag)
        {
            if (Tags == null || string.IsNullOrEmpty(tag)) return false;
            for (int i = 0; i < Tags.Count; i++)
            {
                if (Tags[i] == tag) return true;
            }
            return false;
        }

        public bool AppliesToUnit(UnitState unit)
        {
            if (Scope == OverlayScope.Field) return true;
            if (unit == null) return false;
            if (Scope == OverlayScope.Side) return unit.Side == OwnerSide;
            return unit.InstanceId == OwnerUnitInstanceId;
        }

        public bool AppliesToSide(int side)
        {
            if (Scope == OverlayScope.Field) return true;
            return OwnerSide == side;
        }
    }
}
