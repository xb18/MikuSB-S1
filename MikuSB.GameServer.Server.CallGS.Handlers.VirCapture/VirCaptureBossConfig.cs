using System;
using System.Collections.Generic;
using System.IO;
using MikuSB.Util;
using Newtonsoft.Json.Linq;

namespace MikuSB.GameServer.Server.CallGS.Handlers.VirCapture;

/// <summary>
/// 第 634 节：伙伴岛「超强目标」的 boss 序号。
///
/// 客户端读取链（运行时探针实证，2026-12-01）：
///   VirCapture.Off_BossId_Start = 11、Off_BossId_End = 15
///   VirCapture:GetMapBossIndex(nLevelId) → GetMapOffData(nLevelId, 11)
///        → 属性 128 / (GetMapDataStartId(nLevelId) + 11)
///   VirCapture:GetBossCfgByRegionId(nRegionId)
///        → VirCaptureConfig:GetFightRegionForBoss(levelId, regionId)  // 5810/66 → boss 组 1
///        → GetMapBossIndex() 取序号 → tbBossConfig = tbList[序号]
///   序号为 0 时上面整条链返回 nil，地图上画不出超强目标，只留一个空白框。
///
/// 配置来源：Resources/dlc/vircapture/{LevelRegionName}/boss.json
///   [{ "Id":1, "IndexId":1, "AreaId":6, "RegionId":66, "Boss":[18,1,31,1], "Weight":100, ... }]
///   IndexId 是客户端 tbList 的下标（1 基），Boss 是怪物 GDPL。
/// 这里只负责「按权重挑一个合法 IndexId」，写属性由调用方做。
/// </summary>
internal sealed class VirCaptureBossEntry
{
	public uint IndexId { get; init; }

	public uint RegionId { get; init; }

	public uint AreaId { get; init; }

	public uint Weight { get; init; } = 1u;

	public List<uint> Boss { get; init; } = new List<uint>();

	public string Bgm { get; init; } = string.Empty;
}

internal static class VirCaptureBossConfig
{
	private static readonly Logger Log = new Logger("VirCaptureBoss");

	private static readonly object Gate = new object();

	private static readonly Dictionary<string, List<VirCaptureBossEntry>> Cache =
		new Dictionary<string, List<VirCaptureBossEntry>>(StringComparer.OrdinalIgnoreCase);

	/// <summary>该地图的 boss 候选列表；读不到配置返回空表。</summary>
	public static List<VirCaptureBossEntry> Get(string? mapName)
	{
		if (string.IsNullOrWhiteSpace(mapName))
		{
			return new List<VirCaptureBossEntry>();
		}
		lock (Gate)
		{
			if (Cache.TryGetValue(mapName, out List<VirCaptureBossEntry> cached))
			{
				return cached;
			}
			List<VirCaptureBossEntry> list = new List<VirCaptureBossEntry>();
			try
			{
				string path = Path.Combine(ConfigManager.Config.Path.ResourcePath, "dlc", "vircapture", mapName, "boss.json");
				if (File.Exists(path) && JArray.Parse(File.ReadAllText(path)) is JArray rows)
				{
					foreach (JToken row in rows)
					{
						uint index = ReadUInt(row["IndexId"]);
						List<uint> boss = row["Boss"]?.ToObject<List<uint>>() ?? new List<uint>();
						if (index == 0u || boss.Count < 4)
						{
							continue;
						}
						list.Add(new VirCaptureBossEntry
						{
							IndexId = index,
							RegionId = ReadUInt(row["RegionId"]),
							AreaId = ReadUInt(row["AreaId"]),
							Weight = Math.Max(1u, ReadUInt(row["Weight"])),
							Boss = boss,
							Bgm = row["Bgm"]?.ToString() ?? string.Empty
						});
					}
				}
			}
			catch (Exception ex)
			{
				Log.Warn($"[VirCapture] boss.json load failed map={mapName}: {ex.Message}");
			}
			Cache[mapName] = list;
			return list;
		}
	}

	/// <summary>该序号是不是这张图里的候选之一（用于判断已写值是否还有效）。</summary>
	public static bool IsValidIndex(string? mapName, uint index)
	{
		if (index == 0u)
		{
			return false;
		}
		foreach (VirCaptureBossEntry entry in Get(mapName))
		{
			if (entry.IndexId == index)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>按 Weight 加权随机挑一个候选；没有配置返回 false。</summary>
	public static bool TryPick(string? mapName, out VirCaptureBossEntry picked)
	{
		picked = null!;
		List<VirCaptureBossEntry> list = Get(mapName);
		if (list.Count == 0)
		{
			return false;
		}
		long total = 0;
		foreach (VirCaptureBossEntry entry in list)
		{
			total += entry.Weight;
		}
		if (total <= 0)
		{
			picked = list[0];
			return true;
		}
		long roll = Random.Shared.NextInt64(total);
		long acc = 0;
		foreach (VirCaptureBossEntry entry in list)
		{
			acc += entry.Weight;
			if (roll < acc)
			{
				picked = entry;
				return true;
			}
		}
		picked = list[list.Count - 1];
		return true;
	}

	private static uint ReadUInt(JToken? token)
	{
		if (token == null || token.Type == JTokenType.Null)
		{
			return 0u;
		}
		try
		{
			return token.Value<uint>();
		}
		catch
		{
			return uint.TryParse(token.ToString(), out uint value) ? value : 0u;
		}
	}
}
