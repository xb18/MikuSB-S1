using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using MikuSB.Database.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.DreamCard;

/// <summary>
/// 第 495 / 631 节：纷愿绮梦关卡通奖励（潜质点 + 棋子/礼物卡解锁）。
///
/// 现象（495）：关卡打完、结算面板正常，但「潜质点」一个没给，天赋树因为 0 点什么都点不了
/// （DreamCard_UnlockTalent 扣的是货币 52 → 属性 1/105，一直是 0）。
/// 现象（631）：清完关其它流派仍然锁着，流派页点进去提示「该流派未解锁」。
///
/// 原因：结算只把 RewardID 回给客户端（response["nRewardID"]），让客户端显示奖励图标，
/// 服务端自己从没读过 level_reward.json，也没发过东西。
/// level_reward.json 的一行是：
///   { "RewardID": 4, "CardUnlock": [58,59,...], "MoonNum": [52, 1] }
/// MoonNum 的 [0] 是**货币类型**（52 = 潜质点，对应属性 sid 2*52+1 = 105），[1] 是数量；
/// CardUnlock 里的每个 id 都对应一条属性 154/&lt;cardId&gt;（客户端 DreamCard.UnlockGID = 154）。
/// RewardID 本身由 levellist.json 的 (LevelListID, HardStage) 决定，结算里已经有映射。
///
/// 客户端判定链（运行时反汇编 + 黑盒验证）：
///   DreamCard.GetItemUnlock(id)   → tbCardConf[id].bUnLock == false 时读 me:GetAttribute(154, id) ~= 0
///                                   （bUnLock 为 true 的是初始就给的卡，不需要属性）
///   DreamCard.GetBuildUnlock(bid) → 该流派任意一张卡可用就是 true，流派页据此决定是否上锁
/// 所以只要 154 从来没写过，除初始 1~12 号卡以外的所有卡都锁着，流派页只能看到第 1 个。
///
/// 这里做三件事：
///   1. 每次普通关结算发放 MoonNum；
///   2. 每次普通关结算按 CardUnlock 解锁卡（写 154，值 1，幂等）；
///   3. 登录时按属性 152 的通关记录补发一次 —— 潜质点用 152/9 做一次性标记，
///      卡解锁用 152/8 做一次性标记（分开标记，老存档两样都要补）。
///
/// 口径说明：目前是「每次通关都发」，不是「首通才发」。官方大概是首通，
/// 但本端之前一次都没发过，首通口径会让已经通关的关卡永远补不回来，
/// 所以先按每次通关发；要改回首通只需把 GrantOnClear 的调用点加个首通判断。
/// </summary>
internal static class DreamCardLevelRewardTable
{
	private const uint LevelGid = 152u;

	/// <summary>潜质点：货币类型 52（属性 1/105，2*52+1）。</summary>
	private const uint PointsMoneyType = 52u;

	/// <summary>152/9 用作「潜质点已补发」一次性标记（0 号是挑战期号，1~9 属空关卡块）。</summary>
	private const uint PointsMarkerSid = 9u;

	/// <summary>152/8 用作「卡解锁已补发」一次性标记（与 9 分开，老存档两样都得补）。</summary>
	private const uint CardMarkerSid = 8u;

	/// <summary>客户端 DreamCard.UnlockGID = 154；某张卡已解锁 = 属性 154/&lt;cardId&gt; != 0。</summary>
	private const uint UnlockGid = 154u;

	private static Dictionary<uint, (uint MoonType, uint MoonCount, uint[] Cards)> _table;

	private static Dictionary<uint, (uint MoonType, uint MoonCount, uint[] Cards)> Table
	{
		get
		{
			if (_table != null)
			{
				return _table;
			}
			Dictionary<uint, (uint, uint, uint[])> dictionary = new Dictionary<uint, (uint, uint, uint[])>();
			try
			{
				string path = Path.Combine(ConfigManager.Config.Path.ResourcePath, "dlc", "DreamCard", "level_reward.json");
				if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonArray arr)
				{
					foreach (JsonNode? node in arr)
					{
						if (node is not JsonObject row)
						{
							continue;
						}
						uint id = ReadUInt(row["RewardID"]);
						if (id == 0)
						{
							continue;
						}
						uint type = 0u;
						uint count = 0u;
						if (row["MoonNum"] is JsonArray moon && moon.Count >= 2)
						{
							type = ReadUInt(moon[0]);
							count = ReadUInt(moon[1]);
						}
						dictionary[id] = (type, count, ReadCards(row["CardUnlock"]));
					}
				}
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("[DreamCard] level_reward.json load failed: " + ex.Message);
			}
			_table = dictionary;
			return _table;
		}
	}

	/// <summary>CardUnlock 正常是数字数组；个别行是空字符串 ""，当作没有。</summary>
	private static uint[] ReadCards(JsonNode? node)
	{
		if (node is not JsonArray arr || arr.Count == 0)
		{
			return Array.Empty<uint>();
		}
		List<uint> list = new List<uint>();
		foreach (JsonNode? item in arr)
		{
			uint cardId = ReadUInt(item);
			if (cardId != 0)
			{
				list.Add(cardId);
			}
		}
		return list.ToArray();
	}

	private static uint ReadUInt(JsonNode? node)
	{
		if (node is JsonValue v)
		{
			if (v.TryGetValue<uint>(out uint u))
			{
				return u;
			}
			if (v.TryGetValue<int>(out int i) && i > 0)
			{
				return (uint)i;
			}
			if (v.TryGetValue<string>(out string? s) && uint.TryParse(s, out uint p))
			{
				return p;
			}
		}
		return 0u;
	}

	public static bool TryGet(uint rewardId, out uint moonType, out uint moonCount)
	{
		moonType = 0u;
		moonCount = 0u;
		if (rewardId == 0 || !Table.TryGetValue(rewardId, out (uint MoonType, uint MoonCount, uint[] Cards) row))
		{
			return false;
		}
		moonType = row.MoonType;
		moonCount = row.MoonCount;
		return true;
	}

	/// <summary>按 RewardID 把该行 CardUnlock 里的卡全部标成已解锁（写 154/cardId = 1），返回新解锁张数。</summary>
	public static int ApplyCardUnlocks(PlayerInstance player, NtfSyncPlayer? sync, uint rewardId)
	{
		if (player?.Data?.Attrs == null || rewardId == 0 || !Table.TryGetValue(rewardId, out (uint MoonType, uint MoonCount, uint[] Cards) row))
		{
			return 0;
		}
		if (row.Cards == null || row.Cards.Length == 0)
		{
			return 0;
		}
		NtfSyncPlayer target = sync ?? new NtfSyncPlayer();
		int unlocked = 0;
		foreach (uint cardId in row.Cards)
		{
			PlayerAttr attr = player.Attributes.GetOrCreate(UnlockGid, cardId);
			if (attr.Val != 0)
			{
				continue;
			}
			attr.Val = 1u;
			player.Attributes.SyncTo(target, attr);
			unlocked++;
		}
		return unlocked;
	}

	/// <summary>普通关结算发潜质点，返回发放的货币种数。</summary>
	public static int GrantOnClear(PlayerInstance player, NtfSyncPlayer? sync, uint rewardId)
	{
		if (player == null || rewardId == 0)
		{
			return 0;
		}
		// 第 631 节：棋子/礼物卡的解锁也挂在这里 —— 客户端 DreamCard.GetBuildUnlock 就是看
		// 154/cardId，没写过就只剩初始 1~12 号卡，流派页除第 1 个全锁。
		ApplyCardUnlocks(player, sync, rewardId);
		if (!TryGet(rewardId, out uint type, out uint count) || count == 0 || type == 0)
		{
			return 0;
		}
		player.AddCurrency(type, count, sync ?? new NtfSyncPlayer());
		return 1;
	}

	/// <summary>
	/// 登录补发卡解锁：与 BackfillLevelPoints 同一套遍历，
	/// 把已通关关卡的 CardUnlock 全部补写一次，用 152/8 做一次性标记。
	/// </summary>
	public static int BackfillLevelCards(PlayerInstance player, NtfSyncPlayer? sync)
	{
		if (player?.Data?.Attrs == null)
		{
			return 0;
		}
		PlayerAttr? marker = player.Data.Attrs.FirstOrDefault((PlayerAttr x) => x.Gid == LevelGid && x.Sid == CardMarkerSid);
		if (marker != null && marker.Val != 0)
		{
			return 0;
		}
		NtfSyncPlayer target = sync ?? new NtfSyncPlayer();
		int unlocked = 0;
		foreach ((uint levelId, uint diff) in EnumerateClearedLevels(player))
		{
			if (!DreamCard_LevelSettlement.TryGetOrdinaryReward(levelId, diff, out uint rewardId))
			{
				continue;
			}
			unlocked += ApplyCardUnlocks(player, target, rewardId);
		}
		PlayerAttr stamp = player.Attributes.GetOrCreate(LevelGid, CardMarkerSid);
		stamp.Val = 1u;
		if (sync != null)
		{
			player.Attributes.SyncTo(sync, stamp);
		}
		return unlocked;
	}

	/// <summary>按 152 的通关记录列出 (关卡号, 最高难度)。</summary>
	private static IEnumerable<(uint LevelId, uint Diff)> EnumerateClearedLevels(PlayerInstance player)
	{
		foreach (PlayerAttr attr in player.Data.Attrs.ToList())
		{
			if (attr.Gid != LevelGid || attr.Sid < 11 || attr.Sid % 10 != 1 || attr.Val == 0)
			{
				continue;
			}
			uint diff = 1u;
			PlayerAttr? diffAttr = player.Data.Attrs.FirstOrDefault((PlayerAttr x) => x.Gid == LevelGid && x.Sid == attr.Sid + 1);
			if (diffAttr != null && diffAttr.Val != 0)
			{
				diff = diffAttr.Val;
			}
			yield return (attr.Sid / 10, diff);
		}
	}

	/// <summary>
	/// 登录补发：按 152 的通关记录（sid = 关卡号*10 + 1，值 = 通关次数）
	/// 把每个已通关关卡的 RewardID 对应的潜质点补一次。用 152/9 做一次性标记。
	/// </summary>
	public static int BackfillLevelPoints(PlayerInstance player, NtfSyncPlayer? sync)
	{
		if (player?.Data?.Attrs == null)
		{
			return 0;
		}
		PlayerAttr? marker = player.Data.Attrs.FirstOrDefault((PlayerAttr x) => x.Gid == LevelGid && x.Sid == PointsMarkerSid);
		if (marker != null && marker.Val != 0)
		{
			return 0;
		}
		Dictionary<uint, uint> pending = new Dictionary<uint, uint>();
		foreach ((uint levelId, uint diff) in EnumerateClearedLevels(player))
		{
			if (!DreamCard_LevelSettlement.TryGetOrdinaryReward(levelId, diff, out uint rewardId))
			{
				continue;
			}
			if (!TryGet(rewardId, out uint type, out uint count) || type == 0 || count == 0)
			{
				continue;
			}
			pending[type] = (pending.TryGetValue(type, out uint old) ? old : 0u) + count;
		}
		NtfSyncPlayer target = sync ?? new NtfSyncPlayer();
		int granted = 0;
		foreach (KeyValuePair<uint, uint> pair in pending)
		{
			player.AddCurrency(pair.Key, pair.Value, target);
			granted += (int)pair.Value;
		}
		PlayerAttr stamp = player.Attributes.GetOrCreate(LevelGid, PointsMarkerSid);
		stamp.Val = 1u;
		if (sync != null)
		{
			player.Attributes.SyncTo(sync, stamp);
		}
		return granted;
	}
}
