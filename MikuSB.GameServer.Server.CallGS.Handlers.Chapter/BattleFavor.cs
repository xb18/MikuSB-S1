using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database.Character;
using MikuSB.Database.Lineup;
using MikuSB.GameServer.Game.Player;
using MikuSB.GameServer.Server.CallGS.Handlers.House;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Chapter;

/// <summary>
/// 2026-11-28 追加（修复记录第 600 节）：把「消耗体力」折算成少女好感。
///
/// 官服口径（社区实测，与游戏内表现一致）：
///   · 1 点体力 = 6 点好感总量；
///   · 总量在队伍里的不同少女之间平分（编队 3 人各得 1/3，单人清体力则独得全部）；
///   · 同一少女的不同装甲只算一个份额（五套换装不会重复吃）；
///   · 试用角色占份额但不给玩家好感。
///
/// 挂在 ChapterVigor.ConsumeCost 上，因为「作战（进关）」和「速战 / 扫荡」共用这一处扣费，
/// 只要扣了体力就等于打了一仗，不需要每个入口各写一遍。
///
/// 少女 ID 的取法：角色卡的 Detail 就是少女编号（Resources/item/templates/card.json 里
/// Detail=1 → card.girl011 安卡希雅 → 基地 NpcName1），所以直接从 TemplateId 拆 Detail 即可，
/// 不必再查 open_girl.json 的 ProfileID 映射。
/// </summary>
internal static class BattleFavor
{
	/// <summary>每点体力折算的好感总量（官服口径）。</summary>
	private const uint FavorPerVigor = 6u;

	/// <summary>
	/// 客户端 HouseStorage.EGirlAttr.AddLoveFromLastFight 的下标（探针实读 = 6）。
	/// 少女属性基址 = 少女ID × GirlAttrCount(50)，所以这一位的 sid = 少女ID*50 + 6。
	/// </summary>
	private const int AddLoveFromLastFightOffset = 6;

	private static readonly Logger Log = new Logger("Favor");

	private static readonly object _lock = new object();

	/// <summary>可入住少女（Resources/house/open_girl.json 的 GirlId），只对这些写好感，避免写野属性。</summary>
	private static HashSet<int>? _girlWhitelist;

	/// <summary>扣完体力后按编队发好感。cost 为本次消耗的体力。</summary>
	public static async Task AwardByVigor(Connection connection, PlayerInstance player, uint cost, NtfSyncPlayer sync)
	{
		if (connection?.Player == null || player == null || cost == 0)
		{
			return;
		}
		LineupDataInfo lineup = CurrentLineup(player);
		if (lineup == null)
		{
			return;
		}
		// 同一少女的多个装甲（不同 guid / 不同 TemplateId）合并成一个份额，但要记住出现次数：
		// 客户端 CalGirlLove 拿到属性后会自己 ÷「该少女在队伍里的出现次数」（反汇编确认，
		// umg_common_clean_result.lua L278-306 里 tbGirlCount[pCard.Detail]），
		// 所以下发值要乘回去，界面上才正好显示每人应得的那份。
		Dictionary<int, int> girlSeen = new Dictionary<int, int>(3);
		List<int> girlIds = new List<int>(3);
		foreach (uint guid in new uint[3] { lineup.Member1, lineup.Member2, lineup.Member3 })
		{
			if (guid == 0)
			{
				continue;
			}
			CharacterInfo character = player.CharacterManager?.GetCharacterByGUID(guid);
			if (character == null)
			{
				// 编队里查不到的成员按「试用角色」处理：占着位置但不吃好感。
				continue;
			}
			int girlId = (int)((character.TemplateId >> 16) & 0xFFFF);
			if (girlId <= 0)
			{
				continue;
			}
			if (girlSeen.TryGetValue(girlId, out int times))
			{
				girlSeen[girlId] = times + 1;
			}
			else
			{
				girlSeen[girlId] = 1;
				girlIds.Add(girlId);
			}
		}
		if (girlIds.Count == 0)
		{
			return;
		}
		uint each = cost * FavorPerVigor / (uint)girlIds.Count;
		if (each == 0)
		{
			return;
		}
		HashSet<int> whitelist = LoadGirlWhitelist();
		int written = 0;
		foreach (int girlId in girlIds)
		{
			if (whitelist.Count > 0 && !whitelist.Contains(girlId))
			{
				// 还没开宿舍的少女（open_girl.json 里没有）不发，免得写进没人读的野属性。
				continue;
			}
			// sendImmediate 关掉：作战时人不在基地，好感条不打开，走 1004 同步包就够，
			// 免得进关流程里多插几个 1011 包。
			await HouseFavor.Award(connection, girlId, each, sync, sendImmediate: false);
			// 第 601 节：结算界面的「好感度 +N」不读好感本体，读的是这一位——
			// 客户端 HouseStorage.EGirlAttr.AddLoveFromLastFight = 6，
			// 取值走 GetCharacterAttr(Detail, 6) = 属性 (101, 少女ID*50 + 6)。
			// 只加好感不写这一位，界面就只显示「好感度 / 已上限」，加数动画一条都不播
			// （umg_common_clean_result.ShowRoleLove → CalGirlLove 里只认这一个来源）。
			// 客户端会把这个值 ÷ 该少女在队伍里的出现次数，所以要乘回去。
			uint shownEach = each * (uint)girlSeen[girlId];
			await HouseAttr.SetAsync(connection, (uint)(girlId * 50 + AddLoveFromLastFightOffset), shownEach, sync);
			written++;
		}
		if (written > 0)
		{
			Log.Info($"uid={player.Uid} vigor={cost} favor=+{each}x{written} girls={string.Join('/', girlIds)}");
		}
	}

	/// <summary>
	/// 普通编队的 Index。客户端 Formation.NORMAL_INDEX 实测 = 29（3.6.0 客户端探针读出来，
	/// GetCurLineupIndex() 也返回 29），不是 0 也不是 1 —— 存档里 1/9/10/13/15 那些是
	/// 试玩、联机、赛季等场景编队，别拿它们发好感。
	/// </summary>
	private const int NormalLineupIndex = 29;

	/// <summary>
	/// 当前编队：依次找 普通编队（29）→ 0 → 编号最小的非空编队。
	/// </summary>
	private static LineupDataInfo CurrentLineup(PlayerInstance player)
	{
		Dictionary<int, LineupDataInfo> lineups = player.LineupManager?.LineupData?.LineupInfo;
		if (lineups == null || lineups.Count == 0)
		{
			return null;
		}
		if (lineups.TryGetValue(NormalLineupIndex, out LineupDataInfo normal) && HasMember(normal))
		{
			return normal;
		}
		if (lineups.TryGetValue(0, out LineupDataInfo zero) && HasMember(zero))
		{
			return zero;
		}
		return lineups.OrderBy((KeyValuePair<int, LineupDataInfo> x) => x.Key)
			.Select((KeyValuePair<int, LineupDataInfo> x) => x.Value)
			.FirstOrDefault(HasMember);
	}

	/// <summary>
	/// 可入住少女白名单（Resources/house/open_girl.json 的 GirlId）。
	/// 文件缺失时返回空集合，此时不做过滤（按「全都能加」处理），保证功能本身可用。
	/// </summary>
	private static HashSet<int> LoadGirlWhitelist()
	{
		lock (_lock)
		{
			if (_girlWhitelist != null)
			{
				return _girlWhitelist;
			}
			HashSet<int> set = new HashSet<int>();
			try
			{
				string path = Path.Combine(Directory.GetCurrentDirectory(), "Resources", "house", "open_girl.json");
				if (File.Exists(path))
				{
					JsonArray array = JsonNode.Parse(File.ReadAllText(path))?.AsArray();
					if (array != null)
					{
						foreach (JsonNode node in array)
						{
							if (node is JsonObject obj)
							{
								int id = HouseJson.NumField(obj, "GirlId");
								if (id > 0)
								{
									set.Add(id);
								}
							}
						}
					}
				}
			}
			catch (Exception ex)
			{
				Log.Warn("load open_girl.json failed: " + ex.Message);
			}
			_girlWhitelist = set;
			return set;
		}
	}

	private static bool HasMember(LineupDataInfo lineup)
	{
		return lineup != null && (lineup.Member1 != 0 || lineup.Member2 != 0 || lineup.Member3 != 0);
	}
}
