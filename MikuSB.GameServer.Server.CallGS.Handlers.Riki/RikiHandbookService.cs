using System;
using System.Collections.Generic;
using System.IO;
using MikuSB.Data;
using MikuSB.Database;
using MikuSB.Database.Character;
using MikuSB.Database.Inventory;
using MikuSB.Database.Player;
using MikuSB.GameServer.Game.Player;
using MikuSB.Proto;
using Newtonsoft.Json.Linq;

namespace MikuSB.GameServer.Server.CallGS.Handlers.Riki;

internal static class RikiHandbookService
{
	private const uint GroupId = 103u;

	private static readonly uint[] ForceUnlockTypes = new uint[6] { 4u, 7u, 9u, 10u, 12u, 13u };

	private static List<(uint Id, ulong Template)>? _map;

	private static List<uint>? _forceIds;

	private static List<uint>? _allIds;

	public static int Ensure(PlayerInstance player, NtfSyncPlayer? sync)
	{
		HashSet<ulong> hashSet = OwnedTemplates(player);
		if (hashSet.Count == 0)
		{
			return 0;
		}
		int num = 0;
		foreach (var (id, item) in Map())
		{
			if (hashSet.Contains(item) && TrySet(player, id, sync))
			{
				num++;
			}
		}
		if (num > 0)
		{
			DatabaseHelper.SaveDatabaseType(player.Data);
		}
		return num;
	}

	public static int UnlockForceTypes(PlayerInstance player, NtfSyncPlayer? sync)
	{
		int num = 0;
		foreach (uint item in ForceIds())
		{
			if (TrySet(player, item, sync))
			{
				num++;
			}
		}
		if (num > 0)
		{
			DatabaseHelper.SaveDatabaseType(player.Data);
		}
		return num;
	}

	/// <summary>
	/// 图鉴全解锁（2026-11-28 新增，修复记录第 602 节）：把 Riki.json 里**全部 Type** 的条目
	/// 一次性写进 103 组位图，不再只限 ForceUnlockTypes 那六类。
	///
	/// 为什么不复用 UnlockForceTypes：
	///   · ForceUnlockTypes 只覆盖「私服拿不到记录」的六类（敌方情报 / 探索见闻 / BGM / CG /
	///     见闻词典 / 纪念信物）；队员档案（Type 1）、时装（Type 5）、后勤（Type 3）原本靠
	///     玩家背包里的实物在 Ensure() 里点亮，新号或删过道具的号会缺格。
	///   · 这里是 GM 按钮的语义：不管有没有实物，一次点满 1646 条。
	/// 幂等：已置位的条目 TrySet 返回 false，不重复计数。
	/// 只写解锁位，不写红点位（sid+500），避免点开图鉴满屏红点（同第 88 节）。
	/// </summary>
	public static int UnlockAll(PlayerInstance player, NtfSyncPlayer? sync)
	{
		int num = 0;
		foreach (uint item in AllIds())
		{
			if (TrySet(player, item, sync))
			{
				num++;
			}
		}
		if (num > 0)
		{
			DatabaseHelper.SaveDatabaseType(player.Data);
		}
		return num;
	}

	/// <summary>Riki.json 里全部条目的 Id（不分 Type），按文件顺序。</summary>
	private static List<uint> AllIds()
	{
		if (_allIds != null)
		{
			return _allIds;
		}
		_allIds = new List<uint>();
		try
		{
			string path = Path.Combine(Directory.GetCurrentDirectory(), "Resources", "riki", "riki.json");
			if (!File.Exists(path))
			{
				return _allIds;
			}
			HashSet<uint> seen = new HashSet<uint>();
			foreach (JToken item in JArray.Parse(File.ReadAllText(path)))
			{
				if (item is JObject jObject && uint.TryParse(jObject["Id"]?.ToString(), out var result) && result != 0 && seen.Add(result))
				{
					_allIds.Add(result);
				}
			}
		}
		catch
		{
		}
		return _allIds;
	}

	private static bool TrySet(PlayerInstance player, uint id, NtfSyncPlayer? sync)
	{
		uint num = id / 1000;
		if (num == 0)
		{
			return false;
		}
		uint num2 = id % 1000;
		uint sid = (num - 1) * 30 + (uint)Math.Ceiling((double)num2 / 30.0);
		uint num3 = num2 % 30;
		PlayerAttr orCreate = player.Attributes.GetOrCreate(103u, sid);
		uint num4 = (uint)(1 << (int)num3);
		if ((orCreate.Val & num4) != 0)
		{
			return false;
		}
		orCreate.Val |= num4;
		if (sync != null)
		{
			player.Attributes.SyncTo(sync, orCreate);
		}
		return true;
	}

	private static HashSet<ulong> OwnedTemplates(PlayerInstance player)
	{
		HashSet<ulong> hashSet = new HashSet<ulong>();
		foreach (CharacterInfo character in player.CharacterManager.CharacterData.Characters)
		{
			if (character.TemplateId != 0)
			{
				hashSet.Add(character.TemplateId);
			}
		}
		foreach (BaseGameItemInfo value in player.InventoryManager.InventoryData.Items.Values)
		{
			if (value.TemplateId != 0)
			{
				hashSet.Add(value.TemplateId);
			}
		}
		foreach (GameWeaponInfo value2 in player.InventoryManager.InventoryData.Weapons.Values)
		{
			if (value2.TemplateId != 0)
			{
				hashSet.Add(value2.TemplateId);
			}
		}
		foreach (GameSkinInfo value3 in player.InventoryManager.InventoryData.Skins.Values)
		{
			if (value3.TemplateId != 0)
			{
				hashSet.Add(value3.TemplateId);
			}
		}
		foreach (GameSupportCardInfo value4 in player.InventoryManager.InventoryData.SupportCards.Values)
		{
			if (value4.TemplateId != 0)
			{
				hashSet.Add(value4.TemplateId);
			}
		}
		return hashSet;
	}

	private static List<(uint, ulong)> Map()
	{
		if (_map != null)
		{
			return _map;
		}
		_map = new List<(uint, ulong)>();
		try
		{
			string path = Path.Combine(Directory.GetCurrentDirectory(), "Resources", "riki", "riki.json");
			if (!File.Exists(path))
			{
				return _map;
			}
			foreach (JToken item in JArray.Parse(File.ReadAllText(path)))
			{
				if (!(item is JObject jObject) || !uint.TryParse(jObject["Id"]?.ToString(), out var result) || result == 0)
				{
					continue;
				}
				foreach (ulong item2 in ReadConditions(jObject["Condition"]))
				{
					_map.Add((result, item2));
				}
			}
		}
		catch
		{
		}
		return _map;
	}

	private static List<uint> ForceIds()
	{
		if (_forceIds != null)
		{
			return _forceIds;
		}
		_forceIds = new List<uint>();
		try
		{
			string path = Path.Combine(Directory.GetCurrentDirectory(), "Resources", "riki", "riki.json");
			if (!File.Exists(path))
			{
				return _forceIds;
			}
			foreach (JToken item in JArray.Parse(File.ReadAllText(path)))
			{
				if (item is JObject jObject && uint.TryParse(jObject["Type"]?.ToString(), out var result) && Array.IndexOf(ForceUnlockTypes, result) >= 0 && uint.TryParse(jObject["Id"]?.ToString(), out var result2) && result2 != 0)
				{
					_forceIds.Add(result2);
				}
			}
		}
		catch
		{
		}
		return _forceIds;
	}

	private static IEnumerable<ulong> ReadConditions(JToken? condition)
	{
		if (!(condition is JArray array))
		{
			yield break;
		}
		if (array.Count >= 4 && array[0] is JValue)
		{
			ulong gdpl = ReadGdpl(array);
			if (gdpl != 0)
			{
				yield return gdpl;
			}
			yield break;
		}
		foreach (JToken row in array)
		{
			JArray inner = row as JArray;
			if (inner != null && inner.Count >= 4 && inner[0] is JValue)
			{
				ulong gdpl2 = ReadGdpl(inner);
				if (gdpl2 != 0)
				{
					yield return gdpl2;
				}
			}
		}
	}

	private static ulong ReadGdpl(JArray array)
	{
		uint num = Read(array[0]);
		uint detail = Read(array[1]);
		uint particular = Read(array[2]);
		uint level = Read(array[3]);
		return (num == 0) ? 0 : GameResourceTemplateId.FromGdpl(num, detail, particular, level);
		static uint Read(JToken? token)
		{
			uint result;
			return (token != null && uint.TryParse(token.ToString(), out result)) ? result : 0u;
		}
	}
}
