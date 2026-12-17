using System.Collections.Generic;
using Seer.Battle.Next.Domain;

namespace Seer.Battle.Next.Rules
{
    public sealed class IrExpr
    {
        public string Op;

        public object ConstValue;
        public string VarName;
        public string PropName;
        public int IntArg;

        public IrExpr Left;
        public IrExpr Right;
        public IrExpr Source;
        public IrExpr Predicate;
        public IrExpr KeyExpr;
        public string BinOp;
        public string AggKind;
        public int PickCount = 1;
        public string IterVar = "it";
        public List<IrExpr> Items;
    }

    public sealed class IrStmt
    {
        public string Op;

        public IrExpr Cond;
        public List<IrStmt> ThenBlock;
        public List<IrStmt> ElseBlock;
        public string VarName;
        public IrExpr ValueExpr;
        public IrExpr CollectionExpr;
        public string IterVar = "it";
        public List<IrStmt> Body;

        public ActionKind ActionKind;
        public PriorityLayer ActionLayer = PriorityLayer.L1_Normal;
        public SwitchReason SwitchReason;
        public string SaveAs;
        public IrExpr ChanceExpr;
        public IrExpr TargetExpr;
        public IrExpr AmountExpr;
        public IrExpr ElementExpr;
        public IrExpr SkillExpr;
        public IrExpr SubKindExpr;
        public IrExpr StatExpr;
        public IrExpr TurnsExpr;
        public string Tag;
        public int IntParam;
        public int IntParam2;

        public IrOverlaySpec OverlaySpec;
    }

    public sealed class IrOverlaySpec
    {
        public OverlayScope Scope;
        public int? Turns;
        public IrExpr TurnsExpr;
        public int? Charges;
        public IrExpr ChargesExpr;
        public string SourceKey;
        public OverlayMergePolicy MergePolicy = OverlayMergePolicy.Refresh;
        public bool RemoveOnLeave = true;
        public bool RemoveOnActionEnd;
        public bool PendingNextTurn;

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
        public List<string> SnapshotVarNames;

        public List<IrStmt> OnSuccess;
        public List<IrStmt> OnFail;
        public List<IrStmt> OnExpired;
        public List<IrStmt> OnTurnEnd;

        public List<string> Tags;
        public List<string> IgnoreTags;
        public int IconId;
        public List<IrExpr> IconParamExprs;
    }

    public sealed class IrRule
    {
        public string RuleId;
        public RuleSource Source;
        public RuleTiming Timing;
        public int Order;
        public bool AllowReentry;
        public IrExpr Condition;
        public List<IrStmt> Body;
    }

    /// <summary>
    /// 第三张规则表：专属印记静态定义（默认作用域、上下限、离场/阵亡策略及自带独立规则体）。
    /// </summary>
    public sealed class MarkDef
    {
        public string Key;
        public OverlayScope Scope = OverlayScope.Unit;
        public List<int> RequiredClothes;
        public int MaxStacks;
        public int MaxTurns;
        public int MaxCharges;
        public bool RemoveOnLeave = true;
        public bool ClearOnDeath;
        public List<IrRule> Rules = new List<IrRule>();
    }
}
