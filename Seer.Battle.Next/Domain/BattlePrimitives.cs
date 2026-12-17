namespace Seer.Battle.Next.Domain
{
    public static class Side
    {
        public const int Self = 0;
        public const int Opp = 1;
        public const int Count = 2;

        public static int Other(int side)
        {
            return side == Self ? Opp : Self;
        }
    }

    public static class StatusSlot
    {
        public const int CureAllSentinel = -1;

        public const int Paralysis = 0;       // 麻痹
        public const int Poison = 1;          // 中毒
        public const int Burn = 2;            // 烧伤
        public const int Drain = 3;           // 吸取
        public const int Drained = 4;         // 寄生
        public const int Frostbite = 5;       // 冻伤
        public const int Fear = 6;            // 害怕
        public const int Fatigue = 7;         // 疲惫
        public const int Sleep = 8;           // 睡眠
        public const int Petrify = 9;         // 石化
        public const int Confusion = 10;      // 混乱
        public const int Weaken = 11;         // 衰弱
        public const int MountainGuard = 12;  // 山神守护
        public const int Flammable = 13;      // 易燃
        public const int Rampage = 14;        // 暴走
        public const int Ice = 15;            // 冰封
        public const int Bleed = 16;          // 流血
        public const int Paralyzed = 19;      // 瘫痪
        public const int Blind = 20;          // 失明
        public const int AbnormalImmune = 21; // 异常免疫（抗性触发后获得2回合，计入异常状态但无负面效果）
        public const int Ember = 22;          // 焚烬
        public const int Curse = 23;          // 诅咒
        public const int FlameCurse = 24;     // 烈焰诅咒
        public const int FatalCurse = 25;     // 致命诅咒
        public const int WeakCurse = 26;      // 虚弱诅咒
        public const int Infection = 27;      // 感染
        public const int Bind = 28;           // 束缚
        public const int Trance = 29;         // 失神
        public const int Silence = 30;        // 沉默
        public const int Submission = 31;     // 臣服
        public const int Stagnation = 32;     // 凝滞
    }

    public enum StatKind
    {
        Atk = 0,
        Def = 1,
        SpAtk = 2,
        SpDef = 3,
        Speed = 4,
        MaxHp = 5,
        Hit = 6
    }

    public enum SkillCategory
    {
        Physical = 0,
        Special = 1,
        Status = 2
    }

    public enum HpChangeKind
    {
        RedDamage = 0,
        ElementDamage = 1,
        FixedDamage = 2,
        PercentDamage = 3,
        WhiteTrueDamage = 4,
        Heal = 5,
        ItemHeal = 6
    }

    public enum HealSource
    {
        None = 0,
        Skill = 1,
        Soul = 2,
        Item = 3
    }

    public enum BattleItemKind
    {
        None = 0,
        RestorePpSingle = 1,
        RestorePpAll = 2,
        HealFixed = 3,
        HealPercent = 4
    }

    public enum ShieldSlot
    {
        Shield = 0,
        Barrier = 1
    }

    public enum ShieldOp
    {
        Delta = 0,
        Set = 1,
        TakeMax = 2,
        Clear = 3
    }

    public enum StageOp
    {
        Delta = 0,
        Clear = 1,
        Invert = 2,
        Set = 3
    }

    public enum StatusOp
    {
        Inflict = 0,
        Cure = 1,
        SetTurns = 2
    }

    public enum PpOp
    {
        Delta = 0,
        Set = 1
    }

    public enum SwitchReason
    {
        BattleStart = 0,
        Manual = 1,
        ForcedMidTurn = 2,
        OnDeath = 3
    }

    public enum OverlayOp
    {
        Mount = 0,
        Strip = 1,
        ModifyLifetime = 2
    }

    public enum OverlayLifetimeMode
    {
        SetTurns = 0,
        DeltaTurns = 1,
        SetCharges = 2,
        DeltaCharges = 3
    }

    public enum OverlayMergePolicy
    {
        Refresh = 0,
        Stack = 1
    }

    public enum MarkOp
    {
        AddStacks = 0,
        SetStacks = 1,
        Clear = 2,
        AddTurns = 3,
        RefreshTurns = 4,
        AddCharges = 5,
        SetCharges = 6,
        RefreshCharges = 7
    }

    public enum ActionKind
    {
        ChangeHp = 0,
        ChangeShield = 1,
        ChangeStage = 2,
        ChangeStatus = 3,
        ChangePp = 4,
        UseSkill = 5,
        SwitchUnit = 6,
        ChangeOverlay = 7,
        TriggerRule = 8,
        ReviveUnit = 9,
        ChangeMark = 10,
        SpawnCompanion = 11,
        SwapWithCompanion = 12,
        QueueExtraAction = 13
    }

    public enum ActionOutcome
    {
        Succeeded = 0,
        RollFailed = 1,
        Pierced = 2,
        InvalidTarget = 3,
        Expired = 4
    }

    public enum RuleSource
    {
        Skill = 0,
        Soul = 1,
        System = 2,
        Mark = 3
    }

    public enum RuleTiming
    {
        OnBattleStart = 0,
        OnSwitchIn = 1,
        OnDetermineOrder = 2,
        OnTurnStart = 3,
        BeforeAttack = 4,
        OnActionHit = 5,
        OnActionAlways = 6,
        AfterHit = 7,         // Step 8 攻方造成伤害后
        AfterBeingHit = 8,    // Step 8 受击方被命中后（默认不论生死）
        OnActionEnd = 9,
        OnTurnEnd = 10,
        OnDeath = 11,
        OnKill = 12,
        OnCompanionDeath = 13,
        OnOrderResolved = 14,
        OnTurnSwitch = 15
    }

    public enum OverlayScope
    {
        Unit = 0,
        Side = 1,
        Field = 2
    }

    public enum OverlayKind
    {
        Projection = 0,
        ActionHook = 1,
        Suppress = 2
    }

    [System.Flags]
    public enum SuppressFlags
    {
        None = 0,
        Hooks = 1 << 0,
        Projections = 1 << 1,
        TimingRules = 1 << 2,
        Shields = 1 << 3
    }

    public enum HookPhase
    {
        Before = 0,
        After = 1
    }

    /// <summary>
    /// ActionHook 显式阶段槽位（消灭 ActionPipeline 中的字符串 Tag 黑名单）。
    /// Auto(0) 表示未显式指定，由 OverlayEngine.Mount 统一按 HookPhase/HookAction/Tags 兼容解析。
    /// </summary>
    public enum HookSlot
    {
        Auto = 0,
        General = 1,              // 通用 Before / After 槽位（含 UseSkill Step 1 行动权、ChangeHp 常规减伤/转血）
        SkillInvalidation = 2,    // UseSkill Step 2a：发射端技能无效（哑弹）
        HitEffectSuppression = 3, // UseSkill Step 2b：发射端命中效果失效（去毒）
        Dodge = 4,                // UseSkill Step 4：弹道闪避
        AttackImmunity = 5,       // UseSkill Step 5a：防御侧狮盔（免疫攻击）
        BeforeBeingHit = 6,       // UseSkill Step 5b-pre：守方受攻命中前响应
        LethalGuard = 7           // ChangeHp 致死闸门（免死/在场涅槃）
    }

    public enum HookMatchRole
    {
        AsTarget = 0,
        AsSource = 1,
        Any = 2
    }

    public enum PriorityLayer
    {
        L0_Base = 0,
        L1_Normal = 1,
        L2_Pierce = 2,
        L3_Absolute = 3
    }

    public enum ProjectionOp
    {
        MulPct = 0,
        Add = 1,
        Override = 2,
        ClampMin = 3,
        ClampMax = 4
    }

    public enum ProjField
    {
        UnitMaxHp = 0,
        UnitStat = 1,
        UnitStage = 2,
        UnitElement = 3,
        SkillPower = 4,
        SkillPriority = 5,
        SkillElement = 6,
        SkillGuaranteedHit = 7,
        SessionTypeMulPct = 8,
        SessionAccuracyPct = 9,
        SessionCritRatePct = 10,
        SessionDamage = 11,
        DamageRedirectPct = 12
    }
}
