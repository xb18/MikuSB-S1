using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using MikuSB.Data;
using MikuSB.Data.Excel;
using MikuSB.Database;
using MikuSB.Database.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;
using Newtonsoft.Json.Linq;

namespace MikuSB.GameServer.Game.Activity;

/// <summary>
/// 活动任务（Resources/achievement/activity_quest.json → GameData.ActivityQuestData）的进度 —— 第 438 节。
///
/// 背景：第 34 期「星祈心愿」的重复任务（23001~23007：心愿传递 / 完成公务 / 购置年货 /
/// 日常训练 / 团队协作 / 收集情报 / 精进技巧）在界面上永远是 0/N，做了也没反应。
///
/// 客户端读进度的路径（反汇编 _G.Achievement 得到）：
///   Achievement.GetProgres(nGroupId, nId) → GetBits(me:GetAttribute(nGroupId, nId), 1, 31)
///   Achievement.IsReceive(cfg)            → bit0
///   activity_quest.json 里这些任务的 nGroupId = 7（和回归活动、农场、拼图任务同一组）。
///
/// 服务端此前只有 achievement.json（属性组 2）在有行为推进；活动任务这一组 7
/// 除了少数几个活动自己写，没人按通用行为推进，所以星祈心愿的进度恒为 0。
/// 这里按任务的 Type 统一累加属性 7/任务ID —— bit0 保留「已领取」标记，bit1 起是进度。
/// </summary>
public static class ActivityQuestService
{
	/// <summary>活动任务属性组号（客户端 Achievement.GetProgres 的 nGroupId）。</summary>
	public const uint QuestGid = 7u;

	private const uint ClaimedBit = 1u;

	private const int ProgressShift = 1;

	private static Dictionary<int, List<uint>>? _byType;

	private static Dictionary<int, List<uint>> ByType()
	{
		if (_byType != null)
		{
			return _byType;
		}
		Dictionary<int, List<uint>> map = new Dictionary<int, List<uint>>();
		foreach (KeyValuePair<uint, ActivityQuestExcel> pair in GameData.ActivityQuestData)
		{
			int type = (int)pair.Value.Type;
			if (!map.TryGetValue(type, out List<uint>? list))
			{
				list = new List<uint>();
				map[type] = list;
			}
			list.Add(pair.Key);
		}
		_byType = map;
		return map;
	}

	private static uint Need(ActivityQuestExcel quest)
	{
		return quest.CheckValue == 0 ? 1u : quest.CheckValue;
	}

	/// <summary>把某个 Type 的所有活动任务推进 amount 点（不超过各自 CheckValue）。</summary>
	public static void Add(PlayerInstance player, uint type, int amount, NtfSyncPlayer? sync = null)
	{
		if (player == null || amount <= 0)
		{
			return;
		}
		if (!ByType().TryGetValue((int)type, out List<uint>? ids) || ids.Count == 0)
		{
			return;
		}
		bool changed = false;
		foreach (uint id in ids)
		{
			if (!GameData.ActivityQuestData.TryGetValue(id, out ActivityQuestExcel quest))
			{
				continue;
			}
			uint need = Need(quest);
			PlayerAttr attr = player.Attributes.GetOrCreate(QuestGid, id);
			uint cur = (attr.Val >> ProgressShift) & 0x7FFFFFFFu;
			if (cur >= need)
			{
				continue;
			}
			uint next = Math.Min(cur + (uint)amount, need);
			attr.Val = (attr.Val & ClaimedBit) | (next << ProgressShift);
			changed = true;
			if (sync != null)
			{
				player.Attributes.SyncTo(sync, attr);
			}
		}
		if (changed)
		{
			DatabaseHelper.SaveDatabaseType(player.Data);
		}
	}

	/// <summary>直接把某个 Type 的活动任务标记为完成（用于「做一次」类任务）。</summary>
	public static void Complete(PlayerInstance player, uint type, NtfSyncPlayer? sync = null)
	{
		Add(player, type, 1000000, sync);
	}

	/// <summary>把某个 Type 的活动任务当前进度塞进同步包（不改值）。</summary>
	public static void Sync(PlayerInstance player, uint type, NtfSyncPlayer sync)
	{
		if (player == null || sync == null)
		{
			return;
		}
		if (!ByType().TryGetValue((int)type, out List<uint>? ids))
		{
			return;
		}
		foreach (uint id in ids)
		{
			PlayerAttr? attr = player.Data.Attrs.Find((PlayerAttr x) => x.Gid == QuestGid && x.Sid == id);
			if (attr != null)
			{
				player.Attributes.SyncTo(sync, attr);
			}
		}
	}

	// ==========================================================================================
	// 第 607 节（2026-11-29）：宿舍活动任务「闲情逸致」（activities.json Id=23）的进度补丁。
	//
	// 症状：活动页「闲情逸致」五项任务恒为 0/3、0/5、0/1、0/1、0/1，做完了也不动、领不了奖。
	//
	// 根因：TaskEventService 的所有事件（OnClipCollected / OnFavorChanged / RefreshSnapshot /
	// DoDailyTalk 的 AddByType…）只读 Resources/achievement/achievement.json（成就，属性组 2），
	// 而活动任务存在 Resources/achievement/activity_quest.json、读的是属性组 7。
	// 数据库实测：该账号组 7 里 1401~1415 一条都不存在（从没被写过），
	// 但基地数据早就满足条件（7 个房间有人、最高好感 15 级、家具已展示、断片 89 个）。
	// 也就是说这不是「算错了」，是「根本没往组 7 写」。
	//
	// 修法：同一批事件额外写一遍组 7。两类：
	//   · 快照型 117/119/120/121/122/123/124 —— 直接按当前基地数据换算，历史进度一次补齐；
	//   · 累加型 118（完成信源研析）—— activity_quest.json 里没有历史计数，从本次修复后按次累加。
	// 范围只取「闲情逸致」这一条活动配置的 Normal 任务，不碰别期活动的同 Type 任务
	// （Type 120 在活动任务表里有 79 条，属于十几期不同活动，全推会把它们一起推满）。
	// ==========================================================================================

	/// <summary>基地属性组（101）。</summary>
	private const uint HouseGid = 101u;

	/// <summary>基地温馨度：低 11 位等级、高位经验（HouseFavor.HouseLoveSid，同 3100）。</summary>
	private const uint HouseLoveSid = 3100u;

	/// <summary>「闲情逸致」任务 ID 白名单；null 表示还没加载。</summary>
	private static HashSet<uint>? _scope;

	/// <summary>快照型 Type：进度 = 当前基地数据换算值，不累加。</summary>
	private static readonly HashSet<int> SnapshotTypes = new HashSet<int> { 117, 119, 120, 121, 122, 123, 124 };

	/// <summary>活动标题键（activity.json 的 Lable14 = 闲情逸致）。改活动标题就得同步这里。</summary>
	private const string ScopeTitleKey = "activity.Lable14";

	private static HashSet<uint> Scope()
	{
		if (_scope != null)
		{
			return _scope;
		}
		HashSet<uint> set = new HashSet<uint>();
		try
		{
			string path = Path.Combine(Directory.GetCurrentDirectory(), "Resources", "activity", "activities.json");
			if (File.Exists(path))
			{
				JsonArray? rows = JsonNode.Parse(File.ReadAllText(path)) as JsonArray;
				if (rows != null)
				{
					foreach (JsonNode node in rows)
					{
						if (!(node is JsonObject row))
						{
							continue;
						}
						if (!string.Equals(row["TitleDes"]?.ToString(), ScopeTitleKey, StringComparison.Ordinal))
						{
							continue;
						}
						if (row["Normal"] is JsonArray normal)
						{
							foreach (JsonNode item in normal)
							{
								if (uint.TryParse(item?.ToString(), out uint id) && id != 0)
								{
									set.Add(id);
								}
							}
						}
					}
				}
			}
		}
		catch
		{
		}
		_scope = set;
		return set;
	}

	private static int ParamInt(ActivityQuestExcel quest, int index)
	{
		try
		{
			if (quest.Param is JArray arr && arr.Count > index && arr[index] != null)
			{
				if (int.TryParse(arr[index].ToString(), out int value))
				{
					return value;
				}
			}
		}
		catch
		{
		}
		return 0;
	}

	/// <summary>收集信源断片总数：101 组 3030+i 的低 15 位（自己所得）+ 高 15 位（好友赠予）。</summary>
	private static int TotalClips(PlayerInstance player)
	{
		int n = 0;
		for (int i = 0; i < 32; i++)
		{
			uint v = player.GetAttr(HouseGid, (uint)(3030 + i));
			n += (int)(v & 0x7FFFu);
			n += (int)((v >> 15) & 0x7FFFu);
		}
		return n;
	}

	/// <summary>本周赠送信源断片次数（101.3171）。跨周会清零，Refresh 取 max 不会让进度回退。</summary>
	private static int ClipSendCount(PlayerInstance player)
	{
		return (int)player.GetAttr(HouseGid, 3171u);
	}

	/// <summary>触发过随机事件的次数：101.girlId*50+2 是已看故事位图，数总位数。</summary>
	private static int RandomEventCount(PlayerInstance player)
	{
		int n = 0;
		for (int i = 1; i <= 50; i++)
		{
			uint v = player.GetAttr(HouseGid, (uint)(i * 50 + 2));
			for (int b = 1; b < 32; b++)
			{
				if (((v >> b) & 1u) != 0)
				{
					n++;
				}
			}
		}
		return n;
	}

	/// <summary>好感度达到 level 级的队员数（等级在 101.girlId*50 的低 11 位，0 按 1 级算）。</summary>
	private static int CountFavorAt(PlayerInstance player, int level)
	{
		if (level <= 0)
		{
			level = 1;
		}
		int n = 0;
		for (int i = 1; i <= 50; i++)
		{
			uint v = player.GetAttr(HouseGid, (uint)(i * 50));
			if (v == 0)
			{
				continue;
			}
			int lv = (int)(v & 0x7FFu);
			if (lv <= 0)
			{
				lv = 1;
			}
			if (lv >= level)
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>已展示的家具件数：sid = areaId*50+10+k（k=0..4），每个 sid 10 个 3 位槽位。</summary>
	private static int CountFurniture(PlayerInstance player)
	{
		int n = 0;
		for (int i = 1; i <= 50; i++)
		{
			for (int k = 0; k < 5; k++)
			{
				uint v = player.GetAttr(HouseGid, (uint)(i * 50 + 10 + k));
				for (int j = 0; j < 10; j++)
				{
					if (((v >> (j * 3)) & 7u) != 0)
					{
						n++;
					}
				}
			}
		}
		return n;
	}

	/// <summary>入住宿舍房间的队员数：101.i*50+1 存房间号，1..99 表示有人住。</summary>
	private static int CountRooms(PlayerInstance player)
	{
		int n = 0;
		for (int i = 1; i <= 50; i++)
		{
			uint v = player.GetAttr(HouseGid, (uint)(i * 50 + 1));
			if (v >= 1 && v < 100)
			{
				n++;
			}
		}
		return n;
	}

	/// <summary>基地温馨度等级（101.100 的低 11 位）。</summary>
	private static int WarmLevel(PlayerInstance player)
	{
		// 第 609 节：温馨度等级是 101.3100 的低 11 位，不是 101.100。
		// 8100 之外的高位是当前经验：DB 里 8192023 = 等级 23 + 经验 4000，
		// 与界面「Lv.23 4000/25000」完全吻合；101.100 低 11 位那个 3 是另一项统计，
		// 第 607 节误取它，导致温馨度只有 3 级、1415（要 4 级）永远差 1。
		return (int)(player.GetAttr(HouseGid, HouseLoveSid) & 0x7FFu);
	}

	/// <summary>按任务 Type 换算当前值；返回 -1 表示这个 Type 没有快照口径。</summary>
	private static int Snapshot(PlayerInstance player, ActivityQuestExcel quest)
	{
		switch ((int)quest.Type)
		{
		case 117:
			return TotalClips(player);
		case 119:
			return ClipSendCount(player);
		case 120:
			return RandomEventCount(player);
		case 121:
			return CountFavorAt(player, ParamInt(quest, 0));
		case 122:
			return CountFurniture(player);
		case 123:
			return CountRooms(player);
		case 124:
			return WarmLevel(player);
		default:
			return -1;
		}
	}

	/// <summary>
	/// 把「闲情逸致」里 Type 在 <paramref name="types"/> 内的任务按当前基地数据刷新一次。
	/// 只升不降：跨周清零（如 3171）不会让已经拿到的进度退回去。
	/// </summary>
	public static void Refresh(PlayerInstance player, NtfSyncPlayer? sync, params int[] types)
	{
		if (player == null || types == null || types.Length == 0)
		{
			return;
		}
		HashSet<uint> scope = Scope();
		if (scope.Count == 0)
		{
			return;
		}
		HashSet<int> want = new HashSet<int>(types);
		bool changed = false;
		foreach (uint id in scope)
		{
			if (!GameData.ActivityQuestData.TryGetValue(id, out ActivityQuestExcel quest))
			{
				continue;
			}
			int type = (int)quest.Type;
			if (!want.Contains(type))
			{
				continue;
			}
			int snap = Snapshot(player, quest);
			if (snap < 0)
			{
				continue;
			}
			uint need = Need(quest);
			PlayerAttr attr = player.Attributes.GetOrCreate(QuestGid, id);
			uint cur = (attr.Val >> ProgressShift) & 0x7FFFFFFFu;
			if (cur >= need)
			{
				continue;
			}
			uint next = (uint)Math.Min(Math.Max(snap, 0), (int)need);
			if (next <= cur)
			{
				continue;
			}
			attr.Val = (attr.Val & ClaimedBit) | (next << ProgressShift);
			changed = true;
			if (sync != null)
			{
				player.Attributes.SyncTo(sync, attr);
			}
		}
		if (changed)
		{
			DatabaseHelper.SaveDatabaseType(player.Data);
		}
	}

	/// <summary>累加「闲情逸致」里某 Type 的任务进度（只在本活动范围内，不波及其它期活动）。</summary>
	public static void AddScoped(PlayerInstance player, int type, int amount, NtfSyncPlayer? sync = null)
	{
		if (player == null || amount <= 0)
		{
			return;
		}
		HashSet<uint> scope = Scope();
		if (scope.Count == 0)
		{
			return;
		}
		bool changed = false;
		foreach (uint id in scope)
		{
			if (!GameData.ActivityQuestData.TryGetValue(id, out ActivityQuestExcel quest))
			{
				continue;
			}
			if ((int)quest.Type != type)
			{
				continue;
			}
			uint need = Need(quest);
			PlayerAttr attr = player.Attributes.GetOrCreate(QuestGid, id);
			uint cur = (attr.Val >> ProgressShift) & 0x7FFFFFFFu;
			if (cur >= need)
			{
				continue;
			}
			uint next = Math.Min(cur + (uint)amount, need);
			attr.Val = (attr.Val & ClaimedBit) | (next << ProgressShift);
			changed = true;
			if (sync != null)
			{
				player.Attributes.SyncTo(sync, attr);
			}
		}
		if (changed)
		{
			DatabaseHelper.SaveDatabaseType(player.Data);
		}
	}

	/// <summary>
	/// 宿舍事件统一入口（由 TaskEventService 在推进成就之后调用，两边各写各的属性组）。
	/// 快照型先按当前数据抬一次，累加型（118/120）再 +amount。
	/// </summary>
	public static void OnEvent(PlayerInstance player, int type, int amount)
	{
		if (player == null || type <= 0)
		{
			return;
		}
		if (SnapshotTypes.Contains(type))
		{
			Refresh(player, null, type);
		}
		if (type == 118 || type == 120)
		{
			AddScoped(player, type, Math.Max(1, amount), null);
		}
	}
}
