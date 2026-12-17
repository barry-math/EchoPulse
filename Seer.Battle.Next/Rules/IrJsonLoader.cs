using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Seer.Battle.Next.Domain;

namespace Seer.Battle.Next.Rules
{
    /// <summary>
    /// 零 NuGet、零反射、零 FieldRVA 的极简 JSON 指令树（IR）加载器。
    /// 只消费离线 DSL 编译器产出的标准 JSON IR 并注册进 RuleBook。
    /// </summary>
    public static class IrJsonLoader
    {
        public static int LoadIntoRuleBook(RuleBook book, string json)
        {
            if (book == null || string.IsNullOrEmpty(json)) return 0;
            object rootObj = MiniJson.Parse(json);
            var root = rootObj as Dictionary<string, object>;
            if (root == null) return 0;

            int loaded = 0;
            object skillMapObj;
            if (root.TryGetValue("skills", out skillMapObj) && skillMapObj is Dictionary<string, object> skillMap)
            {
                foreach (var kv in skillMap)
                {
                    int skillId;
                    if (!int.TryParse(kv.Key, out skillId)) continue;
                    var arr = kv.Value as List<object>;
                    if (arr == null) continue;
                    for (int i = 0; i < arr.Count; i++)
                    {
                        IrRule r = ParseRule(arr[i] as Dictionary<string, object>, RuleSource.Skill);
                        if (r != null) { book.RegisterSkillRule(skillId, r); loaded++; }
                    }
                }
            }

            object effMapObj;
            if (root.TryGetValue("effects", out effMapObj) && effMapObj is Dictionary<string, object> effMap)
            {
                foreach (var kv in effMap)
                {
                    int effId;
                    if (!int.TryParse(kv.Key, out effId)) continue;
                    var arr = kv.Value as List<object>;
                    if (arr == null) continue;
                    for (int i = 0; i < arr.Count; i++)
                    {
                        IrRule r = ParseRule(arr[i] as Dictionary<string, object>, RuleSource.Skill);
                        if (r != null) { book.RegisterEffectRule(effId, r); loaded++; }
                    }
                }
            }

            object argsMapObj;
            if (root.TryGetValue("effectArgsNum", out argsMapObj) && argsMapObj is Dictionary<string, object> argsMap)
            {
                foreach (var kv in argsMap)
                {
                    int eid;
                    if (int.TryParse(kv.Key, out eid))
                        book.EffectArgsNum[eid] = GetInt(argsMap, kv.Key, 0);
                }
            }

            object soulIconMapObj;
            if (root.TryGetValue("soulIcons", out soulIconMapObj) && soulIconMapObj is Dictionary<string, object> soulIconMap)
            {
                foreach (var kv in soulIconMap)
                {
                    int iconId;
                    if (!int.TryParse(kv.Key, out iconId)) continue;
                    var arr = kv.Value as List<object>;
                    if (arr == null) continue;
                    for (int i = 0; i < arr.Count; i++)
                    {
                        IrRule r = ParseRule(arr[i] as Dictionary<string, object>, RuleSource.Soul);
                        if (r != null) { book.RegisterSoulIconRule(iconId, r); loaded++; }
                    }
                }
            }

            object soulMapObj;
            if (root.TryGetValue("souls", out soulMapObj) && soulMapObj is Dictionary<string, object> soulMap)
            {
                foreach (var kv in soulMap)
                {
                    int soulId;
                    if (!int.TryParse(kv.Key, out soulId)) continue;
                    var arr = kv.Value as List<object>;
                    if (arr == null) continue;
                    for (int i = 0; i < arr.Count; i++)
                    {
                        IrRule r = ParseRule(arr[i] as Dictionary<string, object>, RuleSource.Soul);
                        if (r != null) { book.RegisterSoulRule(soulId, r); loaded++; }
                    }
                }
            }

            object markMapObj;
            if (root.TryGetValue("marks", out markMapObj) && markMapObj is Dictionary<string, object> markMap)
            {
                foreach (var kv in markMap)
                {
                    var md = kv.Value as Dictionary<string, object>;
                    if (md == null) continue;
                    var def = new MarkDef
                    {
                        Key = kv.Key,
                        Scope = ParseOverlayScope(GetStr(md, "scope", "Unit")),
                        MaxStacks = GetInt(md, "maxStacks", 0),
                        MaxTurns = GetInt(md, "maxTurns", 0),
                        MaxCharges = GetInt(md, "maxCharges", 0),
                        RemoveOnLeave = GetBool(md, "removeOnLeave", true),
                        ClearOnDeath = GetBool(md, "clearOnDeath", false)
                    };
                    var parts = GetList(md, "requiredClothes");
                    if (parts != null && parts.Count > 0 && def.Scope == OverlayScope.Side)
                    {
                        def.RequiredClothes = new List<int>();
                        foreach (object part in parts) def.RequiredClothes.Add(Convert.ToInt32(part));
                    }
                    var rList = GetList(md, "rules");
                    if (rList != null)
                    {
                        for (int i = 0; i < rList.Count; i++)
                        {
                            IrRule r = ParseRule(rList[i] as Dictionary<string, object>, RuleSource.Mark);
                            if (r != null) { def.Rules.Add(r); loaded++; }
                        }
                    }
                    book.RegisterMarkDef(def);
                }
            }

            return loaded;
        }

        private static IrRule ParseRule(Dictionary<string, object> d, RuleSource defaultSource)
        {
            if (d == null) return null;
            var r = new IrRule();
            r.RuleId = GetStr(d, "ruleId", "");
            r.Source = ParseRuleSource(GetStr(d, "source", ""), defaultSource);
            r.Timing = ParseRuleTiming(GetStr(d, "timing", "OnActionHit"));
            r.Order = GetInt(d, "order", 0);
            r.AllowReentry = GetBool(d, "allowReentry", false);
            r.Condition = ParseExpr(GetDict(d, "condition"));
            r.Body = ParseStmtList(GetList(d, "body"));
            return r;
        }

        private static List<IrStmt> ParseStmtList(List<object> list)
        {
            if (list == null || list.Count == 0) return null;
            var res = new List<IrStmt>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                IrStmt s = ParseStmt(list[i] as Dictionary<string, object>);
                if (s != null) res.Add(s);
            }
            return res;
        }

        private static IrStmt ParseStmt(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var s = new IrStmt();
            s.Op = GetStr(d, "op", "");
            s.Cond = ParseExpr(GetDict(d, "cond"));
            s.ThenBlock = ParseStmtList(GetList(d, "then"));
            s.ElseBlock = ParseStmtList(GetList(d, "else"));
            s.VarName = GetStr(d, "var", null);
            s.ValueExpr = ParseExpr(GetDict(d, "value"));
            s.CollectionExpr = ParseExpr(GetDict(d, "collection"));
            s.IterVar = GetStr(d, "iterVar", "it");
            s.Body = ParseStmtList(GetList(d, "body"));

            if (s.Op == "action")
            {
                s.ActionKind = ParseActionKind(GetStr(d, "action", "ChangeHp"));
                s.ActionLayer = ParsePriorityLayer(GetStr(d, "layer", "L1_Normal"));
                s.SwitchReason = ParseSwitchReason(GetStr(d, "switchReason", "ForcedMidTurn"));
                s.SaveAs = GetStr(d, "saveAs", null);
                s.ChanceExpr = ParseExpr(GetDict(d, "chance"));
                s.TargetExpr = ParseExpr(GetDict(d, "target"));
                s.AmountExpr = ParseExpr(GetDict(d, "amount"));
                s.ElementExpr = ParseExpr(GetDict(d, "element"));
                s.SkillExpr = ParseExpr(GetDict(d, "skill"));
                s.SubKindExpr = ParseExpr(GetDict(d, "subKind"));
                s.StatExpr = ParseExpr(GetDict(d, "stat"));
                s.TurnsExpr = ParseExpr(GetDict(d, "turns"));
                s.Tag = GetStr(d, "tag", null);
                s.IntParam = GetInt(d, "intParam", 0);
                s.IntParam2 = GetInt(d, "intParam2", s.ActionKind == ActionKind.ChangeStage ? -1 : 0);
                s.OverlaySpec = ParseOverlaySpec(GetDict(d, "overlay"));
            }
            return s;
        }

        private static IrOverlaySpec ParseOverlaySpec(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var spec = new IrOverlaySpec();
            spec.Scope = ParseOverlayScope(GetStr(d, "scope", "Unit"));
            spec.Turns = GetNullableInt(d, "turns");
            spec.TurnsExpr = ParseExpr(GetDict(d, "turnsExpr"));
            spec.Charges = GetNullableInt(d, "charges");
            spec.ChargesExpr = ParseExpr(GetDict(d, "chargesExpr"));
            spec.SourceKey = GetStr(d, "sourceKey", null);
            string mp = GetStr(d, "mergePolicy", "Refresh");
            spec.MergePolicy = string.Equals(mp, "Stack", StringComparison.OrdinalIgnoreCase)
                ? OverlayMergePolicy.Stack
                : OverlayMergePolicy.Refresh;
            spec.RemoveOnLeave = GetBool(d, "removeOnLeave", true);
            spec.RemoveOnActionEnd = GetBool(d, "removeOnActionEnd", false);
            spec.PendingNextTurn = GetBool(d, "pendingNextTurn", false);
            spec.Kind = ParseOverlayKind(GetStr(d, "kind", "ActionHook"));
            spec.SuppressMask = ParseSuppressMask(GetList(d, "suppressMask"));
            spec.HookPhase = ParseHookPhase(GetStr(d, "phase", "Before"));
            spec.HookSlot = ParseHookSlot(GetStr(d, "hookSlot", null));
            spec.HookRole = ParseHookRole(GetStr(d, "role", spec.Kind == OverlayKind.Projection ? "AsSource" : "AsTarget"));
            spec.HookAction = ParseActionKind(GetStr(d, "hookAction", "UseSkill"));
            spec.CancelAction = GetBool(d, "cancel", false);
            spec.RewriteAmountExpr = ParseExpr(GetDict(d, "rewriteAmount"));
            spec.ProjField = ParseProjField(GetStr(d, "projField", "SessionDamage"));
            spec.ProjStat = ParseStatKind(GetStr(d, "projStat", "Atk"));
            spec.ProjOp = ParseProjOp(GetStr(d, "projOp", "Override"));
            spec.ProjValueExpr = ParseExpr(GetDict(d, "projValue"));
            spec.Layer = ParsePriorityLayer(GetStr(d, "layer", "L1_Normal"));
            spec.ChanceExpr = ParseExpr(GetDict(d, "chance"));
            spec.ActiveCond = ParseExpr(GetDict(d, "activeCond"));
            spec.SnapshotVarNames = GetStrList(GetList(d, "snapshotVars"));
            spec.OnSuccess = ParseStmtList(GetList(d, "onSuccess"));
            spec.OnFail = ParseStmtList(GetList(d, "onFail"));
            spec.OnExpired = ParseStmtList(GetList(d, "onExpired"));
            spec.OnTurnEnd = ParseStmtList(GetList(d, "onTurnEnd"));
            spec.Tags = GetStrList(GetList(d, "tags"));
            spec.IgnoreTags = GetStrList(GetList(d, "ignoreTags"));
            spec.IconId = GetInt(d, "iconId", 0);

            var iconParams = GetList(d, "iconParams");
            if (iconParams != null && iconParams.Count > 0)
            {
                spec.IconParamExprs = new List<IrExpr>(iconParams.Count);
                for (int i = 0; i < iconParams.Count; i++)
                    spec.IconParamExprs.Add(ParseExpr(iconParams[i] as Dictionary<string, object>));
            }
            return spec;
        }

        private static IrExpr ParseExpr(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var e = new IrExpr();
            e.Op = GetStr(d, "op", "");
            object cv;
            if (d.TryGetValue("value", out cv)) e.ConstValue = cv;
            e.VarName = GetStr(d, "var", null);
            e.PropName = GetStr(d, "prop", null);
            e.IntArg = GetInt(d, "intArg", 0);
            e.Left = ParseExpr(GetDict(d, "left"));
            e.Right = ParseExpr(GetDict(d, "right"));
            e.Source = ParseExpr(GetDict(d, "source"));
            e.Predicate = ParseExpr(GetDict(d, "predicate"));
            e.KeyExpr = ParseExpr(GetDict(d, "key"));
            e.BinOp = GetStr(d, "binOp", null);
            e.AggKind = GetStr(d, "agg", null);
            e.PickCount = GetInt(d, "count", 1);
            e.IterVar = GetStr(d, "iterVar", "it");

            var items = GetList(d, "items");
            if (items != null && items.Count > 0)
            {
                e.Items = new List<IrExpr>(items.Count);
                for (int i = 0; i < items.Count; i++)
                    e.Items.Add(ParseExpr(items[i] as Dictionary<string, object>));
            }
            return e;
        }

        private static RuleSource ParseRuleSource(string s, RuleSource def)
        {
            if (s == "Skill") return RuleSource.Skill;
            if (s == "Soul") return RuleSource.Soul;
            if (s == "System") return RuleSource.System;
            if (s == "Mark") return RuleSource.Mark;
            return def;
        }

        private static RuleTiming ParseRuleTiming(string s)
        {
            switch (s)
            {
                case "OnBattleStart": return RuleTiming.OnBattleStart;
                case "OnSwitchIn": return RuleTiming.OnSwitchIn;
                case "OnDetermineOrder": return RuleTiming.OnDetermineOrder;
                case "OnTurnStart": return RuleTiming.OnTurnStart;
                case "OnOrderResolved": return RuleTiming.OnOrderResolved;
                case "OnTurnSwitch": return RuleTiming.OnTurnSwitch;
                case "BeforeAttack": return RuleTiming.BeforeAttack;
                case "OnActionHit": return RuleTiming.OnActionHit;
                case "OnActionAlways": return RuleTiming.OnActionAlways;
                case "AfterHit": return RuleTiming.AfterHit;
                case "AfterBeingHit": return RuleTiming.AfterBeingHit;
                case "OnActionEnd": return RuleTiming.OnActionEnd;
                case "OnTurnEnd": return RuleTiming.OnTurnEnd;
                case "OnDeath": return RuleTiming.OnDeath;
                case "OnKill": return RuleTiming.OnKill;
                case "OnCompanionDeath": return RuleTiming.OnCompanionDeath;
                default: return RuleTiming.OnActionHit;
            }
        }

        private static ActionKind ParseActionKind(string s)
        {
            switch (s)
            {
                case "ChangeHp": return ActionKind.ChangeHp;
                case "ChangeShield": return ActionKind.ChangeShield;
                case "ChangeStage": return ActionKind.ChangeStage;
                case "ChangeStatus": return ActionKind.ChangeStatus;
                case "ChangePp": return ActionKind.ChangePp;
                case "UseSkill": return ActionKind.UseSkill;
                case "SwitchUnit": return ActionKind.SwitchUnit;
                case "ChangeOverlay": return ActionKind.ChangeOverlay;
                case "TriggerRule": return ActionKind.TriggerRule;
                case "ReviveUnit": return ActionKind.ReviveUnit;
                case "ChangeMark": return ActionKind.ChangeMark;
                case "SpawnCompanion": return ActionKind.SpawnCompanion;
                case "SwapWithCompanion": return ActionKind.SwapWithCompanion;
                case "QueueExtraAction": return ActionKind.QueueExtraAction;
                default: return ActionKind.ChangeHp;
            }
        }

        private static SwitchReason ParseSwitchReason(string s)
        {
            switch (s)
            {
                case "BattleStart": return SwitchReason.BattleStart;
                case "Manual": return SwitchReason.Manual;
                case "ForcedMidTurn": return SwitchReason.ForcedMidTurn;
                case "OnDeath": return SwitchReason.OnDeath;
                default: return SwitchReason.ForcedMidTurn;
            }
        }

        private static PriorityLayer ParsePriorityLayer(string s)
        {
            switch (s)
            {
                case "L0_Base": return PriorityLayer.L0_Base;
                case "L1_Normal": return PriorityLayer.L1_Normal;
                case "L2_Pierce": return PriorityLayer.L2_Pierce;
                case "L3_Absolute": return PriorityLayer.L3_Absolute;
                default: return PriorityLayer.L1_Normal;
            }
        }

        private static OverlayScope ParseOverlayScope(string s)
        {
            if (s == "Side") return OverlayScope.Side;
            if (s == "Field") return OverlayScope.Field;
            return OverlayScope.Unit;
        }

        private static OverlayKind ParseOverlayKind(string s)
        {
            if (s == "Projection") return OverlayKind.Projection;
            if (s == "Suppress") return OverlayKind.Suppress;
            return OverlayKind.ActionHook;
        }

        private static SuppressFlags ParseSuppressMask(List<object> list)
        {
            if (list == null || list.Count == 0) return SuppressFlags.None;
            SuppressFlags mask = SuppressFlags.None;
            for (int i = 0; i < list.Count; i++)
            {
                string s = list[i] as string;
                if (s == "Hooks") mask |= SuppressFlags.Hooks;
                else if (s == "Projections") mask |= SuppressFlags.Projections;
                else if (s == "TimingRules") mask |= SuppressFlags.TimingRules;
                else if (s == "Shields") mask |= SuppressFlags.Shields;
            }
            return mask;
        }

        private static HookPhase ParseHookPhase(string s)
        {
            return s == "After" ? HookPhase.After : HookPhase.Before;
        }

        private static HookSlot ParseHookSlot(string s)
        {
            if (string.IsNullOrEmpty(s) || s == "Auto") return HookSlot.Auto;
            if (s == "General") return HookSlot.General;
            if (s == "SkillInvalidation") return HookSlot.SkillInvalidation;
            if (s == "HitEffectSuppression") return HookSlot.HitEffectSuppression;
            if (s == "Dodge") return HookSlot.Dodge;
            if (s == "AttackImmunity") return HookSlot.AttackImmunity;
            if (s == "BeforeBeingHit") return HookSlot.BeforeBeingHit;
            if (s == "LethalGuard") return HookSlot.LethalGuard;
            return HookSlot.Auto;
        }

        private static HookMatchRole ParseHookRole(string s)
        {
            if (s == "AsSource") return HookMatchRole.AsSource;
            if (s == "Any") return HookMatchRole.Any;
            return HookMatchRole.AsTarget;
        }

        private static ProjField ParseProjField(string s)
        {
            switch (s)
            {
                case "UnitMaxHp": return ProjField.UnitMaxHp;
                case "UnitStat": return ProjField.UnitStat;
                case "UnitStage": return ProjField.UnitStage;
                case "UnitElement": return ProjField.UnitElement;
                case "SkillPower": return ProjField.SkillPower;
                case "SkillPriority": return ProjField.SkillPriority;
                case "SkillElement": return ProjField.SkillElement;
                case "SkillGuaranteedHit": return ProjField.SkillGuaranteedHit;
                case "SessionTypeMulPct": return ProjField.SessionTypeMulPct;
                case "SessionAccuracyPct": return ProjField.SessionAccuracyPct;
                case "SessionCritRatePct": return ProjField.SessionCritRatePct;
                case "SessionDamage": return ProjField.SessionDamage;
                case "DamageRedirectPct": return ProjField.DamageRedirectPct;
                default: return ProjField.SessionDamage;
            }
        }

        private static StatKind ParseStatKind(string s)
        {
            switch (s)
            {
                case "Atk": return StatKind.Atk;
                case "Def": return StatKind.Def;
                case "SpAtk": return StatKind.SpAtk;
                case "SpDef": return StatKind.SpDef;
                case "Speed": return StatKind.Speed;
                case "MaxHp": return StatKind.MaxHp;
                case "Hit": return StatKind.Hit;
                default: return StatKind.Atk;
            }
        }

        private static ProjectionOp ParseProjOp(string s)
        {
            switch (s)
            {
                case "MulPct": return ProjectionOp.MulPct;
                case "Add": return ProjectionOp.Add;
                case "Override": return ProjectionOp.Override;
                case "ClampMin": return ProjectionOp.ClampMin;
                case "ClampMax": return ProjectionOp.ClampMax;
                default: return ProjectionOp.Override;
            }
        }

        private static string GetStr(Dictionary<string, object> d, string k, string def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v is string s) return s;
            return def;
        }

        private static int GetInt(Dictionary<string, object> d, string k, int def)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return def;
            if (v is int i) return i;
            if (v is long l) return (int)l;
            if (v is double db) return (int)db;
            return def;
        }

        private static int? GetNullableInt(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return null;
            return GetInt(d, k, 0);
        }

        private static bool GetBool(Dictionary<string, object> d, string k, bool def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v is bool b) return b;
            return def;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string k)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v)) return v as Dictionary<string, object>;
            return null;
        }

        private static List<object> GetList(Dictionary<string, object> d, string k)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v)) return v as List<object>;
            return null;
        }

        private static List<string> GetStrList(List<object> list)
        {
            if (list == null || list.Count == 0) return null;
            var res = new List<string>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is string s) res.Add(s);
            }
            return res;
        }

        /// <summary>零依赖极简递归下降 JSON 解析器（兼容 net472 与 HybridCLR）。</summary>
        internal sealed class MiniJson
        {
            private readonly string _s;
            private int _i;

            private MiniJson(string s) { _s = s; _i = 0; }

            public static object Parse(string json)
            {
                if (string.IsNullOrEmpty(json)) return null;
                var p = new MiniJson(json);
                return p.ParseValue();
            }

            private void SkipWs()
            {
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF') _i++;
                    else break;
                }
            }

            private object ParseValue()
            {
                SkipWs();
                if (_i >= _s.Length) return null;
                char c = _s[_i];
                if (c == '{') return ParseObject();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't' && _i + 3 < _s.Length && _s.Substring(_i, 4) == "true") { _i += 4; return true; }
                if (c == 'f' && _i + 4 < _s.Length && _s.Substring(_i, 5) == "false") { _i += 5; return false; }
                if (c == 'n' && _i + 3 < _s.Length && _s.Substring(_i, 4) == "null") { _i += 4; return null; }
                return ParseNumber();
            }

            private Dictionary<string, object> ParseObject()
            {
                var obj = new Dictionary<string, object>();
                _i++; // '{'
                SkipWs();
                if (_i < _s.Length && _s[_i] == '}') { _i++; return obj; }
                while (_i < _s.Length)
                {
                    SkipWs();
                    string key = ParseString();
                    SkipWs();
                    if (_i < _s.Length && _s[_i] == ':') _i++;
                    object val = ParseValue();
                    if (key != null) obj[key] = val;
                    SkipWs();
                    if (_i < _s.Length && _s[_i] == ',') { _i++; SkipWs(); if (_i < _s.Length && (_s[_i] == ']' || _s[_i] == '}')) { _i++; break; } continue; }
                    if (_i < _s.Length && _s[_i] == '}') { _i++; break; }
                    break;
                }
                return obj;
            }

            private List<object> ParseArray()
            {
                var arr = new List<object>();
                _i++; // '['
                SkipWs();
                if (_i < _s.Length && _s[_i] == ']') { _i++; return arr; }
                while (_i < _s.Length)
                {
                    arr.Add(ParseValue());
                    SkipWs();
                    if (_i < _s.Length && _s[_i] == ',') { _i++; SkipWs(); if (_i < _s.Length && (_s[_i] == ']' || _s[_i] == '}')) { _i++; break; } continue; }
                    if (_i < _s.Length && _s[_i] == ']') { _i++; break; }
                    break;
                }
                return arr;
            }

            private string ParseString()
            {
                if (_i >= _s.Length || _s[_i] != '"') return null;
                _i++;
                var sb = new StringBuilder();
                while (_i < _s.Length)
                {
                    char c = _s[_i++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && _i < _s.Length)
                    {
                        char e = _s[_i++];
                        switch (e)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_i + 4 <= _s.Length)
                                {
                                    int code;
                                    if (int.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                        sb.Append((char)code);
                                    _i += 4;
                                }
                                break;
                        }
                    }
                    else sb.Append(c);
                }
                return sb.ToString();
            }

            private object ParseNumber()
            {
                int start = _i;
                bool isFloat = false;
                if (_i < _s.Length && _s[_i] == '-') _i++;
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c >= '0' && c <= '9') _i++;
                    else if (c == '.' || c == 'e' || c == 'E' || c == '+' || c == '-') { isFloat = true; _i++; }
                    else break;
                }
                string sub = _s.Substring(start, _i - start);
                if (!isFloat)
                {
                    int iv;
                    if (int.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) return iv;
                    long lv;
                    if (long.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return lv;
                }
                double dv;
                if (double.TryParse(sub, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) return dv;
                return 0;
            }
        }
    }
}
