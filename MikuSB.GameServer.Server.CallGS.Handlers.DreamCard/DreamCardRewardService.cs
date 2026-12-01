using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MikuSB.Database;
using MikuSB.Database.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;
using MikuSB.Util;

namespace MikuSB.GameServer.Server.CallGS.Handlers.DreamCard;

/// <summary>
/// 第 632 节：纷愿绮梦的「星级奖励」与「挑战积分奖励」。
///
/// 官服口径（2026-12-01 从客户端 DreamCard.lua 反查确认）：
///   1) 奖励领取标记统一走属性组 153 —— 客户端常量 DreamCard.RewardGID = 153，
///      IsReceive(id) 就是 me:GetAttribute(153, id)；非 0 即已领。
///      以前服务端完全不写 153，所以这两类奖励即使点得动也永远发不出去。
///   2) 星级奖励表 star_reward.json（42 档，NeedScore 3/6/9…126），
///      门槛是「累计获得星数」，不是单关星数：
///      客户端 GetAllStarNum() 把每关的星级位图按难度拆开数 bit 再求和。
///      位图存在 152/(关卡号*10+3)，布局见 DreamCard_LevelSettlement.MergeDifficultyBits：
///      (难度-1)*3 起连续 3 bit，每 bit 一颗星。实测 7+5+1+7 = 9 星，与客户端返回值一致。
///   3) 挑战积分奖励表 chall_reward.json（按期分 60 行），门槛 NeedScore 是本期积分。
///      挑战关结算把单关单难度最高分写在 152/(关卡号*10 + 难度 + 4)（见 HandleChallenge），
///      这里按「本期 ChallengeID 列表内所有关卡、所有难度的最高分之和」判定。
///      本期 ID 取 chall_time.json 的时间窗，与客户端「纷彩世界」页签用同一套判断。
///
/// 两类奖励都按 IsReceive 幂等：已领的跳过、不够门槛的跳过，其余照发并补写 153。
/// </summary>
internal static class DreamCardRewardService
{
	/// <summary>客户端 DreamCard.RewardGID。</summary>
	public const uint RewardGid = 153u;

	private const uint LevelGid = 152u;

	/// <summary>152 里星级位图的子号：sid = 关卡号 * 10 + 3。</summary>
	private const uint StarSub = 3u;

	/// <summary>挑战分数子号起点：sid = 关卡号 * 10 + 难度 + 4，难度 1~3 → 子号 5~7。</summary>
	private const uint ScoreSubBase = 4u;

	private sealed class RewardRow
	{
		public uint Id;

		public uint Need;

		public uint Period;

		public List<List<uint>> Rewards = new List<List<uint>>();
	}

	private static readonly object Gate = new object();

	private static Dictionary<uint, RewardRow> _star;

	private static Dictionary<uint, RewardRow> _score;

	private static Dictionary<uint, uint[]> _periodLevels;

	private static string ResourceDir => Path.Combine(ConfigManager.Config.Path.ResourcePath, "dlc", "DreamCard");

	// ---------------- 表 ----------------

	private static Dictionary<uint, RewardRow> StarTable()
	{
		if (_star != null)
		{
			return _star;
		}
		lock (Gate)
		{
			if (_star != null)
			{
				return _star;
			}
			Dictionary<uint, RewardRow> map = new Dictionary<uint, RewardRow>();
			try
			{
				string path = Path.Combine(ResourceDir, "star_reward.json");
				if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonArray arr)
				{
					foreach (JsonNode? node in arr)
					{
						if (node is not JsonObject row)
						{
							continue;
						}
						uint id = ReadUint(row["MessID"]);
						if (id == 0)
						{
							continue;
						}
						map[id] = new RewardRow
						{
							Id = id,
							Need = ReadUint(row["NeedScore"]),
							Rewards = ReadRows(row["Rewards"])
						};
					}
				}
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("[DreamCard] star_reward.json load failed: " + ex.Message);
			}
			_star = map;
			return _star;
		}
	}

	private static Dictionary<uint, RewardRow> ScoreTable()
	{
		if (_score != null)
		{
			return _score;
		}
		lock (Gate)
		{
			if (_score != null)
			{
				return _score;
			}
			Dictionary<uint, RewardRow> map = new Dictionary<uint, RewardRow>();
			try
			{
				string path = Path.Combine(ResourceDir, "chall_reward.json");
				if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonArray arr)
				{
					foreach (JsonNode? node in arr)
					{
						if (node is not JsonObject row)
						{
							continue;
						}
						uint id = ReadUint(row["MessID"]);
						if (id == 0)
						{
							continue;
						}
						map[Key(ReadUint(row["ChallTimeID"]), id)] = new RewardRow
						{
							Id = id,
							Need = ReadUint(row["NeedScore"]),
							Period = ReadUint(row["ChallTimeID"]),
							Rewards = ReadRows(row["Rewards"])
						};
					}
				}
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("[DreamCard] chall_reward.json load failed: " + ex.Message);
			}
			_score = map;
			return _score;
		}
	}

	private static uint Key(uint period, uint messId)
	{
		return period * 100000u + (messId % 100000u);
	}

	/// <summary>挑战期 → 该期的挑战关 ID 列表（chall_time.json 的 ChallengeID）。</summary>
	private static uint[] PeriodLevels(uint period)
	{
		if (_periodLevels == null)
		{
			Dictionary<uint, uint[]> map = new Dictionary<uint, uint[]>();
			try
			{
				string path = Path.Combine(ResourceDir, "chall_time.json");
				if (File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonArray arr)
				{
					foreach (JsonNode? node in arr)
					{
						if (node is not JsonObject row)
						{
							continue;
						}
						uint id = ReadUint(row["ChallTimeID"]);
						if (id == 0)
						{
							continue;
						}
						List<uint> levels = new List<uint>();
						if (row["ChallengeID"] is JsonArray list)
						{
							foreach (JsonNode? cell in list)
							{
								uint level = ReadUint(cell);
								if (level != 0)
								{
									levels.Add(level);
								}
							}
						}
						map[id] = levels.ToArray();
					}
				}
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine("[DreamCard] chall_time.json load failed: " + ex.Message);
			}
			_periodLevels = map;
		}
		return _periodLevels.TryGetValue(period, out uint[] levels2) ? levels2 : Array.Empty<uint>();
	}

	// ---------------- 数值 ----------------

	/// <summary>累计获得星数：把 152/(关卡*10+3) 的位图数 bit（每难度 3 bit，每 bit 一星）。</summary>
	public static int CountStars(PlayerInstance player)
	{
		if (player?.Data?.Attrs == null)
		{
			return 0;
		}
		int total = 0;
		foreach (PlayerAttr attr in player.Data.Attrs)
		{
			if (attr.Gid != LevelGid || attr.Val == 0)
			{
				continue;
			}
			if (attr.Sid < 13u || attr.Sid % 10u != StarSub)
			{
				continue;
			}
			total += BitOperations.PopCount(attr.Val);
		}
		return total;
	}

	/// <summary>本期积分：该期各挑战关、各难度最高分之和。</summary>
	public static long CountPeriodScore(PlayerInstance player, uint period)
	{
		if (player?.Data?.Attrs == null || period == 0)
		{
			return 0;
		}
		uint[] levels = PeriodLevels(period);
		if (levels.Length == 0)
		{
			return 0;
		}
		long total = 0;
		foreach (PlayerAttr attr in player.Data.Attrs)
		{
			if (attr.Gid != LevelGid || attr.Val == 0)
			{
				continue;
			}
			uint level = attr.Sid / 10u;
			uint sub = attr.Sid % 10u;
			if (sub <= ScoreSubBase || sub > ScoreSubBase + 3u)
			{
				continue;
			}
			if (!levels.Contains(level))
			{
				continue;
			}
			total += attr.Val;
		}
		return total;
	}

	public static bool IsClaimed(PlayerInstance player, uint id)
	{
		return player?.Attributes != null && player.Attributes.GetValue(RewardGid, id) != 0;
	}

	// ---------------- 领取 ----------------

	public static async Task<JsonArray> ClaimStarAsync(PlayerInstance player, IEnumerable<uint> ids, NtfSyncPlayer sync)
	{
		JsonArray flat = new JsonArray();
		if (player == null || ids == null)
		{
			return flat;
		}
		Dictionary<uint, RewardRow> table = StarTable();
		int stars = CountStars(player);
		foreach (uint id in ids)
		{
			if (!table.TryGetValue(id, out RewardRow row) || IsClaimed(player, id) || stars < row.Need)
			{
				continue;
			}
			JsonArray granted = await player.RewardManager.GrantConfiguredRewardsAsync(row.Rewards, sync);
			if (granted.Count == 0)
			{
				continue;
			}
			MarkClaimed(player, id, sync);
			foreach (JsonNode? node in granted)
			{
				flat.Add(node?.DeepClone());
			}
		}
		return flat;
	}

	public static async Task<JsonArray> ClaimScoreAsync(PlayerInstance player, IEnumerable<uint> ids, NtfSyncPlayer sync)
	{
		JsonArray flat = new JsonArray();
		if (player == null || ids == null)
		{
			return flat;
		}
		uint period = DreamCard_LevelSettlement.CurrentChallengePeriodId();
		if (period == 0)
		{
			return flat;
		}
		Dictionary<uint, RewardRow> table = ScoreTable();
		long score = CountPeriodScore(player, period);
		foreach (uint id in ids)
		{
			if (!table.TryGetValue(Key(period, id), out RewardRow row) || IsClaimed(player, id) || score < row.Need)
			{
				continue;
			}
			JsonArray granted = await player.RewardManager.GrantConfiguredRewardsAsync(row.Rewards, sync);
			if (granted.Count == 0)
			{
				continue;
			}
			MarkClaimed(player, id, sync);
			foreach (JsonNode? node in granted)
			{
				flat.Add(node?.DeepClone());
			}
		}
		return flat;
	}

	private static void MarkClaimed(PlayerInstance player, uint id, NtfSyncPlayer sync)
	{
		PlayerAttr attr = player.Attributes.GetOrCreate(RewardGid, id);
		attr.Val = 1u;
		player.Attributes.SyncTo(sync, attr);
		DatabaseHelper.SaveDatabaseType(player.Data);
	}

	// ---------------- JSON 工具 ----------------

	/// <summary>展平任意层数的 id 数组（客户端 tbIdList 是一层分组 + 内层 id）。</summary>
	public static List<uint> ReadIds(JsonNode? node)
	{
		List<uint> list = new List<uint>();
		CollectIds(node, list);
		return list;
	}

	private static void CollectIds(JsonNode? node, List<uint> into)
	{
		if (node is JsonArray arr)
		{
			foreach (JsonNode? item in arr)
			{
				CollectIds(item, into);
			}
			return;
		}
		uint id = ReadUint(node);
		if (id != 0 && !into.Contains(id))
		{
			into.Add(id);
		}
	}

	private static List<List<uint>> ReadRows(JsonNode? node)
	{
		List<List<uint>> rows = new List<List<uint>>();
		if (node is not JsonArray arr)
		{
			return rows;
		}
		foreach (JsonNode? item in arr)
		{
			if (item is not JsonArray row || row.Count < 5)
			{
				continue;
			}
			List<uint> values = new List<uint>(row.Count);
			foreach (JsonNode? cell in row)
			{
				values.Add(ReadUint(cell));
			}
			rows.Add(values);
		}
		return rows;
	}

	private static uint ReadUint(JsonNode? node)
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
}
