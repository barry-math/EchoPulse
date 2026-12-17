using System;
using Seer.Battle.Next.Domain;

namespace Seer.Battle.Next.Buffs
{
    /// <summary>
    /// 公理三：专属印记 / 专属资源底层存储与生命周期引擎（与 OverlayEngine 并列）。
    /// 统一管理 BattleState.Marks 的三级作用域查找、只读查询、卸载衍生 Overlay、离场/阵亡清理与客观时间轨道倒计时。
    /// </summary>
    public static class MarkEngine
    {
        public static MarkEntry Find(BattleState state, string key, OverlayScope scope, int ownerSide, int ownerUnitId)
        {
            if (state == null || string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < state.Marks.Count; i++)
            {
                MarkEntry m = state.Marks[i];
                if (m.Key == key && m.Scope == scope &&
                    (scope == OverlayScope.Field ||
                     (scope == OverlayScope.Side && m.OwnerSide == ownerSide) ||
                     (scope == OverlayScope.Unit && m.OwnerUnitInstanceId == ownerUnitId)))
                {
                    return m;
                }
            }
            return null;
        }

        public static int Query(BattleState state, object source, string key, bool queryTurns)
        {
            if (state == null || string.IsNullOrEmpty(key)) return 0;

            if (source is UnitState u)
            {
                MarkEntry m = Find(state, key, OverlayScope.Unit, u.Side, u.InstanceId);
                return m == null ? 0 : (queryTurns ? m.RemainingTurns : m.Stacks);
            }
            if (source is TeamState team)
            {
                MarkEntry m = Find(state, key, OverlayScope.Side, team.Side, -1);
                return m == null ? 0 : (queryTurns ? m.RemainingTurns : m.Stacks);
            }
            if (queryTurns)
            {
                MarkEntry m = Find(state, key, OverlayScope.Field, -1, -1);
                return m == null ? 0 : m.RemainingTurns;
            }

            int total = 0;
            for (int i = 0; i < state.Marks.Count; i++)
            {
                if (state.Marks[i].Key == key) total += state.Marks[i].Stacks;
            }
            return total;
        }

        public static int QueryCharges(BattleState state, object source, string key)
        {
            if (state == null || string.IsNullOrEmpty(key)) return 0;

            if (source is UnitState u)
            {
                MarkEntry m = Find(state, key, OverlayScope.Unit, u.Side, u.InstanceId);
                return m == null ? 0 : m.RemainingCharges;
            }
            if (source is TeamState team)
            {
                MarkEntry m = Find(state, key, OverlayScope.Side, team.Side, -1);
                return m == null ? 0 : m.RemainingCharges;
            }
            MarkEntry fm = Find(state, key, OverlayScope.Field, -1, -1);
            return fm == null ? 0 : fm.RemainingCharges;
        }

        public static void Remove(BattleState state, MarkEntry mark)
        {
            if (state == null || mark == null) return;
            int idx = state.Marks.IndexOf(mark);
            if (idx >= 0) RemoveAtAndDetachOverlays(state, idx);
        }

        public static string BuildSourcePrefix(MarkEntry m)
        {
            if (m == null) return "mark:";
            if (m.Scope == OverlayScope.Field) return "mark:" + m.Key + "@f";
            if (m.Scope == OverlayScope.Side) return "mark:" + m.Key + "@s" + m.OwnerSide;
            return "mark:" + m.Key + "@u" + m.OwnerUnitInstanceId;
        }

        public static void RemoveAtAndDetachOverlays(BattleState state, int markIndex)
        {
            if (state == null || markIndex < 0 || markIndex >= state.Marks.Count) return;
            MarkEntry m = state.Marks[markIndex];
            state.Marks.RemoveAt(markIndex);

            string exactPrefix = BuildSourcePrefix(m);
            string subPrefix = exactPrefix + ":";
            for (int i = state.Overlays.Count - 1; i >= 0; i--)
            {
                Overlay ov = state.Overlays[i];
                if (string.IsNullOrEmpty(ov.SourceKey)) continue;
                if (ov.SourceKey == exactPrefix || ov.SourceKey.StartsWith(subPrefix, StringComparison.Ordinal))
                    state.Overlays.RemoveAt(i);
            }
        }

        public static void OnUnitLeave(BattleState state, UnitState leavingUnit)
        {
            if (state == null || leavingUnit == null) return;
            for (int i = state.Marks.Count - 1; i >= 0; i--)
            {
                MarkEntry m = state.Marks[i];
                if (m.Scope == OverlayScope.Unit && m.OwnerUnitInstanceId == leavingUnit.InstanceId && m.RemoveOnLeave)
                    RemoveAtAndDetachOverlays(state, i);
            }
        }

        public static void OnUnitDeath(BattleState state, UnitState deadUnit)
        {
            if (state == null || deadUnit == null) return;
            for (int i = state.Marks.Count - 1; i >= 0; i--)
            {
                MarkEntry m = state.Marks[i];
                if (m.Scope == OverlayScope.Unit && m.OwnerUnitInstanceId == deadUnit.InstanceId && m.ClearOnDeath)
                    RemoveAtAndDetachOverlays(state, i);
            }
        }

        public static void TickTurnEnd(BattleState state)
        {
            if (state == null) return;
            for (int i = state.Marks.Count - 1; i >= 0; i--)
            {
                MarkEntry m = state.Marks[i];
                if (m.RemainingTurns <= 0) continue; // -1 永久跳过
                m.RemainingTurns--;
                if (m.RemainingTurns <= 0)
                    RemoveAtAndDetachOverlays(state, i);
            }
        }
    }
}
