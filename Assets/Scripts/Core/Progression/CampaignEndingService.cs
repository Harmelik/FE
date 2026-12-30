using System;
using System.Collections.Generic;
using System.Linq;
using FE.Core.Config;

namespace FE.Core
{
    public sealed class CampaignDifficultyOption
    {
        public int DifficultyId { get; }
        public string Name { get; }
        public int RewindLimit { get; }
        public bool TraumaWeaknessEnabled { get; }
        public string AiSummary { get; }
        public string Description { get; }

        internal CampaignDifficultyOption(DifficultyConfig difficulty)
        {
            DifficultyId = difficulty.Id;
            Name = difficulty.Name;
            RewindLimit = difficulty.RewindLimit;
            TraumaWeaknessEnabled = difficulty.EnableTraumaWeakness;
            var tactics = new List<string>();
            if (difficulty.AiDynamicActionOrder) tactics.Add("动态出手序");
            if (difficulty.AiCoordinatedLethal) tactics.Add("多敌合击集火");
            if (difficulty.AiIgnoreZeroDamageTargets) tactics.Add("无视 0 伤或 0 命中目标，绕打后排");
            AiSummary = tactics.Count == 0 ? "固定出手序" : string.Join(" + ", tactics);
            string rewinds = RewindLimit < 0 ? "每章回溯不限次数" : $"每章可回溯 {RewindLimit} 次";
            string trauma = TraumaWeaknessEnabled ? "带伤出战会加入创伤弱点牌" : "带伤出战不加入创伤弱点牌";
            Description = $"{rewinds}，{trauma}。敌军采用{AiSummary}。";
        }
    }

    public enum CampaignRank { S, A, B, C }

    public sealed class CampaignUnitEndingEntry
    {
        public int CharacterId { get; }
        public string CharacterName { get; }
        public string FinalClassName { get; }
        public int FinalLevel { get; }
        public int BattlesDeployed { get; }
        public int TotalKills { get; }
        public int TotalRetreats { get; }
        public bool IsMvp { get; }
        public string EpilogueTitle { get; }
        public string EpilogueText { get; }

        internal CampaignUnitEndingEntry(CharacterProgressionState character, CampaignUnitRecord record, bool isMvp)
        {
            CharacterId = character.CharacterId;
            Config.Config.Character.TryGet(CharacterId, out var profile);
            CharacterName = profile?.Name ?? $"角色 #{CharacterId}";
            FinalClassName = Config.Config.Class.TryGet(character.CurrentClassId, out var job)
                ? job.Name : $"职业 #{character.CurrentClassId}";
            FinalLevel = character.Level;
            BattlesDeployed = record.BattlesDeployed;
            TotalKills = record.TotalKills;
            TotalRetreats = record.TotalRetreats;
            IsMvp = isMvp;

            // Use character identity, even if the player changed the hero's class.
            var (title, story) = profile?.Code switch
            {
                "hero_knight" => ("边境的旗手",
                    "受封骑士的那天，向王都请领的第一份差事，便是护送流民还乡。此后每逢春耕，村口总能望见那面旧军旗。"),
                "emerald_ranger" => ("林间的引路人",
                    "重回边境哨所，将穿过峡谷的两条小径刻在白桦树皮上。多年后山洪再起，村里人循着刻痕，全都平安出了山。"),
                "arcane_scholar" => ("星塔的守灯人",
                    "回到星塔，花了七年算出峡谷的汛期。每当上游将有大雨，塔顶便会提前一夜亮起蓝火。"),
                "mechanism_crossbow" => ("巧手匠师",
                    "把连弩的机括拆了，替边境村的磨坊装了一架水车。磨坊主说，隔着三条街也能听出那熟悉的咔嗒声。"),
                "iron_vanguard" => ("铁桥的守望者",
                    "卸下重甲，在铁桥西岸开了间小驿站。哪怕遇上大雪，也总要等最后一辆马车过了桥才肯打烊。"),
                _ => ("边境的故人", "战后返回故乡。每到收获的季节，总有一封写给昔日同袍的信，随商队送往边境。")
            };
            EpilogueTitle = title;
            if (BattlesDeployed == 0)
            {
                EpilogueText = story;
                return;
            }
            string service = TotalRetreats == 0
                ? $"出战{BattlesDeployed}次，未尝撤退。"
                : $"出战{BattlesDeployed}次，曾有{TotalRetreats}次负伤撤退。";
            string honor = IsMvp
                ? (TotalKills > 0 ? $"以击破{TotalKills}人的战功，名列全军功簿之首。" : "功簿上，全军首功归于此人。")
                : string.Empty;
            EpilogueText = service + honor + story;
        }
    }

    public sealed class CampaignEndingSummary
    {
        public int DifficultyId { get; }
        public string DifficultyName { get; }
        public int ClearedChapterCount { get; }
        public int TotalChapterCount { get; }
        public int TotalTurns { get; }
        public int TotalRewinds { get; }
        public int TotalDefeatedEnemies { get; }
        public int TotalRetreats { get; }
        public int BonusObjectivesAchieved { get; }
        public int FinalXpCap { get; }
        public int FinalGold { get; }
        public int UnlockedCardCount { get; }
        public CampaignRank Rank { get; }
        public int RankScore { get; }
        public string RankTitle { get; }
        public string RankSummary { get; }
        /// <summary>Zero when no character has a recorded deployment.</summary>
        public int MvpCharacterId { get; }
        public IReadOnlyList<CampaignUnitEndingEntry> UnitEndings { get; }
        public IReadOnlyList<CampaignChapterRecord> ChapterRecords { get; }

        internal CampaignEndingSummary(CampaignProgressState campaign)
        {
            DifficultyId = campaign.DifficultyId;
            DifficultyName = CampaignEndingService.GetDifficultyName(DifficultyId);
            FinalXpCap = campaign.CampaignXpCap;
            FinalGold = campaign.Gold;
            UnlockedCardCount = campaign.UnlockedCardIds.Count;
            ChapterRecords = campaign.UniqueChapters().OrderBy(c => c.StageId).ToList().AsReadOnly();
            // Legacy saves know which chapters were cleared, but lack performance data for them.
            ClearedChapterCount = campaign.CompletedStageIds.Where(id => Config.Config.Stage.TryGet(id, out _))
                .Union(ChapterRecords.Select(c => c.StageId)).Count();
            TotalChapterCount = Math.Max(Config.Config.Stage.Count, ClearedChapterCount);
            TotalTurns = (int)Math.Min(int.MaxValue, ChapterRecords.Sum(c => (long)c.Turns));
            TotalRewinds = (int)Math.Min(int.MaxValue, ChapterRecords.Sum(c => (long)c.Rewinds));
            TotalDefeatedEnemies = (int)Math.Min(int.MaxValue, ChapterRecords.Sum(c => (long)c.DefeatedEnemies));
            var units = campaign.UnitTotals(ChapterRecords)
                .Where(p => p.Key == p.Value.CharacterId && campaign.RosterState.IsAlly(p.Key))
                .ToDictionary(p => p.Key, p => p.Value);
            TotalRetreats = (int)Math.Min(int.MaxValue, units.Values.Sum(u => (long)u.TotalRetreats));
            BonusObjectivesAchieved = ChapterRecords.Count(c => c.BonusObjectiveAchieved);

            MvpCharacterId = units.Values.Where(u => u.BattlesDeployed > 0)
                .OrderByDescending(u => u.TotalKills).ThenByDescending(u => u.BattlesDeployed)
                .ThenBy(u => u.TotalRetreats).ThenBy(u => u.CharacterId)
                .Select(u => u.CharacterId).FirstOrDefault();
            var entries = new List<CampaignUnitEndingEntry>();
            foreach (var character in campaign.RosterState.Characters.Values
                .Where(c => campaign.RosterState.IsAlly(c.CharacterId)).OrderBy(c => c.CharacterId))
            {
                units.TryGetValue(character.CharacterId, out var record);
                entries.Add(new CampaignUnitEndingEntry(character, record, character.CharacterId == MvpCharacterId));
            }
            UnitEndings = entries.AsReadOnly();

            int difficultyBonus = DifficultyId switch { 3 => 10, 2 => 5, _ => 0 };
            int objectives = ChapterRecords.Count == 0 ? 0 : (int)(50L * BonusObjectivesAchieved / ChapterRecords.Count);
            long score = 45L + objectives + difficultyBonus - 5L * TotalRetreats - 2L * TotalRewinds;
            RankScore = ChapterRecords.Count == 0 ? 0 : (int)Math.Max(0, Math.Min(100, score));
            Rank = RankScore switch { >= 90 => CampaignRank.S, >= 75 => CampaignRank.A, >= 60 => CampaignRank.B, _ => CampaignRank.C };
            RankTitle = Rank switch
            {
                CampaignRank.S => "S · 传奇统帅",
                CampaignRank.A => "A · 铁血名将",
                CampaignRank.B => "B · 稳健指挥",
                _ => "C · 历战生还"
            };
            RankSummary = ChapterRecords.Count == 0 ? "暂无章节战绩，按 0 分计。"
                : $"综合 {RankScore} 分 · 基础 45 分，次要目标 {BonusObjectivesAchieved}/{ChapterRecords.Count} 加 {objectives} 分，" +
                  $"{DifficultyName}难度加 {difficultyBonus} 分，撤退 {TotalRetreats} 次扣 {5L * TotalRetreats} 分，" +
                  $"回溯 {TotalRewinds} 次扣 {2L * TotalRewinds} 分。";
        }
    }

    public static class CampaignEndingService
    {
        public static IReadOnlyList<CampaignDifficultyOption> GetDifficultyOptions() =>
            Config.Config.Difficulty.List.OrderBy(d => d.Id).Select(d => new CampaignDifficultyOption(d))
                .ToList().AsReadOnly();

        internal static string GetDifficultyName(int id) =>
            Config.Config.Difficulty.TryGet(id, out var difficulty) ? difficulty.Name :
                id switch { 1 => "普通", 2 => "困难", 3 => "疯狂", _ => $"难度 #{id}" };

        /// <summary>
        /// 评分 = 45 + 向下取整(50 × 已记录章节的次要目标达成率) + 难度加分(普通 0、困难 5、疯狂 10)
        /// − 5 × 撤退次数 − 2 × 回溯次数。限 0 至 100 分，无战绩计 0 分。S/A/B 分界为 90/75/60，其余为 C。
        /// </summary>
        public static CampaignEndingSummary BuildEndingSummary(CampaignProgressState campaign)
        {
            if (campaign == null) throw new ArgumentNullException(nameof(campaign));
            return new CampaignEndingSummary(campaign);
        }
    }
}
